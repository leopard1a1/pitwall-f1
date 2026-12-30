namespace PitWall.Contracts;

public sealed record AiStatusDto(
    string Mode,
    string? BaseUrl,
    string? Model,
    int TimeoutSeconds,
    long Revision,
    bool HasApiKey,
    string State,
    string? Message);

public sealed record PublicAiStatusDto(
    string Mode,
    string? Model,
    string State,
    string? Message);

public sealed record UpdateAiConfigRequest(
    long Revision,
    string Mode,
    string? BaseUrl,
    string? Model,
    int TimeoutSeconds,
    string? ApiKey,
    bool ClearApiKey);

public sealed record AiConnectionTestDto(bool Success, string Message);

public sealed record AiChatRequest(
    string Question,
    string Page,
    string? ConversationId = null,
    StrategyTrialChatContext? TrialContext = null);

public sealed record AiChatResponseDto(
    string Answer,
    IReadOnlyList<string> EvidenceIds,
    string? Model,
    bool UsedFallback,
    string State,
    DateTimeOffset GeneratedAt,
    string? Error,
    string? ConversationId = null,
    StrategyProposalDto? Proposal = null,
    StrategyTrialResultDto? Trial = null);
