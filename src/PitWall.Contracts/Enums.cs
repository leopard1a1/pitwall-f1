namespace PitWall.Contracts;

public enum GameTitle
{
    F1_25,
    F1_24,
    F1_23,
}

public enum TelemetrySupportKind
{
    LocalPlan,
    LiveTelemetry,
}

public enum RaceKind
{
    Sprint,
    Race,
}

public enum RaceLength
{
    FiveLaps,
    Percent25,
    Percent50,
    Percent100,
}

public enum ListenScope
{
    Loopback,
    Lan,
}

public enum SourceKind
{
    GameReading,
    Estimated,
    Manual,
}

public enum SamePerformanceState
{
    Unconfirmed,
    Enabled,
    Disabled,
}
