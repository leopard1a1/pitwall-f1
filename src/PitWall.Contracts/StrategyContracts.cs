namespace PitWall.Contracts;

public sealed record GenerateStrategyRequest(
    GameTitle Game,
    RaceKind RaceKind,
    RaceLength RaceLength,
    int TotalLaps,
    bool IsWet,
    string TrackName,
    SamePerformanceState SamePerformance,
    string? PerformanceSeason,
    string? PerformanceTeam,
    string? PerformanceSnapshotId,
    string Risk,
    string PreferenceRisk,
    string PreferencePriority,
    decimal BaseLapSeconds,
    decimal PitLaneLossSeconds,
    decimal? FuelPerLapKg,
    decimal? ManualRateSeconds,
    decimal? ManualRateLow,
    decimal? ManualRateHigh,
    bool ManualRateLocked,
    string? StrategyId);

public sealed record StrategyStintDto(int StartLap, int EndLap, string Compound);

public sealed record StrategyPlanDto(
    string Role,
    int StopCount,
    IReadOnlyList<StrategyStintDto> Stints,
    decimal ExpectedTimeSeconds,
    decimal LowTimeSeconds,
    decimal HighTimeSeconds,
    decimal Confidence,
    string StartingTyre,
    string PitWindows,
    string TyreTarget,
    string FuelTarget,
    string RainPlan,
    string SafetyCarPlan,
    string RuleNotes,
    string Rationale);

public sealed record StrategyVersionDto(
    string Id,
    string StrategyId,
    int VersionNumber,
    string? ParentVersionId,
    GameTitle Game,
    RaceKind RaceKind,
    RaceLength RaceLength,
    int TotalLaps,
    bool IsWet,
    string TrackName,
    DateTimeOffset CreatedAt,
    SamePerformanceState SamePerformance,
    string? PerformanceSnapshotId,
    string Risk,
    bool DegradationReliable,
    decimal? DegradationSecondsPerLap,
    string DegradationSource,
    string DegradationReason,
    string InputFingerprint,
    StrategyPlanDto Primary,
    StrategyPlanDto Backup,
    string Explanation,
    string Disclaimer,
    IReadOnlyList<string> MissingBasis,
    decimal? FuelPerLapKg = null,
    decimal? BaseLapSeconds = null);

public sealed record StrategyHistoryDto(
    IReadOnlyList<StrategyVersionDto> Versions,
    IReadOnlyList<string> Diagnostics);

public sealed record StrategyVersionDeletedDto(
    string VersionId,
    string StrategyId,
    int VersionNumber,
    GameTitle Game,
    string TrackName,
    DateTimeOffset DeletedAt,
    string AuditLog);
