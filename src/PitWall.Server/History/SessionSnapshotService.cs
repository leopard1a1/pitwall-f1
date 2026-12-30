using System.Text.Json;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Server.Endpoints;
using PitWall.Storage;

namespace PitWall.Server.History;

/// <summary>
/// Captures the ready plan, its referenced setup/strategy/performance versions and the session's
/// race-plan versions into the session directory when a session closes. History review reads these
/// embedded copies, so later garage edits or deletions cannot change what the session used.
/// </summary>
public sealed class SessionSnapshotService(
    PreparedPlanStore preparedPlans,
    SetupStore setups,
    StrategyStore strategies,
    RacePlanStore racePlans,
    GarageStore garage)
{
    public void Capture(string sessionDirectory, SessionManifest manifest, DateTimeOffset now)
    {
        var notes = new List<string>();
        PreparedPlanDto? ready = null;
        SetupVersionDto? setup = null;
        StrategyVersionDto? strategy = null;
        PerformanceSnapshotDto? performance = null;
        IReadOnlyList<RacePlanVersionDto> plans = [];
        GameTitle? game = Enum.TryParse<GameTitle>(manifest.Game, ignoreCase: false, out var parsed)
            ? parsed
            : null;
        if (game is null)
        {
            notes.Add("无法识别场次的游戏标识；未内嵌就绪方案/调教/策略副本。");
        }
        else
        {
            try
            {
                var prepared = preparedPlans.Get(game.Value, manifest.TrackName);
                ready = prepared.Current;
                if (prepared.Diagnostics.Count > 0)
                {
                    notes.Add("就绪方案存储有损坏修订，已隔离且不影响内嵌。");
                }

                if (ready is null)
                {
                    notes.Add("场次关闭时没有已保存的就绪方案；未内嵌调教/策略副本。");
                }
                else
                {
                    var setupVersions = setups.List(game.Value, manifest.TrackName, out var setupDiagnostics);
                    var strategyVersions = strategies.List(game.Value, manifest.TrackName, out var strategyDiagnostics);
                    var setupVersion = setupVersions.SingleOrDefault(item => item.Id == ready.SetupVersionId);
                    if (setupVersion is null)
                    {
                        notes.Add("就绪方案引用的调教版本在关闭时不可用；未内嵌调教副本。");
                    }
                    else
                    {
                        setup = SetupEndpoints.ToDto(setupVersion);
                    }

                    var strategyVersion = strategyVersions.SingleOrDefault(item => item.Id == ready.StrategyVersionId);
                    if (strategyVersion is null)
                    {
                        notes.Add("就绪方案引用的策略版本在关闭时不可用；未内嵌策略副本。");
                    }
                    else
                    {
                        strategy = StrategyMapping.ToDto(strategyVersion);
                    }

                    if (setupDiagnostics.Count > 0)
                    {
                        notes.Add("调教存储有损坏版本，已隔离且不影响内嵌。");
                    }

                    if (strategyDiagnostics.Count > 0)
                    {
                        notes.Add("策略存储有损坏版本，已隔离且不影响内嵌。");
                    }

                    performance = CapturePerformance(game.Value, ready, notes);
                }

                var racePlanVersions = racePlans.List(manifest.Id, out var planDiagnostics);
                plans = racePlanVersions.OrderByDescending(item => item.VersionNumber).ToArray();
                if (racePlanVersions.Count == 0)
                {
                    notes.Add("关闭时没有实时计划版本；未内嵌实时计划历史。");
                }

                if (planDiagnostics.Count > 0)
                {
                    notes.Add("实时计划历史有损坏版本，已隔离且不影响内嵌。");
                }
            }
            catch (Exception exception) when (
                exception is CorruptDocumentException or
                SessionWriteException or
                IOException or
                UnauthorizedAccessException)
            {
                notes.Add("读取关闭时的方案资料失败，未内嵌完整副本：" + exception.Message);
            }
        }

        var snapshot = new SessionEmbeddedSnapshotDto(
            1,
            now,
            game ?? GameTitle.F1_25,
            manifest.TrackName,
            manifest.Id,
            ready,
            setup,
            strategy,
            plans,
            notes,
            performance);
        WriteAtomic(sessionDirectory, snapshot);
    }

    private PerformanceSnapshotDto? CapturePerformance(
        GameTitle game,
        PreparedPlanDto ready,
        List<string> notes)
    {
        if (ready.SamePerformance == SamePerformanceState.Enabled)
        {
            notes.Add("就绪方案开启同性能，未引用车辆性能快照；未内嵌车辆性能快照。");
            return null;
        }

        if (ready.SamePerformance != SamePerformanceState.Disabled)
        {
            notes.Add("就绪方案的同性能状态未确认，无法确定车辆性能快照引用；未内嵌车辆性能快照。");
            return null;
        }

        if (string.IsNullOrWhiteSpace(ready.PerformanceSnapshotId))
        {
            notes.Add("就绪方案未引用车辆性能快照 ID；未内嵌车辆性能快照。");
            return null;
        }

        if (string.IsNullOrWhiteSpace(ready.PerformanceSeason) ||
            string.IsNullOrWhiteSpace(ready.PerformanceTeam))
        {
            notes.Add("就绪方案未记录车辆性能快照的赛季/车队（旧修订或旧格式），无法定位采集时性能快照；未内嵌车辆性能快照。");
            return null;
        }

        try
        {
            var snapshots = garage.ReadPerformanceHistory(
                game,
                ready.PerformanceSeason,
                ready.PerformanceTeam,
                out var diagnostics);
            if (diagnostics.Count > 0)
            {
                notes.Add("车辆性能存储有损坏版本，已隔离且不影响内嵌。");
            }

            var referenced = snapshots.SingleOrDefault(item => item.Id == ready.PerformanceSnapshotId);
            if (referenced is null)
            {
                notes.Add("就绪方案引用的车辆性能快照在关闭时不可用；未内嵌车辆性能快照。");
                return null;
            }

            return GarageEndpoints.ToDto(referenced);
        }
        catch (Exception exception) when (
            exception is CorruptDocumentException or
            SessionWriteException or
            IOException or
            UnauthorizedAccessException)
        {
            notes.Add("读取关闭时的车辆性能快照失败，未内嵌车辆性能快照：" + exception.Message);
            return null;
        }
    }

    private static void WriteAtomic(string sessionDirectory, SessionEmbeddedSnapshotDto snapshot)
    {
        var folder = SafeNames.ResolveUnderRoot(sessionDirectory, "snapshots");
        Directory.CreateDirectory(folder);
        var target = SafeNames.ResolveUnderRoot(folder, "embedded.v1.json");
        var temp = SafeNames.ResolveUnderRoot(folder, $"embedded.v1.json.tmp-{Guid.CreateVersion7():N}");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(snapshot, PitWallJson.Options);
        File.WriteAllBytes(temp, bytes);
        try
        {
            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }
}
