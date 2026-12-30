namespace PitWall.Contracts;

public sealed record SessionHistoryItemDto(
    string Id,
    GameTitle Game,
    string TrackName,
    string SessionType,
    string RaceLength,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    string Status,
    bool Simulated,
    bool Complete,
    int CommittedLapCount,
    int EventCount,
    int RawSegmentCount,
    byte? WeatherCode,
    sbyte? AirTemperatureC,
    sbyte? TrackTemperatureC,
    string? IncompleteReason);

public sealed record StoredLapDto(
    int LapNumber,
    uint? LapTimeMs,
    uint? Sector1Ms,
    uint? Sector2Ms,
    bool Valid,
    byte ActualTyreCompound,
    byte TyresAgeLaps,
    float? FuelRemainingKg,
    DateTimeOffset CompletedAt,
    bool Simulated,
    string Source,
    string? TyreCompoundName = null);

public sealed record StoredEventDto(
    long Sequence,
    string Type,
    DateTimeOffset OccurredAt,
    string? Detail,
    bool Simulated);

public sealed record StoredSegmentDto(
    int Index,
    string FileName,
    long LengthBytes,
    int FrameCount,
    DateTimeOffset CreatedAt);

public sealed record SessionHistoryDetailDto(
    SessionHistoryItemDto Session,
    IReadOnlyList<StoredLapDto> Laps,
    IReadOnlyList<StoredEventDto> Events,
    IReadOnlyList<StoredSegmentDto> RawSegments,
    SessionEmbeddedSnapshotDto? Snapshots = null,
    SessionReviewSummaryDto? ReviewSummary = null);

/// <summary>
/// Immutable copies of what was current when the session closed (ready plan, its referenced setup and
/// strategy versions, and race-plan versions). Stored inside the session directory so later garage
/// edits or deletions cannot change the history review.
/// </summary>
public sealed record SessionEmbeddedSnapshotDto(
    int SchemaVersion,
    DateTimeOffset CapturedAt,
    GameTitle Game,
    string TrackName,
    string SessionId,
    PreparedPlanDto? ReadyPlan,
    SetupVersionDto? Setup,
    StrategyVersionDto? Strategy,
    IReadOnlyList<RacePlanVersionDto> RacePlans,
    IReadOnlyList<string> Notes,
    PerformanceSnapshotDto? Performance = null);

public sealed record SessionHistoryListDto(
    IReadOnlyList<SessionHistoryItemDto> Sessions,
    IReadOnlyList<string> Diagnostics);

public sealed record DeleteHistorySessionRequest(bool Confirmed);

public sealed record SessionDeletedDto(
    string SessionId,
    GameTitle Game,
    string TrackName,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    int LapsRemoved,
    int EventsRemoved,
    int SegmentsRemoved,
    DateTimeOffset DeletedAt,
    bool RateRecomputed,
    string RateSummary,
    IReadOnlyList<string> Diagnostics,
    string AuditLog,
    int RacePlanVersionsRemoved = 0);
