namespace PitWall.Contracts;

public sealed record ProfileDimensionDto(
    string Dimension,
    string Name,
    string Status,
    decimal? Value,
    string Band,
    int SampleLaps,
    int SampleSessions,
    decimal Confidence,
    IReadOnlyList<string> Basis,
    IReadOnlyList<string> Limitations);

public sealed record DriverProfileDto(
    string Id,
    GameTitle Game,
    DateTimeOffset GeneratedAt,
    DateTimeOffset? ClearedAt,
    int ValidLapCount,
    int SessionCount,
    decimal OverallConfidence,
    string OverallBand,
    IReadOnlyList<ProfileDimensionDto> Dimensions,
    IReadOnlyList<string> Diagnostics);

public sealed record DriverPreferenceDto(
    GameTitle Game,
    long Revision,
    string RiskAppetite,
    string Priority);

public sealed record UpdateDriverPreferenceRequest(
    GameTitle Game,
    long Revision,
    string RiskAppetite,
    string Priority);

public sealed record ClearDriverProfileRequest(GameTitle Game, bool Confirmed);

