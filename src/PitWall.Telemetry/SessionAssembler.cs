using System.Text.Json;
using PitWall.Contracts;
using PitWall.Storage;

namespace PitWall.Telemetry;

public sealed record SessionSnapshot(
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
    IReadOnlyList<TelemetryPitEntryDto>? OpponentPitEntries,
    IReadOnlyList<TelemetryPitEntryDto>? PlayerPitEntries,
    IReadOnlyList<TelemetryRetirementDto>? Retirements,
    IReadOnlyList<uint>? RecentValidLapTimesMs,
    IReadOnlyList<decimal>? RecentFuelSamplesKgPerLap)
{
    public static SessionSnapshot Empty { get; } = new(
        null, false, false, "待识别", "未设置", "未设置", 0, 0, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null);
}

/// <summary>
/// Turns decoded game packets into an immutable-lap session. Only packets carrying the currently
/// open game session UID are written; after an ending signal the session is closed and never reopened.
/// </summary>
public sealed class SessionAssembler
{
    private const int MaxBufferedFrames = 256;
    private const int MaxBufferedPayloadBytes = 512 * 1024;
    private readonly object _gate = new();
    private readonly SessionStore _store;
    private readonly bool _simulated;
    private SessionWriter? _writer;
    private ulong? _pendingUid;
    private readonly List<RawTelemetryFrame> _pendingFrames = [];
    private readonly List<RawTelemetryFrame> _segmentFrames = [];
    private int _bufferedPayloadBytes;
    private LapData? _previousPlayerLap;
    private CarStatusData? _latestStatus;
    private SessionSnapshot _snapshot = SessionSnapshot.Empty;
    private uint? _bestLapMs;
    private int _lastCommittedLap;
    private readonly byte[] _previousPitStatuses = new byte[22];
    private readonly List<TelemetryPitEntryDto> _opponentPitEntries = [];
    private readonly List<TelemetryPitEntryDto> _playerPitEntries = [];
    private readonly List<TelemetryRetirementDto> _retirements = [];
    private readonly List<uint> _recentValidLapTimesMs = [];
    private readonly List<decimal> _recentFuelSamplesKgPerLap = [];
    private bool _hasPreviousLaps;
    private int _opponentPitSequence;
    private int _playerPitSequence;
    private int _retirementSequence;
    private int? _fuelSampleLap;
    private float? _fuelSampleKg;

    private readonly Action<string, SessionManifest, DateTimeOffset>? _onClosed;
    private readonly Func<TelemetryFuelSamplingOptions> _fuelSamplingOptions;

    public SessionAssembler(
        SessionStore store,
        bool simulated,
        Action<string, SessionManifest, DateTimeOffset>? onClosed = null,
        Func<TelemetryFuelSamplingOptions>? fuelSamplingOptions = null)
    {
        _store = store;
        _simulated = simulated;
        _onClosed = onClosed;
        _fuelSamplingOptions = fuelSamplingOptions ?? (() => new TelemetryFuelSamplingOptions());
    }

    /// <summary>Best-effort snapshot capture after a session is closed; never interrupts telemetry.</summary>
    private void NotifyClosed(DateTimeOffset now)
    {
        if (_writer is null || _onClosed is null)
        {
            return;
        }

        try
        {
            _onClosed(_writer.DirectoryPath, _writer.Manifest, now);
        }
        catch (Exception)
        {
            // Snapshot embedding is supplementary; raw session data and completion state stay valid.
        }
    }

    public SessionSnapshot Snapshot
    {
        get
        {
            lock (_gate)
            {
                return _snapshot;
            }
        }
    }

