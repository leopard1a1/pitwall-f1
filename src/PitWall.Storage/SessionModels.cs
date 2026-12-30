using PitWall.Contracts;

namespace PitWall.Storage;

public enum StoredSessionStatus
{
    Active,
    Ended,
    Archived,
    RecoveredIncomplete,
    StoppedIncomplete,
}

public sealed record SessionCreateRequest(
    GameTitle Game,
    string TrackName,
    string SessionType,
    string RaceLength,
    DateTimeOffset StartedAt,
    ulong GameSessionUid,
    bool Simulated,
    byte? WeatherCode = null);

public sealed record CommittedLap(
    int LapNumber,
    string FileName,
    string Sha256,
    long LengthBytes,
    DateTimeOffset CommittedAt);

public sealed record CommittedEvent(
    long Sequence,
    string Type,
    string FileName,
    string Sha256,
    long LengthBytes,
    DateTimeOffset OccurredAt);

public sealed record CommittedSegment(
    int Index,
    string FileName,
    string Sha256,
    long LengthBytes,
    int FrameCount,
    DateTimeOffset CreatedAt);

public sealed record SessionManifest
{
    public int SchemaVersion { get; init; } = 1;
    public required string Id { get; init; }
    public required string Game { get; init; }
    public required string GameSessionUid { get; init; }
    public required string TrackName { get; init; }
    public required string SessionType { get; init; }
    public required string RaceLength { get; init; }
    public required DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? EndedAt { get; init; }
    public StoredSessionStatus Status { get; init; }
    public bool Simulated { get; init; }
    public byte? WeatherCode { get; init; }
    public sbyte? AirTemperatureC { get; init; }
    public sbyte? TrackTemperatureC { get; init; }
    public string? IncompleteReason { get; init; }
    public required DateTimeOffset UpdatedAt { get; init; }
    public IReadOnlyList<CommittedLap> Laps { get; init; } = [];
    public IReadOnlyList<CommittedEvent> Events { get; init; } = [];
    public IReadOnlyList<CommittedSegment> Segments { get; init; } = [];

    public bool IsComplete => Status is StoredSessionStatus.Ended or StoredSessionStatus.Archived;
    public int LastCommittedLap => Laps.Count == 0 ? 0 : Laps.Max(lap => lap.LapNumber);
    public long LastEventSequence => Events.Count == 0 ? 0 : Events.Max(item => item.Sequence);
}

public sealed record LapRecord
{
    public int SchemaVersion { get; init; } = 1;
    public required string Id { get; init; }
    public required string SessionId { get; init; }
    public required int LapNumber { get; init; }
    public uint? LapTimeMs { get; init; }
    public uint? Sector1Ms { get; init; }
    public uint? Sector2Ms { get; init; }
    public bool Valid { get; init; }
    public byte ActualTyreCompound { get; init; }
    public byte TyresAgeLaps { get; init; }
    public float? FuelRemainingKg { get; init; }
    public required DateTimeOffset CompletedAt { get; init; }
    public bool Simulated { get; init; }
    public string Source { get; init; } = "GameReading";
}

public sealed record SessionEventRecord
{
    public int SchemaVersion { get; init; } = 1;
    public required string Id { get; init; }
    public required string SessionId { get; init; }
    public required long Sequence { get; init; }
    public required string Type { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
    public string? Detail { get; init; }
    public bool Simulated { get; init; }
    public string Source { get; init; } = "GameReading";
}

public sealed record RawTelemetryFrame
{
    public required DateTimeOffset ReceivedAt { get; init; }
    public required byte PacketId { get; init; }
    public required float SessionTimeSeconds { get; init; }
    public required uint FrameIdentifier { get; init; }
    public required string PayloadBase64 { get; init; }
}

public sealed record SessionDiagnostic(string SessionDirectory, string Message);

public sealed class SessionWriteException(string message, Exception? inner = null) : Exception(message, inner);

public sealed class DuplicateLapException(string sessionId, int lapNumber)
    : Exception($"场次 {sessionId} 的圈 {lapNumber} 已提交了不同内容，不能覆盖。")
{
    public string SessionId { get; } = sessionId;
    public int LapNumber { get; } = lapNumber;
}
