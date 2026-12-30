using PitWall.Contracts;
using PitWall.Engine;

namespace PitWall.Server.Endpoints;

internal static class StrategyMapping
{
    public static StrategyVersionDto ToDto(StrategyVersion version) =>
        new(
            version.Id,
            version.StrategyId,
            version.VersionNumber,
            version.ParentVersionId,
            version.Game,
            version.RaceKind,
            version.RaceLength,
            version.TotalLaps,
            version.IsWet,
            version.TrackName,
            version.CreatedAt,
            version.SamePerformance,
            version.PerformanceSnapshotId,
            version.Risk.ToString(),
            version.Degradation.Reliable,
            version.Degradation.SecondsPerLap,
            version.Degradation.Source,
            version.Degradation.Reason,
            version.InputFingerprint,
            ToPlanDto(version.Primary),
            ToPlanDto(version.Backup),
            version.Explanation,
            version.Disclaimer,
            version.MissingBasis,
            version.FuelPerLapKg,
            version.BaseLapSeconds);

    public static StrategyPlanDto ToPlanDto(StrategyPlan plan) =>
        new(
            plan.Role,
            plan.StopCount,
            plan.Stints.Select(item => new StrategyStintDto(item.StartLap, item.EndLap, item.Compound.ToString())).ToArray(),
            plan.ExpectedTimeSeconds,
            plan.LowTimeSeconds,
            plan.HighTimeSeconds,
            plan.Confidence,
            plan.StartingTyre,
            plan.PitWindows,
            plan.TyreTarget,
            plan.FuelTarget,
            plan.RainPlan,
            plan.SafetyCarPlan,
            plan.RuleNotes,
            plan.Rationale);
}
