using PitWall.Contracts;

namespace PitWall.Telemetry;

public sealed record PacketHeader(
    GameTitle Game,
    ushort PacketFormat,
    byte GameYear,
    byte GameMajorVersion,
    byte GameMinorVersion,
    byte PacketVersion,
    byte PacketId,
    ulong SessionUid,
    float SessionTimeSeconds,
    uint FrameIdentifier,
    uint OverallFrameIdentifier,
    byte PlayerCarIndex,
    byte SecondaryPlayerCarIndex);

public sealed record SessionPacketData(
    byte Weather,
    sbyte TrackTemperatureC,
    sbyte AirTemperatureC,
    byte TotalLaps,
    ushort TrackLengthMetres,
    byte SessionType,
    sbyte TrackId,
    byte Formula,
    ushort SessionTimeLeftSeconds,
    ushort SessionDurationSeconds,
    byte SafetyCarStatus,
    byte EqualCarPerformanceRaw,
    byte RuleSetRaw,
    byte SessionLengthRaw,
    uint TimeOfDayMinutes);

public sealed record LapData(
    uint LastLapTimeMs,
    uint CurrentLapTimeMs,
    uint? Sector1Ms,
    uint? Sector2Ms,
    float LapDistanceMetres,
    float TotalDistanceMetres,
    byte CarPosition,
    byte CurrentLapNumber,
    byte PitStatus,
    byte NumberOfPitStops,
    byte CurrentLapInvalid,
    byte ResultStatus,
    byte DriverStatus,
    byte GridPosition,
    byte PenaltiesSeconds);

public sealed record LapPacketData(byte PlayerCarIndex, IReadOnlyList<LapData> Cars);

public sealed record CarTelemetryData(
    ushort SpeedKph,
    float Throttle,
    float Steering,
    float Brake,
    sbyte Gear,
    ushort EngineRpm,
    byte Drs,
    IReadOnlyList<ushort> BrakesTemperatureC,
    IReadOnlyList<byte> TyresSurfaceTemperatureC,
    IReadOnlyList<byte> TyresInnerTemperatureC,
    ushort EngineTemperatureC,
    IReadOnlyList<float> TyresPressurePsi,
    IReadOnlyList<byte> SurfaceTypes);

public sealed record CarStatusData(
    float FuelInTankKg,
    float FuelCapacityKg,
    float FuelRemainingLaps,
    byte DrsAllowed,
    byte ActualTyreCompound,
    byte VisualTyreCompound,
    byte TyresAgeLaps,
    sbyte VehicleFiaFlags,
    float ErsStoreEnergyJoules,
    byte ErsDeployMode,
    byte NetworkPaused);

public sealed record RaceEventData(string Code, byte? VehicleIndex, byte? SecondaryValue, float? Number);

public sealed record FinalClassificationEntry(
    byte Position,
    byte NumberOfLaps,
    byte GridPosition,
    byte Points,
    byte NumberOfPitStops,
    byte ResultStatus,
    byte? ResultReason,
    uint BestLapTimeMs);

public sealed record FinalClassificationData(byte NumberOfCars, IReadOnlyList<FinalClassificationEntry> Entries);

public sealed record DecodedPacket
{
    public required PacketHeader Header { get; init; }
    public SessionPacketData? Session { get; init; }
    public LapPacketData? Laps { get; init; }
    public CarTelemetryData? Telemetry { get; init; }
    public CarStatusData? Status { get; init; }
    public RaceEventData? Event { get; init; }
    public FinalClassificationData? FinalClassification { get; init; }
}

public enum TelemetryDecodeError
{
    None,
    TruncatedHeader,
    WrongGame,
    UnsupportedVersion,
    UnsupportedLength,
    UnsupportedPacketType,
    InvalidValue,
}

public sealed record CodecResult(
    bool Success,
    DecodedPacket? Packet,
    TelemetryDecodeError Error,
    string? Message)
{
    public static CodecResult Ok(DecodedPacket packet) => new(true, packet, TelemetryDecodeError.None, null);

    public static CodecResult Fail(TelemetryDecodeError error, string message) => new(false, null, error, message);
}

public enum ProtocolSupport
{
    SpecifiedByProtocol,
    NotProvidedByGame,
    Unverified,
}

public sealed record CapabilityEntry(string Field, ProtocolSupport Support, string Note);

public sealed record ProtocolSource(
    string Title,
    string Url,
    string RetrievedOn,
    bool VerifiedByRealCapture);

public sealed record GameCodecCapabilities(
    GameTitle Game,
    string CodecVersion,
    IReadOnlyList<CapabilityEntry> Fields,
    ProtocolSource Source);
