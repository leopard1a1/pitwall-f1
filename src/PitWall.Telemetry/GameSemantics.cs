using PitWall.Contracts;

namespace PitWall.Telemetry;

/// <summary>Normalized meaning of an event after the owning game's codec has interpreted its wire code.</summary>
public enum TelemetryEventKind
{
    Unknown,
    SessionStarted,
    SessionEnded,
    ChequeredFlag,
    RedFlag,
    SafetyCarDeployed,
    VirtualSafetyCarDeployed,
    SafetyCarCleared,
    Retirement,
    FastestLap,
    Penalty,
}

public sealed record TelemetryEventMeaning(
    TelemetryEventKind Kind,
    string? StoredType,
    byte? SafetyCarStatus);

/// <summary>
/// Per-game display and state semantics. Each game owns exactly one implementation; the shared
/// assembler and stored-record projections consume these results instead of guessing from raw values.
/// </summary>
public interface IGameSemantics
{
    GameTitle Game { get; }
    string DescribeSessionType(byte raw);
    string DescribeRaceLength(byte sessionLength, byte totalLaps);
    string ResolveTrack(sbyte raw);
    string DescribeActualTyre(byte actual, byte visual);
    TelemetryEventMeaning DescribeEvent(RaceEventData raceEvent);
}

public static class GameSemanticsCatalog
{
    public static IGameSemantics For(GameTitle game) => game switch
    {
        GameTitle.F1_25 => F125GameSemantics.Instance,
        GameTitle.F1_24 => F124GameSemantics.Instance,
        GameTitle.F1_23 => F123GameSemantics.Instance,
        _ => throw new ArgumentOutOfRangeException(nameof(game)),
    };
}

/// <summary>
/// Frozen 1.0.0 interpretation for F1 25. The values deliberately delegate to the original catalogs
/// and event switch so existing sessions, labels and stored event names remain byte-for-byte compatible.
/// </summary>
internal sealed class F125GameSemantics : IGameSemantics
{
    public static F125GameSemantics Instance { get; } = new();

    public GameTitle Game => GameTitle.F1_25;

    public string DescribeSessionType(byte raw) => SessionTypeCatalog.Describe(raw);

    public string DescribeRaceLength(byte sessionLength, byte totalLaps) =>
        SessionTypeCatalog.DescribeLength(sessionLength, totalLaps);

    public string ResolveTrack(sbyte raw) => TrackNameCatalog.Resolve(raw);

    public string DescribeActualTyre(byte actual, byte visual) => actual switch
    {
        7 => "雨胎（半雨）",
        8 => "雨胎（全雨）",
        16 => "C5",
        17 => "C4",
        18 => "C3",
        19 => "C2",
        20 => "C1",
        _ => "未知",
    };

    public TelemetryEventMeaning DescribeEvent(RaceEventData raceEvent) => raceEvent.Code switch
    {
        "SCAR" when raceEvent.SecondaryValue is 1 or 2 or 3 =>
            new(TelemetryEventKind.SafetyCarCleared, "SafetyCar", 0),
        "SCAR" when raceEvent.VehicleIndex == 2 =>
            new(TelemetryEventKind.VirtualSafetyCarDeployed, "SafetyCar", 2),
        "SCAR" => new(TelemetryEventKind.SafetyCarDeployed, "SafetyCar", 1),
        "SEND" => new(TelemetryEventKind.SessionEnded, "SessionEnded", null),
        "CHQF" => new(TelemetryEventKind.ChequeredFlag, "ChequeredFlag", null),
        "RDFL" => new(TelemetryEventKind.RedFlag, "RedFlag", null),
        "SSTA" => new(TelemetryEventKind.SessionStarted, "SessionStarted", null),
        "PENA" => new(TelemetryEventKind.Penalty, "Penalty", null),
        "RTMT" => new(TelemetryEventKind.Retirement, "Retirement", null),
        "FTLP" => new(TelemetryEventKind.FastestLap, "FastestLap", null),
        _ => new(TelemetryEventKind.Unknown, null, null),
    };
}
