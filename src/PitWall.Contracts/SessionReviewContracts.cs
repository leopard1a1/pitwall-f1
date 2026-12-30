namespace PitWall.Contracts;

public sealed record SessionReviewEvidenceDto(
    string Id,
    string Source,
    DateTimeOffset ObservedAt,
    string Quality,
    string Text);

public sealed record SessionReviewSummaryDto(
    string SessionId,
    DateTimeOffset GeneratedAt,
    bool UsedFallback,
    string State,
    string? Model,
    string Answer,
    IReadOnlyList<string> EvidenceIds,
    IReadOnlyList<SessionReviewEvidenceDto> Evidence,
    IReadOnlyList<string> Limitations,
    string? Error);