    public void Process(DecodedPacket packet, ReadOnlySpan<byte> rawDatagram, DateTimeOffset receivedAt)
    {
        lock (_gate)
        {
            var header = packet.Header;
            var frame = new RawTelemetryFrame
            {
                ReceivedAt = receivedAt,
                PacketId = header.PacketId,
                SessionTimeSeconds = header.SessionTimeSeconds,
                FrameIdentifier = header.FrameIdentifier,
                PayloadBase64 = Convert.ToBase64String(rawDatagram),
            };

            var uidHex = header.SessionUid.ToString("X16");
            if (_writer is not null && _writer.Manifest.GameSessionUid == uidHex)
            {
                if (_writer.Manifest.Status != StoredSessionStatus.Active)
                {
                    return;
                }

                AddSegmentFrame(frame);
                if (_segmentFrames.Count >= MaxBufferedFrames || _bufferedPayloadBytes >= MaxBufferedPayloadBytes)
                {
                    FlushSegment(receivedAt);
                }
            }
            else if (_writer is null && _pendingUid == header.SessionUid)
            {
                _pendingFrames.Add(frame);
                TrimPendingFrames();
                if (packet.Session is null || header.SessionUid == 0)
                {
                    return;
                }

                CreateSession(packet, packet.Session, receivedAt);
            }
            else
            {
                if (_writer is not null && _writer.Manifest.Status == StoredSessionStatus.Active)
                {
                    FlushSegment(receivedAt);
                    _writer.Close(StoredSessionStatus.StoppedIncomplete, receivedAt, "检测到新的游戏场次。");
                    NotifyClosed(receivedAt);
                }

                _writer = null;
                _previousPlayerLap = null;
                _latestStatus = null;
                _bestLapMs = null;
                _lastCommittedLap = 0;
                _pendingUid = header.SessionUid;
                _pendingFrames.Clear();
                _pendingFrames.Add(frame);

                if (packet.Session is null || header.SessionUid == 0)
                {
                    TrimPendingFrames();
                    return;
                }

                CreateSession(packet, packet.Session, receivedAt);
            }

            if (packet.Session is { } session)
            {
                ApplySession(packet, session, receivedAt);
            }

            if (packet.Status is { } status)
            {
                _latestStatus = status;
                _snapshot = _snapshot with
                {
                    TyreCompound = status.ActualTyreCompound,
                    TyreAgeLaps = status.TyresAgeLaps,
                    FuelKg = status.FuelInTankKg,
                };
                RecordFuelSample();
            }

            if (packet.Laps is { } laps)
            {
                ApplyLaps(laps, receivedAt);
            }

            if (packet.Event is { } raceEvent)
            {
                ApplyEvent(raceEvent, packet.Header.PlayerCarIndex, receivedAt);
            }

            if (packet.FinalClassification is { } classification)
            {
                ApplyClassification(classification, receivedAt);
            }

        }
    }

    private void RecordFuelSample()
    {
        if (_snapshot.SessionId is null || _snapshot.Complete)
        {
            return;
        }

        var lap = _snapshot.CurrentLap;
        if (lap <= 0 || _snapshot.FuelKg is not > 0f)
        {
            return;
        }

        var fuelKg = _snapshot.FuelKg.Value;
        if (_fuelSampleLap is not { } previousLap ||
            previousLap <= 0 ||
            _fuelSampleKg is not { } previousFuel ||
            lap < previousLap)
        {
            _fuelSampleLap = lap;
            _fuelSampleKg = fuelKg;
            return;
        }

        if (lap > previousLap)
        {
            var deltaLaps = lap - previousLap;
            var used = previousFuel - fuelKg;
            var options = _fuelSamplingOptions();
            if (deltaLaps > 0 &&
                used > 0 &&
                (decimal)used / deltaLaps <= options.MaxKgPerLap)
            {
                var sample = Math.Round((decimal)used / deltaLaps, 3);
                _recentFuelSamplesKgPerLap.Add(sample);
                var maxSamples = Math.Max(2, options.MaxSamples);
                while (_recentFuelSamplesKgPerLap.Count > maxSamples)
                {
                    _recentFuelSamplesKgPerLap.RemoveAt(0);
                }

                _snapshot = _snapshot with
                {
                    RecentFuelSamplesKgPerLap = _recentFuelSamplesKgPerLap.ToArray(),
                };
            }

            _fuelSampleLap = lap;
            _fuelSampleKg = fuelKg;
            return;
        }

        _fuelSampleKg = fuelKg;
    }

