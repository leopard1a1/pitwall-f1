namespace PitWall.Contracts;

public static class DegradationRateRules
{
    public const decimal MaxSecondsPerLap = 0.5m;

    public static bool IsValid(decimal central, decimal low, decimal high) =>
        central >= 0 &&
        central <= MaxSecondsPerLap &&
        low >= 0 &&
        low <= central &&
        central <= high &&
        high <= MaxSecondsPerLap;

    public static void ThrowIfInvalid(decimal central, decimal low, decimal high)
    {
        if (!IsValid(central, low, high))
        {
            throw new ArgumentOutOfRangeException(
                nameof(central),
                $"损耗倍率必须在 0～{MaxSecondsPerLap} 秒/圈之间，且满足 下限 ≤ 中心值 ≤ 上限。");
        }
    }
}

public static class RateScopeKeys
{
    public static string RaceLengthLabel(RaceLength length) => length switch
    {
        RaceLength.FiveLaps => "5 圈",
        RaceLength.Percent25 => "25%",
        RaceLength.Percent50 => "50%",
        RaceLength.Percent100 => "100%",
        _ => length.ToString(),
    };

    public static string Build(
        GameTitle game,
        string trackName,
        string sessionType,
        string raceLength,
        bool isWet,
        string? compound) =>
        $"{game}|{trackName}|{sessionType}|{raceLength}|{(isWet ? "Wet" : "Dry")}|{compound ?? "All"}";
}

/// <summary>One clean green-flag lap used as a comparable sample. Lap time is rounded from the captured ms value.</summary>
public sealed record ComparableLap(
    int LapNumber,
    int TyreAgeLaps,
    decimal LapTimeSeconds,
    float? FuelRemainingKg);

public sealed record ComparableStint(
    GameTitle Game,
    string TrackName,
    string SessionType,
    string RaceLength,
    bool IsWet,
    string Compound,
    string SessionId,
    int StintIndex,
    int StartLap,
    int EndLap,
    IReadOnlyList<ComparableLap> Laps);

public sealed record StintRateEvidence(
    string SessionId,
    int StintIndex,
    int StartLap,
    int EndLap,
    IReadOnlyList<int> CleanLaps,
    decimal SecondsPerLap);

/// <summary>
/// A learned per-lap degradation estimate for one comparable scope. Compound = null is the
/// cross-compound overall scope used as the strategy engine's automatic candidate.
/// </summary>
public sealed record LearnedDegradationRate(
    int SchemaVersion,
    string ScopeKey,
    GameTitle Game,
    string TrackName,
    string SessionType,
    string RaceLength,
    bool IsWet,
    string? Compound,
    bool Reliable,
    decimal? SecondsPerLap,
    decimal Low,
    decimal High,
    int SampleStints,
    int SampleLaps,
    string MethodVersion,
    DateTimeOffset ComputedAt,
    IReadOnlyList<string> Limitations,
    IReadOnlyList<StintRateEvidence> Evidence,
    string Reason);

public sealed record ManualDegradationRate(
    decimal SecondsPerLap,
    decimal Low,
    decimal High,
    bool Locked,
    DateTimeOffset UpdatedAt);

public sealed record TrackRateProfile(
    int SchemaVersion,
    GameTitle Game,
    string TrackName,
    long Revision,
    DateTimeOffset? UpdatedAt,
    ManualDegradationRate? Manual);

public sealed record TrackRatesDto(
    GameTitle Game,
    string TrackName,
    long Revision,
    DateTimeOffset? UpdatedAt,
    ManualDegradationRate? Manual,
    IReadOnlyList<LearnedDegradationRate> Automatic,
    IReadOnlyList<string> Diagnostics);

public sealed record UpdateManualRateRequest(
    GameTitle Game,
    string TrackName,
    long Revision,
    decimal SecondsPerLap,
    decimal Low,
    decimal High,
    bool Locked);

public sealed record ClearManualRateRequest(
    GameTitle Game,
    string TrackName,
    long Revision);

public sealed record RecomputeRatesRequest(
    GameTitle Game,
    string TrackName);

public sealed record RecomputeRatesResultDto(
    GameTitle Game,
    string TrackName,
    int SessionsScanned,
    int SessionsEligible,
    IReadOnlyList<LearnedDegradationRate> Learned,
    IReadOnlyList<string> Diagnostics);
