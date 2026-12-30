namespace PitWall.Contracts;

/// <summary>Host- or LAN-confirmed request to persist a ready preparation plan for one set of conditions.</summary>
public sealed record SavePreparedPlanRequest(
    GameTitle Game,
    string TrackName,
    RaceKind RaceKind,
    RaceLength RaceLength,
    int TotalLaps,
    bool IsWet,
    SamePerformanceState SamePerformance,
    string? PerformanceSeason,
    string? PerformanceTeam,
    string? PerformanceSnapshotId,
    string SetupVersionId,
    string StrategyVersionId,
    bool Confirmed);

/// <summary>One immutable ready-plan revision. Later revisions append; old revisions stay readable.</summary>
public sealed record PreparedPlanDto(
    string Id,
    int Revision,
    GameTitle Game,
    string TrackName,
    RaceKind RaceKind,
    RaceLength RaceLength,
    int TotalLaps,
    bool IsWet,
    SamePerformanceState SamePerformance,
    string? PerformanceSnapshotId,
    string SetupVersionId,
    string SetupId,
    int SetupVersionNumber,
    string StrategyVersionId,
    string StrategyId,
    int StrategyVersionNumber,
    DateTimeOffset CreatedAt,
    IReadOnlyList<string> Checks,
    IReadOnlyList<string> NonBlocking,
    string? PerformanceSeason = null,
    string? PerformanceTeam = null);

public sealed record PreparedPlanStateDto(
    PreparedPlanDto? Current,
    IReadOnlyList<PreparedPlanDto> History,
    IReadOnlyList<string> Diagnostics);