    private void CreateSession(DecodedPacket packet, SessionPacketData info, DateTimeOffset receivedAt)
    {
        var header = packet.Header;
        var startedAt = receivedAt - TimeSpan.FromSeconds(Math.Max(0, header.SessionTimeSeconds));
        var request = new SessionCreateRequest(
            header.Game,
            TrackNameCatalog.Resolve(info.TrackId),
            SessionTypeCatalog.Describe(info.SessionType),
            SessionTypeCatalog.DescribeLength(info.SessionLengthRaw, info.TotalLaps),
            startedAt,
            header.SessionUid,
            _simulated,
            info.Weather);
        _writer = _store.Create(request, receivedAt);
        _segmentFrames.AddRange(_pendingFrames);
        _pendingFrames.Clear();
        _bufferedPayloadBytes = _segmentFrames.Sum(item => item.PayloadBase64.Length);
        _writer.CommitEvent("SessionDetected", $"udp:{header.Game}", receivedAt, _simulated, receivedAt);
        _snapshot = new SessionSnapshot(
            _writer.Manifest.Id,
            true,
            false,
            _writer.Manifest.TrackName,
            _writer.Manifest.SessionType,
            _writer.Manifest.RaceLength,
            info.TotalLaps,
            0,
            null,
            null,
            null,
            null,
            null,
            null,
            info.TrackTemperatureC,
            info.AirTemperatureC,
            info.Weather,
            info.SafetyCarStatus,
            Array.Empty<TelemetryPitEntryDto>(),
            Array.Empty<TelemetryPitEntryDto>(),
            Array.Empty<TelemetryRetirementDto>(),
            Array.Empty<uint>(),
            Array.Empty<decimal>());
        Array.Clear(_previousPitStatuses);
        _hasPreviousLaps = false;
        _opponentPitEntries.Clear();
        _opponentPitSequence = 0;
        _playerPitEntries.Clear();
        _playerPitSequence = 0;
        _retirements.Clear();
        _retirementSequence = 0;
        _recentValidLapTimesMs.Clear();
        _recentFuelSamplesKgPerLap.Clear();
        _fuelSampleLap = null;
        _fuelSampleKg = null;
        if (_segmentFrames.Count >= MaxBufferedFrames || _bufferedPayloadBytes >= MaxBufferedPayloadBytes)
        {
            FlushSegment(receivedAt);
        }
    }

    public void StopIncomplete(string reason, DateTimeOffset now)
    {
        lock (_gate)
        {
            // Closing is idempotent, but stopping the receiver must not turn an already completed
            // session back into an incomplete one or recapture its snapshot at a later time.
            if (_writer is null || _writer.Manifest.Status != StoredSessionStatus.Active)
            {
                return;
            }

            FlushSegment(now);
            _writer.Close(StoredSessionStatus.StoppedIncomplete, now, reason);
            NotifyClosed(now);
            _snapshot = _snapshot with { HasActiveSession = false, Complete = false };
        }
    }

    private void ApplySession(DecodedPacket packet, SessionPacketData session, DateTimeOffset now)
    {
        if (_writer is null)
        {
            return;
        }

        _snapshot = _snapshot with
        {
            TotalLaps = session.TotalLaps,
            Weather = session.Weather,
            SafetyCarStatus = session.SafetyCarStatus,
            TrackName = TrackNameCatalog.Resolve(session.TrackId),
            SessionType = SessionTypeCatalog.Describe(session.SessionType),
            RaceLength = SessionTypeCatalog.DescribeLength(session.SessionLengthRaw, session.TotalLaps),
            TrackTemperatureC = session.TrackTemperatureC,
            AirTemperatureC = session.AirTemperatureC,
        };
        if (_writer.Manifest.Status == StoredSessionStatus.Active)
        {
            _writer.UpdateWeather(session.Weather, session.AirTemperatureC, session.TrackTemperatureC, now);
        }
    }

