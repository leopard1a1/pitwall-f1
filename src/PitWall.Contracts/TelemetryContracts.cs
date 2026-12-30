namespace PitWall.Contracts;

public enum TelemetryConnectionState
{
    Stopped,
    Waiting,
    Connected,
    Interrupted,
}

public sealed record TelemetryPitEntryDto(int CarIndex, int PitStopCount, int Sequence);

public sealed record TelemetryRetirementDto(int CarIndex, bool IsPlayer, int ReasonCode, int Sequence);

public sealed record TelemetryFuelSamplingOptions(int MaxSamples = 5, decimal MaxKgPerLap = 10m);

public sealed record TelemetrySessionDto(
    string? SessionId,
    bool HasActiveSession,
    bool Complete,
    string TrackName,
    string SessionType,
    string RaceLength,
    int TotalLaps,
    int CurrentLap,
    int? Position,
    uint? LastLapMs,
    uint? BestLapMs,
    byte? TyreCompound,
    byte? TyreAgeLaps,
    float? FuelKg,
    sbyte? TrackTemperatureC,
    sbyte? AirTemperatureC,
    byte? Weather,
    byte? SafetyCarStatus,
    IReadOnlyList<TelemetryPitEntryDto>? OpponentPitEntries = null,
    IReadOnlyList<TelemetryPitEntryDto>? PlayerPitEntries = null,
    IReadOnlyList<TelemetryRetirementDto>? Retirements = null,
    IReadOnlyList<uint>? RecentValidLapTimesMs = null,
    IReadOnlyList<decimal>? RecentFuelSamplesKgPerLap = null,
    string? TyreCompoundName = null);

public sealed record TelemetryStatusDto(
    bool Receiving,
    GameTitle Game,
    TelemetryConnectionState ConnectionState,
    string ListenAddress,
    int Port,
    DateTimeOffset? LastValidAt,
    DateTimeOffset? LastErrorAt,
    string? LastError,
    long AcceptedFrames,
    long RejectedFrames,
    long DroppedFrames,
    bool Simulated,
    TelemetrySessionDto? Session);

public sealed record LiveTicketResponse(string Ticket, DateTimeOffset ExpiresAt);
