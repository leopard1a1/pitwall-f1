namespace PitWall.Contracts;

/// <summary>
/// Game-specific product track directory exposed to the web client. A fact is either a
/// provided value with its source or an explicit "未提供" entry; model characteristics are
/// always labelled as model values and never presented as game facts.
/// </summary>
public sealed record TrackFactDto(
    string Key,
    string Label,
    string? Value,
    string Unit,
    string Source,
    bool IsProvided,
    bool IsModelValue);

public sealed record TrackCharacteristicDto(
    string Key,
    string Label,
    string Unit,
    decimal Value,
    string Source,
    bool IsModelValue,
    string Note);

public sealed record TrackBaselineDto(
    string Weather,
    string Name,
    string Source,
    string VerificationNote,
    DateTimeOffset? VerifiedAt,
    IReadOnlyDictionary<string, decimal> Values);

public sealed record TrackDto(
    string Id,
    int Order,
    string Name,
    string OriginalName,
    string GrandPrix,
    string Country,
    string City,
    bool IsAdditional,
    string TrackType,
    IReadOnlyList<string> Aliases,
    decimal? LengthMetres,
    int? Turns,
    int? StandardLaps,
    IReadOnlyList<TrackFactDto> Facts,
    bool CharacteristicsComplete,
    IReadOnlyList<TrackCharacteristicDto> Characteristics,
    TrackBaselineDto? DryBaseline,
    TrackBaselineDto? WetBaseline,
    string DryBaselineNote,
    string WetBaselineNote);

public sealed record TrackCatalogDto(
    GameTitle Game,
    string Version,
    string VerificationNote,
    IReadOnlyList<TrackDto> Tracks,
    int DryBaselineCount,
    int WetBaselineCount);
