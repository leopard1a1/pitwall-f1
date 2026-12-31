using PitWall.Contracts;
using PitWall.Core;
using PitWall.Engine;
using PitWall.Server.Security;
using PitWall.Server.Rates;
using PitWall.Storage;

namespace PitWall.Server.Endpoints;

/// <summary>
/// Single conversion from the workbench request to engine input. Saving, trials and AI adoption all
/// call this same path so validation and version rules cannot diverge.
/// </summary>
internal static class StrategyRequests
{
    public static StrategyInput BuildInput(
        GenerateStrategyRequest request,
        GarageStore garage,
        TrackRateService? rates = null)
    {
        if (!TrackCatalog.IsCatalogTrack(request.Game, request.TrackName))
        {
            throw new ApiProblemException(
                400,
                "TRACK_NOT_IN_CATALOG",
                "该赛道不在当前游戏的赛道目录中。",
                "请刷新赛道目录并重新选择当前游戏的赛道，不会把其它游戏的赛道自动带入。");
        }

        if (!Enum.TryParse<RiskAppetite>(request.Risk, ignoreCase: false, out var risk))
        {
            throw new ApiProblemException(400, "STRATEGY_RISK_INVALID", "风险偏好不是已识别选项。", "请选择保守、均衡或激进。");
        }

        DriverPreference preference;
        try
        {
            preference = DriverPreference.Default.WithRisk(request.PreferenceRisk).WithPriority(request.PreferencePriority);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new ApiProblemException(400, "STRATEGY_PREFERENCE_INVALID", exception.Message, "请选择页面提供的偏好选项。");
        }

        CarPerformanceSnapshot? performance = null;
        if (!string.IsNullOrWhiteSpace(request.PerformanceSnapshotId))
        {
            if (string.IsNullOrWhiteSpace(request.PerformanceSeason) || string.IsNullOrWhiteSpace(request.PerformanceTeam))
            {
                throw new ApiProblemException(400, "PERFORMANCE_REFERENCE_REQUIRED", "引用性能快照时必须提供赛季和车队。", "请重新选择车辆性能快照。");
            }

            performance = garage.ReadPerformanceHistory(request.Game, request.PerformanceSeason, request.PerformanceTeam, out _)
                .SingleOrDefault(item => item.Id == request.PerformanceSnapshotId)
                ?? throw new ApiProblemException(404, "PERFORMANCE_NOT_FOUND", "所选车辆性能快照不存在。", "请刷新车库并重新选择。");
        }
        else if (request.SamePerformance == SamePerformanceState.Disabled)
        {
            throw new ApiProblemException(400, "PERFORMANCE_REQUIRED", "同性能关闭时必须选择车辆性能快照。", "请先录入或选择车辆性能快照。");
        }

        DegradationRateCandidate? manualRate = null;
        if (request.ManualRateSeconds.HasValue || request.ManualRateLow.HasValue || request.ManualRateHigh.HasValue)
        {
            if (request.ManualRateSeconds is null || request.ManualRateLow is null || request.ManualRateHigh is null)
            {
                throw new ApiProblemException(400, "RATE_INVALID", "手动损耗倍率必须同时提供中心值、下限和上限。", "请补全倍率或留空。");
            }

            manualRate = new DegradationRateCandidate(
                request.ManualRateSeconds.Value,
                request.ManualRateLow.Value,
                request.ManualRateHigh.Value,
                0,
                0,
                true);
        }

        var manualLocked = request.ManualRateLocked;
        DegradationRateCandidate? automaticRate = null;
        if (manualRate is null && rates is not null)
        {
            var persistedManual = rates.ResolveManualCandidate(request.Game, request.TrackName, out var persistedLocked);
            if (persistedManual is not null)
            {
                manualRate = persistedManual;
                manualLocked = persistedLocked;
            }
            else
            {
                automaticRate = rates.ResolveAutomaticCandidate(
                    request.Game,
                    request.TrackName,
                    request.RaceLength,
                    request.IsWet);
            }
        }

        return new StrategyInput(
            request.Game,
            request.RaceKind,
            request.RaceLength,
            request.TotalLaps,
            request.IsWet,
            request.TrackName,
            request.SamePerformance,
            performance,
            risk,
            preference,
            request.BaseLapSeconds,
            request.PitLaneLossSeconds,
            request.FuelPerLapKg,
            manualRate,
            automaticRate,
            manualLocked);
    }

    public static StrategyVersion GenerateFromInput(StrategyInput input, DateTimeOffset now)
    {
        try
        {
            return StrategyEngine.Generate(input, now);
        }
        catch (SamePerformanceUnconfirmedException exception)
        {
            throw new ApiProblemException(409, "SAME_PERFORMANCE_UNCONFIRMED", exception.Message, "请先明确选择同性能开启或关闭，系统不会代选。");
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new ApiProblemException(400, "STRATEGY_INVALID", exception.Message, "请修正策略输入后重试。");
        }
        catch (PerformanceValidationException exception)
        {
            throw new ApiProblemException(400, "PERFORMANCE_INVALID", exception.Message, "请先修正车辆性能快照后重试。");
        }
    }

    public static StrategyVersion Generate(
        GenerateStrategyRequest request,
        GarageStore garage,
        DateTimeOffset now,
        TrackRateService? rates = null) =>
        GenerateFromInput(BuildInput(request, garage, rates), now);
}
