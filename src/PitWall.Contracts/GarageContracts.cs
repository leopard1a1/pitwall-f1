namespace PitWall.Contracts;

public sealed record CreatePerformanceSnapshotRequest(
    GameTitle Game,
    string Season,
    string Team,
    decimal? Aerodynamics,
    decimal? Chassis,
    decimal? PowerUnit,
    decimal? Reliability,
    decimal? Overall,
    int Round,
    IReadOnlyList<string> LockedFields,
    string? PreviousSnapshotId);

public sealed record PerformanceSnapshotDto(
    string Id,
    int VersionNumber,
    GameTitle Game,
    string Season,
    string Team,
    decimal? Aerodynamics,
    decimal? Chassis,
    decimal? PowerUnit,
    decimal? Reliability,
    decimal? Overall,
    string Source,
    IReadOnlyList<string> LockedFields,
    DateTimeOffset CreatedAt,
    int Round,
    string? PreviousSnapshotId,
    string? StaleReason);

public sealed record PerformanceHistoryDto(
    IReadOnlyList<PerformanceSnapshotDto> Snapshots,
    IReadOnlyList<string> Diagnostics);