    private void ApplyLaps(LapPacketData laps, DateTimeOffset receivedAt)
    {
        var player = laps.Cars[laps.PlayerCarIndex];
        _snapshot = _snapshot with
        {
            CurrentLap = player.CurrentLapNumber,
            Position = player.CarPosition == 0 ? null : player.CarPosition,
        };
        var previousPlayerPit = _hasPreviousLaps
            ? _previousPitStatuses[laps.PlayerCarIndex]
            : player.PitStatus;
        if (_hasPreviousLaps &&
            _writer is not null &&
            _writer.Manifest.Status == StoredSessionStatus.Active &&
            previousPlayerPit != player.PitStatus &&
            (previousPlayerPit == 0 || player.PitStatus == 0))
        {
            var type = previousPlayerPit == 0 ? "PlayerPitEntry" : "PlayerPitExit";
            _writer.CommitEvent(
                type,
                JsonSerializer.Serialize(new
                {
                    lap = player.CurrentLapNumber,
                    pitStops = player.NumberOfPitStops,
                    from = previousPlayerPit,
                    to = player.PitStatus,
                }),
                receivedAt,
                _simulated,
                receivedAt);
            if (type == "PlayerPitEntry")
            {
                _playerPitSequence++;
                _playerPitEntries.Add(new TelemetryPitEntryDto(
                    laps.PlayerCarIndex,
                    player.NumberOfPitStops,
                    _playerPitSequence));
                while (_playerPitEntries.Count > 50)
                {
                    _playerPitEntries.RemoveAt(0);
                }

                _snapshot = _snapshot with { PlayerPitEntries = _playerPitEntries.ToArray() };
            }
        }
        if (_hasPreviousLaps)
        {
            var count = Math.Min(laps.Cars.Count, _previousPitStatuses.Length);
            var detected = false;
            for (var car = 0; car < count; car++)
            {
                if (car == laps.PlayerCarIndex)
                {
                    continue;
                }

                var currentPit = laps.Cars[car].PitStatus;
                if (_previousPitStatuses[car] == 0 && currentPit != 0)
                {
                    _opponentPitSequence++;
                    _opponentPitEntries.Add(new TelemetryPitEntryDto(
                        car,
                        laps.Cars[car].NumberOfPitStops,
                        _opponentPitSequence));
                    detected = true;
                }
            }

            if (detected)
            {
                while (_opponentPitEntries.Count > 50)
                {
                    _opponentPitEntries.RemoveAt(0);
                }

                _snapshot = _snapshot with { OpponentPitEntries = _opponentPitEntries.ToArray() };
            }
        }

        for (var car = 0; car < Math.Min(laps.Cars.Count, _previousPitStatuses.Length); car++)
        {
            _previousPitStatuses[car] = laps.Cars[car].PitStatus;
        }

        _hasPreviousLaps = true;
        if (_writer is null || _writer.Manifest.Status != StoredSessionStatus.Active)
        {
            _previousPlayerLap = player;
            return;
        }

        if (_previousPlayerLap is null ||
            player.CurrentLapNumber <= _previousPlayerLap.CurrentLapNumber)
        {
            _previousPlayerLap = player;
            return;
        }

        var previous = _previousPlayerLap;
        var completedLap = (int)previous.CurrentLapNumber;
        if (player.LastLapTimeMs > 0 && completedLap > _lastCommittedLap)
        {
            var record = new LapRecord
            {
                Id = Guid.CreateVersion7().ToString("N"),
                SessionId = _writer.Manifest.Id,
                LapNumber = completedLap,
                LapTimeMs = player.LastLapTimeMs,
                Valid = previous.CurrentLapInvalid == 0,
                ActualTyreCompound = _latestStatus?.ActualTyreCompound ?? 0,
                TyresAgeLaps = _latestStatus?.TyresAgeLaps ?? 0,
                FuelRemainingKg = _latestStatus?.FuelInTankKg,
                CompletedAt = receivedAt,
                Simulated = _simulated,
            };
            try
            {
                _writer.CommitLap(record, receivedAt);
                _lastCommittedLap = completedLap;
            }
            catch (DuplicateLapException)
            {
                _lastCommittedLap = completedLap;
            }

            if (record.Valid && (_bestLapMs is null || record.LapTimeMs < _bestLapMs))
            {
                _bestLapMs = record.LapTimeMs;
            }

            _writer.CommitEvent(
                "LapCompleted",
                JsonSerializer.Serialize(new { lap = completedLap, timeMs = player.LastLapTimeMs, valid = record.Valid }),
                receivedAt,
                _simulated,
                receivedAt);
            if (record.Valid)
            {
                _recentValidLapTimesMs.Add(record.LapTimeMs.Value);
                while (_recentValidLapTimesMs.Count > 5)
                {
                    _recentValidLapTimesMs.RemoveAt(0);
                }
            }

            _snapshot = _snapshot with
            {
                LastLapMs = player.LastLapTimeMs,
                BestLapMs = _bestLapMs,
                RecentValidLapTimesMs = _recentValidLapTimesMs.ToArray(),
            };
            FlushSegment(receivedAt);
        }

        _previousPlayerLap = player;
    }

    private void ApplyEvent(RaceEventData raceEvent, byte playerCarIndex, DateTimeOffset receivedAt)
    {
        _snapshot = raceEvent.Code switch
        {
            "SCAR" when raceEvent.SecondaryValue == 1 => _snapshot with { SafetyCarStatus = 0 },
            "SCAR" when raceEvent.SecondaryValue == 2 || raceEvent.SecondaryValue == 3 => _snapshot with { SafetyCarStatus = 0 },
            "SCAR" when raceEvent.VehicleIndex == 2 => _snapshot with { SafetyCarStatus = 2 },
            "SCAR" => _snapshot with { SafetyCarStatus = 1 },
            _ => _snapshot,
        };
        var type = raceEvent.Code switch
        {
            "SCAR" => "SafetyCar",
            "SEND" => "SessionEnded",
            "CHQF" => "ChequeredFlag",
            "RDFL" => "RedFlag",
            "SSTA" => "SessionStarted",
            "PENA" => "Penalty",
            "RTMT" => "Retirement",
            "FTLP" => "FastestLap",
            _ => null,
        };
        if (type is null || _writer is null || _writer.Manifest.Status != StoredSessionStatus.Active)
        {
            return;
        }

        if (raceEvent.Code == "RTMT" &&
            raceEvent.VehicleIndex is { } retiredCar &&
            _retirements.Any(item => item.CarIndex == retiredCar))
        {
            return;
        }

        _writer.CommitEvent(type, $"{raceEvent.Code}:{raceEvent.VehicleIndex}:{raceEvent.SecondaryValue}:{raceEvent.Number}", receivedAt, _simulated, receivedAt);
        if (raceEvent.Code == "RTMT" && raceEvent.VehicleIndex is { } car)
        {
            _retirementSequence++;
            _retirements.Add(new TelemetryRetirementDto(
                car,
                car == playerCarIndex,
                raceEvent.SecondaryValue ?? 0,
                _retirementSequence));
            while (_retirements.Count > 22)
            {
                _retirements.RemoveAt(0);
            }

            _snapshot = _snapshot with { Retirements = _retirements.ToArray() };
        }

        if (raceEvent.Code == "SEND")
        {
            FlushSegment(receivedAt);
            _writer.Close(StoredSessionStatus.Ended, receivedAt, null);
            NotifyClosed(receivedAt);
            _snapshot = _snapshot with { HasActiveSession = false, Complete = true };
        }
    }

