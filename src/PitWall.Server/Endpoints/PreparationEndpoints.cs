using PitWall.Contracts;
using PitWall.Core;
using PitWall.Engine;
using PitWall.Server.Security;
using PitWall.Server.Telemetry;
using PitWall.Storage;

namespace PitWall.Server.Endpoints;

public static class PreparationEndpoints
{
    public static void MapPreparationEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/preparation", (GameTitle game, string track, PreparedPlanStore plans) =>
        {
            if (string.IsNullOrWhiteSpace(track) || track.Length > 200)
            {
                throw new ApiProblemException(400, "TRACK_REQUIRED", "必须指定赛道。", "请先在调教或策略工作台选择赛道。");
            }

            return Results.Ok(plans.Get(game, track));
        }).RequireCapability(Capability.ViewData);

        app.MapPost("/api/v1/preparation/ready", async (
            HttpContext context,
            SetupStore setups,
            StrategyStore strategies,
            GarageStore garage,
            PreparedPlanStore plans,
            TelemetryRuntime telemetry,
            IDataClock clock) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<SavePreparedPlanRequest>(context);
            if (!request.Confirmed)
            {
                throw new ApiProblemException(
                    400,
                    "PREPARATION_CONFIRM_REQUIRED",
                    "标记就绪需要明确确认。",
                    "请在备战页就绪检查中点击“保存就绪方案”。");
            }

            if (string.IsNullOrWhiteSpace(request.TrackName) || request.TrackName.Length > 200)
            {
                throw new ApiProblemException(400, "TRACK_REQUIRED", "必须指定赛道。", "请先在调教或策略工作台选择赛道。");
            }

            if (!TrackCatalog.IsCatalogTrack(request.Game, request.TrackName))
            {
                throw new ApiProblemException(
                    400,
                    "TRACK_NOT_IN_CATALOG",
                    "该赛道不在当前游戏的赛道目录中。",
                    "请重新选择当前游戏的赛道并保存对应调教与策略后再标记就绪。");
            }

            if (request.TotalLaps < 2)
            {
                throw new ApiProblemException(400, "PREPARATION_INVALID", "总圈数无效。", "请重新生成并保存策略后再标记就绪。");
            }

            if (request.SamePerformance == SamePerformanceState.Unconfirmed)
            {
                throw new ApiProblemException(
                    409,
                    "SAME_PERFORMANCE_UNCONFIRMED",
                    "同性能尚未确认，不能标记就绪。",
                    "请在调教与策略中明确选择同性能开启或关闭。");
            }

            var status = telemetry.GetStatus();
            if (!status.Receiving || status.ConnectionState != TelemetryConnectionState.Connected)
            {
                throw new ApiProblemException(
                    409,
                    "TELEMETRY_NOT_CONNECTED",
                    "游戏数据尚未连接，不能标记就绪。",
                    "请到驾驶台开始接收并等待收到有效游戏数据后再标记就绪。");
            }

            IReadOnlyList<SetupVersion> setupVersions;
            IReadOnlyList<StrategyVersion> strategyVersions;
            try
            {
                setupVersions = setups.List(request.Game, request.TrackName, out _);
                strategyVersions = strategies.List(request.Game, request.TrackName, out _);
            }
            catch (CorruptDocumentException exception)
            {
                throw new ApiProblemException(
                    409,
                    "PREPARATION_STORAGE_CORRUPT",
                    exception.Message,
                    "请先处理调教/策略存储诊断后重试。");
            }

            var setup = setupVersions.SingleOrDefault(item => item.Id == request.SetupVersionId)
                ?? throw new ApiProblemException(
                    404,
                    "SETUP_VERSION_NOT_FOUND",
                    "所引用的调教版本不存在。",
                    "请重新生成并保存调教后再标记就绪。");
            var strategy = strategyVersions.SingleOrDefault(item => item.Id == request.StrategyVersionId)
                ?? throw new ApiProblemException(
                    404,
                    "STRATEGY_VERSION_NOT_FOUND",
                    "所引用的策略版本不存在。",
                    "请重新生成并保存策略后再标记就绪。");
            if (setupVersions.Where(item => item.SetupId == setup.SetupId).Max(item => item.VersionNumber) != setup.VersionNumber)
            {
                throw new ApiProblemException(
                    409,
                    "SETUP_VERSION_SUPERSEDED",
                    "调教已有更新版本，所引用版本已不是当前版本。",
                    "请重新生成并保存调教，再标记就绪。");
            }

            if (strategyVersions.Where(item => item.StrategyId == strategy.StrategyId).Max(item => item.VersionNumber) != strategy.VersionNumber)
            {
                throw new ApiProblemException(
                    409,
                    "STRATEGY_VERSION_SUPERSEDED",
                    "策略已有更新版本，所引用版本已不是当前版本。",
                    "请重新生成并保存策略，再标记就绪。");
            }

            var mismatches = new List<string>();
            if (setup.Game != request.Game || strategy.Game != request.Game)
            {
                mismatches.Add("游戏不一致");
            }

            if (setup.TrackName != request.TrackName || strategy.TrackName != request.TrackName)
            {
                mismatches.Add("赛道不一致");
            }

            if (setup.IsWet != request.IsWet || strategy.IsWet != request.IsWet)
            {
                mismatches.Add("干湿条件不一致");
            }

            if (strategy.RaceKind != request.RaceKind)
            {
                mismatches.Add("赛制不一致");
            }

            if (strategy.RaceLength != request.RaceLength)
            {
                mismatches.Add("赛程不一致");
            }

            if (strategy.TotalLaps != request.TotalLaps)
            {
                mismatches.Add("总圈数不一致");
            }

            if (setup.SamePerformance != request.SamePerformance || strategy.SamePerformance != request.SamePerformance)
            {
                mismatches.Add("同性能状态不一致");
            }

            if (strategy.PerformanceSnapshotId != request.PerformanceSnapshotId ||
                setup.PerformanceSnapshotId != request.PerformanceSnapshotId)
            {
                mismatches.Add("车辆性能快照引用不一致");
            }

            if (mismatches.Count > 0)
            {
                throw new ApiProblemException(
                    409,
                    "PREPARATION_CONDITION_MISMATCH",
                    $"当前输入与已保存版本不一致，不能标记就绪：{string.Join("、", mismatches)}。",
                    "请重新生成并保存调教与策略，使条件一致后再标记就绪。");
            }

            if (request.SamePerformance == SamePerformanceState.Disabled)
            {
                if (string.IsNullOrWhiteSpace(request.PerformanceSnapshotId) ||
                    string.IsNullOrWhiteSpace(request.PerformanceSeason) ||
                    string.IsNullOrWhiteSpace(request.PerformanceTeam))
                {
                    throw new ApiProblemException(
                        400,
                        "PERFORMANCE_REQUIRED",
                        "同性能关闭时必须提供车辆性能快照引用。",
                        "请在车库确认车辆性能快照后重新生成并保存调教与策略。");
                }

                IReadOnlyList<CarPerformanceSnapshot> performance;
                try
                {
                    performance = garage.ReadPerformanceHistory(
                        request.Game,
                        request.PerformanceSeason,
                        request.PerformanceTeam,
                        out _);
                }
                catch (CorruptDocumentException exception)
                {
                    throw new ApiProblemException(
                        409,
                        "PERFORMANCE_CORRUPT",
                        exception.Message,
                        "请先在车库处理车辆性能诊断。");
                }

                if (performance.All(item => item.Id != request.PerformanceSnapshotId))
                {
                    throw new ApiProblemException(
                        404,
                        "PERFORMANCE_NOT_FOUND",
                        "所选车辆性能快照不存在。",
                        "请刷新车库并重新选择车辆性能快照。");
                }
            }

            var now = clock.UtcNow;
            var samePerformanceLabel = request.SamePerformance == SamePerformanceState.Enabled
                ? "开启（不参与计算）"
                : "关闭（使用所选车辆性能快照）";
            var checks = new List<string>
            {
                $"游戏数据已连接（{status.Game}，端口 {status.Port}；模拟/测试源：{(status.Simulated ? "是" : "否")}）。",
                $"同性能：{samePerformanceLabel}。",
                $"赛道与干湿一致：{request.TrackName} · {(request.IsWet ? "湿地" : "干地")}。",
                $"调教 {Short(setup.SetupId)} · v{setup.VersionNumber} 为该调教链最新版本。",
                $"策略 {Short(strategy.StrategyId)} · v{strategy.VersionNumber} 为该策略链最新版本。",
            };
            var nonBlocking = new List<string>
            {
                "工程师 AI 可用性不阻断就绪；不可用时内置算法继续工作。",
                "语音能力尚未实现，不阻断就绪。",
                "自动切换实时视图属于页面导航偏好，不阻断就绪。",
            };
            var plan = new PreparedPlanDto(
                Guid.CreateVersion7().ToString("N"),
                0,
                request.Game,
                request.TrackName,
                request.RaceKind,
                request.RaceLength,
                request.TotalLaps,
                request.IsWet,
                request.SamePerformance,
                request.PerformanceSnapshotId,
                setup.Id,
                setup.SetupId,
                setup.VersionNumber,
                strategy.Id,
                strategy.StrategyId,
                strategy.VersionNumber,
                now,
                checks,
                nonBlocking,
                request.PerformanceSeason,
                request.PerformanceTeam);
            try
            {
                return Results.Ok(plans.Save(plan, now));
            }
            catch (SessionWriteException exception)
            {
                throw new ApiProblemException(
                    409,
                    "PREPARATION_SAVE_FAILED",
                    exception.Message,
                    "请重新生成并保存调教与策略后再标记就绪。");
            }
        }).RequireCapability(Capability.WriteNonDestructive);
    }

    private static string Short(string value) =>
        value.Length > 8 ? value[..8] + "…" : value;
}
