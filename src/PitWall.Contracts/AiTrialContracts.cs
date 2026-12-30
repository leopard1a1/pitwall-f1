namespace PitWall.Contracts;

/// <summary>Typed bounds and texts shared by the AI schema, the trial simulator and the API.</summary>
public static class StrategyTrialText
{
    public const string CurrentPlanUnchanged = "试算未保存；当前方案未变。";
    public const string FixedDisclaimer = "辅助估算，不保证游戏内效果。";
    public const string NotQuantifiable = "当前问题无法映射到已支持的类型化试算，不能给出定量结果。";
    public const decimal MaxAbsLapDeltaSeconds = 3m;
    public const decimal MinPitLaneDeltaSeconds = -10m;
    public const decimal MaxPitLaneDeltaSeconds = 15m;
    public const decimal MinFuelPerLapKg = 0.5m;
    public const decimal MaxFuelPerLapKg = 5m;
    public const decimal MaxDegradationSeconds = 0.5m;
    public const int MaxExtraLaps = 20;
    public static readonly string[] RiskOptions = ["Conservative", "Balanced", "Aggressive"];
    public static readonly string[] PriorityOptions = ["Tyres", "Fuel", "Balanced"];
    public static readonly string[] CompoundOptions = ["Soft", "Medium", "Hard", "Intermediate", "Wet"];
}

/// <summary>
/// Typed changes that may be requested by the user or proposed by the AI. A null field means
/// "unchanged". Every value is a bounded assumption; the built-in engine computes all numbers.
/// </summary>
public sealed record StrategyTrialAdjustmentsDto(
    string? Risk = null,
    decimal? LapDeltaSeconds = null,
    decimal? PitLaneDeltaSeconds = null,
    decimal? FuelPerLapKg = null,
    decimal? DegradationSecondsPerLap = null,
    decimal? DegradationLow = null,
    decimal? DegradationHigh = null,
    string? PreferencePriority = null,
    int? ExtraLaps = null,
    int? PitAtLap = null,
    string? NextCompound = null)
{
    public bool IsEmpty =>
        Risk is null &&
        PreferencePriority is null &&
        LapDeltaSeconds is null &&
        PitLaneDeltaSeconds is null &&
        FuelPerLapKg is null &&
        DegradationSecondsPerLap is null &&
        DegradationLow is null &&
        DegradationHigh is null &&
        ExtraLaps is null &&
        PitAtLap is null &&
        NextCompound is null;
}

public sealed record StrategyTrialRequest(
    string BaseVersionId,
    GenerateStrategyRequest BaseRequest,
    StrategyTrialAdjustmentsDto Adjustments);

public sealed record StrategyTrialResultDto(
    string BaseVersionId,
    string StrategyId,
    int BaseVersionNumber,
    GameTitle Game,
    string TrackName,
    StrategyTrialAdjustmentsDto Adjustments,
    IReadOnlyList<string> AppliedChanges,
    StrategyPlanDto BasePrimary,
    StrategyPlanDto BaseBackup,
    StrategyPlanDto TrialPrimary,
    StrategyPlanDto TrialBackup,
    decimal PrimaryDeltaSeconds,
    decimal BackupDeltaSeconds,
    decimal LowDeltaSeconds,
    decimal HighDeltaSeconds,
    bool StopsChanged,
    bool StartingTyreChanged,
    bool DegradationReliable,
    string DegradationSource,
    IReadOnlyList<string> LocksApplied,
    IReadOnlyList<string> Limitations,
    string Notice,
    string Disclaimer,
    DateTimeOffset GeneratedAt);

public enum ProposalStatus
{
    Pending,
    Adopted,
    Ignored,
    Expired,
    Rejected,
}

/// <summary>API view of a pending or decided AI proposal; the base request is kept server-side.</summary>
public sealed record StrategyProposalDto(
    string Id,
    string StrategyId,
    string BaseVersionId,
    int BaseVersionNumber,
    GameTitle Game,
    string TrackName,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    ProposalStatus Status,
    StrategyTrialAdjustmentsDto Adjustments,
    string Answer,
    IReadOnlyList<string> EvidenceIds,
    string? Model,
    StrategyTrialResultDto? Trial,
    IReadOnlyList<string> Limitations,
    string? AdoptedVersionId,
    int? AdoptedVersionNumber,
    DateTimeOffset? DecidedAt,
    string? Reason);

public sealed record StrategyProposalListDto(
    IReadOnlyList<StrategyProposalDto> Proposals,
    IReadOnlyList<string> Diagnostics);

public sealed record StrategyProposalAdoptionDto(
    StrategyProposalDto Proposal,
    StrategyVersionDto Version);

/// <summary>Persisted proposal including the verified base request needed to revalidate adoption.</summary>
public sealed record StrategyProposalRecord(
    int SchemaVersion,
    string Id,
    string StrategyId,
    string BaseVersionId,
    int BaseVersionNumber,
    GameTitle Game,
    string TrackName,
    string? ConversationId,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    ProposalStatus Status,
    StrategyTrialAdjustmentsDto Adjustments,
    GenerateStrategyRequest BaseRequest,
    string Answer,
    IReadOnlyList<string> EvidenceIds,
    string? Model,
    StrategyTrialResultDto? Trial,
    IReadOnlyList<string> Limitations,
    string? AdoptedVersionId,
    int? AdoptedVersionNumber,
    DateTimeOffset? DecidedAt,
    string? Reason);

public sealed record StrategyTrialChatContext(
    string BaseVersionId,
    GenerateStrategyRequest BaseRequest);

public sealed record AiConversationTurnDto(
    int Sequence,
    DateTimeOffset At,
    string Question,
    string Page,
    string Answer,
    IReadOnlyList<string> EvidenceIds,
    string? Model,
    bool UsedFallback,
    string State,
    string? Error,
    string? ProposalId,
    ProposalStatus? ProposalStatus,
    StrategyTrialResultDto? Trial);

public sealed record AiConversationDecisionDto(
    int Sequence,
    DateTimeOffset At,
    string ProposalId,
    string Decision,
    string? AdoptedVersionId,
    int? AdoptedVersionNumber,
    string? Reason);

public sealed record AiConversationRecord(
    int SchemaVersion,
    string Id,
    DateTimeOffset StartedAt,
    DateTimeOffset UpdatedAt,
    string Title,
    IReadOnlyList<AiConversationTurnDto> Turns,
    IReadOnlyList<AiConversationDecisionDto> Decisions);

public sealed record AiConversationSummaryDto(
    string Id,
    DateTimeOffset StartedAt,
    DateTimeOffset UpdatedAt,
    string Title,
    int TurnCount,
    int DecisionCount);

public sealed record AiConversationListDto(
    IReadOnlyList<AiConversationSummaryDto> Conversations,
    IReadOnlyList<string> Diagnostics);

public static class AiRecordIds
{
    public static bool IsValid(string? id) =>
        !string.IsNullOrWhiteSpace(id) &&
        id.Length is >= 8 and <= 64 &&
        id.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');
}
