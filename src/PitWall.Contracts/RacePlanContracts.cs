namespace PitWall.Contracts;

public enum RacePlanStatus
{
    Waiting,
    OnPlan,
    InWindow,
    PitDue,
    ConditionsChanged,
    ManualDecision,
}

/// <summary>One immutable race-plan version for a live session. Plan content is derived from the ready plan's base strategy.</summary>
public sealed record RacePlanVersionDto(
    string Id,
    int VersionNumber,
    string? ParentVersionId,
    string SessionId,
    GameTitle Game,
    string TrackName,
    string BasePreparedPlanId,
    int BasePreparedPlanRevision,
    string BaseStrategyVersionId,
    string BaseStrategyId,
    int BaseStrategyVersionNumber,
    RacePlanStatus Status,
    string Headline,
    string Action,
    string Reason,
    int? PlannedPitLap,
    int? WindowStart,
    int? WindowEnd,
    string? TyreCompound,
    int CurrentLap,
    int TotalLaps,
    int? ExpectedTyreAge,
    byte? ActualTyreCompound,
    byte? TyreAgeLaps,
    float? FuelKg,
    byte? Weather,
    byte? SafetyCarStatus,
    IReadOnlyList<string> Advisories,
    IReadOnlyList<string> BlockedChanges,
    IReadOnlyList<string> LockedFields,
    string Trigger,
    string Source,
    DateTimeOffset CreatedAt,
    string Disclaimer,
    RacePlanThresholds? Thresholds = null,
    string? ActualTyreCompoundName = null);

public sealed record RacePlanStateDto(
    string? SessionId,
    bool Ready,
    string? NotReadyReason,
    RacePlanVersionDto? Current,
    IReadOnlyList<RacePlanVersionDto> History,
    IReadOnlyList<string> SupportedLocks,
    DateTimeOffset? LastEvaluatedAt,
    bool CreatedNewVersion,
    IReadOnlyList<string> Notes);

public sealed record RacePlanLockRequest(IReadOnlyList<string> LockedFields);

public sealed record RacePlanRestoreRequest(string VersionId);
