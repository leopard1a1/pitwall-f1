namespace PitWall.Contracts;

public enum SetupObjective
{
    Balanced,
    QualifyingPace,
    RaceBalance,
    TyreManagement,
    WetStability,
}

public enum SetupSymptom
{
    LowSpeedUndersteer,
    HighSpeedUndersteer,
    EntryOversteer,
    ExitOversteer,
    BrakeLockup,
    KerbBounce,
    LowStraightSpeed,
    TyreOverheating,
    HighSpeedInstability,
}

public enum SetupTestWeather
{
    Dry,
    Damp,
    Wet,
}

public sealed record GenerateSetupRequest(
    GameTitle Game,
    string TrackName,
    string Orientation,
    string DriverPreference,
    bool IsWet,
    SamePerformanceState SamePerformance,
    string? PerformanceSeason,
    string? PerformanceTeam,
    string? PerformanceSnapshotId,
    int FeedbackBalance,
    int FeedbackBrakingStability,
    int FeedbackTraction,
    string? FeedbackNote,
    IReadOnlyDictionary<string, decimal> LockedValues,
    string? SetupId,
    SetupObjective? Objective = null,
    IReadOnlyDictionary<string, decimal>? CurrentValues = null,
    IReadOnlyList<SetupSymptom>? Symptoms = null);

public sealed record SetupSuggestionDto(
    string Parameter,
    string Name,
    decimal? Value,
    decimal? Low,
    decimal? High,
    decimal? Confidence,
    bool Locked,
    decimal? WouldHaveBeen,
    string Reason,
    string Tradeoff,
    string Source);

public sealed record SetupCatalogParameterDto(
    string Parameter,
    string Group,
    string Name,
    string Unit,
    int Decimals,
    decimal Minimum,
    decimal Maximum,
    decimal Step,
    string? MinimumLabel,
    string? MaximumLabel,
    string Direction,
    string Reason,
    string Tradeoff,
    bool StepsVerified,
    string StepSource);

public sealed record SetupCatalogDto(
    GameTitle Game,
    string Version,
    bool StepsVerified,
    string VerificationNote,
    IReadOnlyList<SetupCatalogParameterDto> Parameters);

public sealed record SetupVersionDto(
    string Id,
    string SetupId,
    int VersionNumber,
    string? ParentVersionId,
    GameTitle Game,
    string TrackName,
    DateTimeOffset CreatedAt,
    string Orientation,
    bool IsWet,
    SamePerformanceState SamePerformance,
    string? PerformanceSnapshotId,
    string CatalogVersion,
    string InputFingerprint,
    IReadOnlyList<SetupSuggestionDto> Suggestions,
    string TradeoffSummary,
    string ConfidenceNote,
    string Disclaimer,
    IReadOnlyList<string> MissingBasis,
    SetupAnalysisDto? Analysis = null);

public sealed record SetupMetricDto(
    string Key,
    string Name,
    decimal? Current,
    decimal Recommended,
    decimal? Delta,
    decimal Target,
    string Note);

public sealed record SetupSensitivityDto(
    string Parameter,
    string Name,
    decimal Influence,
    string Direction,
    string Note);

public sealed record SetupDiagnosisActionDto(
    string Parameter,
    string Name,
    string Direction,
    decimal? FromValue,
    decimal ToValue,
    bool Applied,
    bool BlockedByLock,
    string Note);

public sealed record SetupDiagnosisDto(
    SetupSymptom Symptom,
    string Name,
    string Observation,
    string Conclusion,
    IReadOnlyList<SetupDiagnosisActionDto> Actions,
    IReadOnlyList<string> Limitations,
    decimal Confidence);

public sealed record SetupAnalysisDto(
    string ModelVersion,
    SetupObjective Objective,
    string ObjectiveSource,
    IReadOnlyList<SetupMetricDto> Metrics,
    IReadOnlyList<SetupSensitivityDto> Sensitivities,
    IReadOnlyList<SetupDiagnosisDto> Diagnoses,
    IReadOnlyList<string> CalibrationSampleIds,
    IReadOnlyList<string> Assumptions,
    string CalibrationNote,
    decimal ConfidenceAdjustment);

public sealed record SetupHistoryDto(
    IReadOnlyList<SetupVersionDto> Versions,
    IReadOnlyList<string> Diagnostics);

public sealed record SetupVersionDeletedDto(
    string VersionId,
    string SetupId,
    int VersionNumber,
    GameTitle Game,
    string TrackName,
    DateTimeOffset DeletedAt,
    string AuditLog);

public sealed record SetupTestSetupSnapshotDto(
    GameTitle Game,
    string TrackName,
    string SetupId,
    string SetupVersionId,
    int VersionNumber,
    string CatalogVersion,
    string? ModelVersion,
    bool IsWet,
    string Orientation,
    SetupObjective Objective,
    IReadOnlyDictionary<string, decimal> Values);

public sealed record SetupTestRecordDto(
    string Id,
    DateTimeOffset RecordedAt,
    SetupTestSetupSnapshotDto Setup,
    SetupTestWeather Weather,
    sbyte? AirTemperatureC,
    sbyte? TrackTemperatureC,
    uint LapTimeMs,
    int FeedbackBalance,
    int FeedbackBrakingStability,
    int FeedbackTraction,
    string? Note,
    bool IncludeInCalibration,
    bool Simulated,
    int SchemaVersion = 1);

public sealed record SetupTestHistoryDto(
    IReadOnlyList<SetupTestRecordDto> Records,
    IReadOnlyList<string> Diagnostics);

public sealed record CreateSetupTestRecordRequest(
    string SetupVersionId,
    GameTitle Game,
    string TrackName,
    SetupTestWeather Weather,
    sbyte? AirTemperatureC,
    sbyte? TrackTemperatureC,
    uint LapTimeMs,
    int FeedbackBalance,
    int FeedbackBrakingStability,
    int FeedbackTraction,
    string? Note,
    bool IncludeInCalibration);

public sealed record SetupTestRecordDeletedDto(
    string RecordId,
    SetupTestWeather Weather,
    uint LapTimeMs,
    DateTimeOffset DeletedAt,
    string AuditLog);