    private void ApplyClassification(FinalClassificationData classification, DateTimeOffset receivedAt)
    {
        if (_writer is null || _writer.Manifest.Status != StoredSessionStatus.Active)
        {
            return;
        }

        _writer.CommitEvent(
            "FinalClassification",
            JsonSerializer.Serialize(classification.Entries.Select(item => new
            {
                item.Position,
                item.NumberOfLaps,
                item.ResultStatus,
                item.BestLapTimeMs,
            })),
            receivedAt,
            _simulated,
            receivedAt);
        FlushSegment(receivedAt);
        _writer.Close(StoredSessionStatus.Ended, receivedAt, null);
        NotifyClosed(receivedAt);
        _snapshot = _snapshot with { HasActiveSession = false, Complete = true };
    }

    private void AddSegmentFrame(RawTelemetryFrame frame)
    {
        _segmentFrames.Add(frame);
        _bufferedPayloadBytes += frame.PayloadBase64.Length;
    }

    private void FlushSegment(DateTimeOffset now)
    {
        if (_writer is null || _writer.Manifest.Status != StoredSessionStatus.Active || _segmentFrames.Count == 0)
        {
            return;
        }

        _writer.CommitRawSegment(_segmentFrames, now);
        _segmentFrames.Clear();
        _bufferedPayloadBytes = 0;
    }

    private void TrimPendingFrames()
    {
        while (_pendingFrames.Count > MaxBufferedFrames)
        {
            _pendingFrames.RemoveAt(0);
        }
    }
}

public static class SessionTypeCatalog
{
    public static string Describe(byte sessionType) => sessionType switch
    {
        >= 1 and <= 4 => "练习",
        >= 5 and <= 9 => "排位",
        >= 10 and <= 14 => "冲刺排位",
        15 or 16 or 17 => "正赛",
        18 => "计时赛",
        _ => "未识别场次",
    };

    public static string DescribeLength(byte sessionLength, byte totalLaps) => sessionLength switch
    {
        2 => "5 圈",
        3 => "25%",
        4 => "50%",
        5 => "长距离",
        6 => "100%",
        7 => "完整",
        _ => totalLaps > 0 ? $"{totalLaps} 圈" : "未知",
    };
}

public static class TrackNameCatalog
{
    private static readonly IReadOnlyDictionary<int, string> Names = new Dictionary<int, string>
    {
        [0] = "墨尔本",
        [1] = "上海国际赛车场",
        [2] = "巴林国际赛道",
        [3] = "巴塞罗那-加泰罗尼亚",
        [4] = "摩纳哥",
        [5] = "蒙特利尔",
        [6] = "保罗·里卡德",
        [7] = "银石",
        [8] = "霍根海姆",
        [9] = "亨格罗宁",
        [10] = "斯帕-弗朗科尔尚",
        [11] = "蒙扎",
        [12] = "新加坡滨海湾",
        [13] = "铃鹿",
        [14] = "亚斯码头",
        [15] = "美洲赛道",
        [16] = "因特拉戈斯",
        [17] = "红牛环",
        [18] = "索契",
        [19] = "墨西哥城",
        [20] = "巴库城市赛道",
        [25] = "河内",
        [26] = "赞德沃特",
        [27] = "伊莫拉",
        [28] = "卢赛尔",
        [29] = "吉达滨海赛道",
        [30] = "迈阿密",
        [31] = "拉斯维加斯",
    };

    public static string Resolve(sbyte trackId) =>
        trackId >= 0 && Names.TryGetValue(trackId, out var name) ? name : "未识别赛道";
}
