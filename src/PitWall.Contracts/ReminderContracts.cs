namespace PitWall.Contracts;

public enum ReminderSeverity
{
    Info,
    Warning,
    Critical,
}

public sealed record ReminderDto(
    string Id,
    string DedupeKey,
    string Type,
    ReminderSeverity Severity,
    string Title,
    string Detail,
    string Basis,
    string SuggestedAction,
    DateTimeOffset OccurredAt,
    bool Active,
    bool Acknowledged);

public sealed record ReminderListDto(
    IReadOnlyList<ReminderDto> Reminders,
    DateTimeOffset ObservedAt,
    string RuleVersion);
