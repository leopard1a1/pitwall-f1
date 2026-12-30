using System.Buffers.Binary;
using PitWall.Contracts;
using PitWall.Core;

namespace PitWall.Telemetry.Tests;

public sealed class F123CodecTests
{
    private readonly F123Codec _codec = new();

    [Fact]
    public void Session_decodes_644_bytes_and_f1_23_own_enums_and_tracks()
    {
        var packet = Decode(F123PacketBuilder.Session(sessionType: 10, trackId: 1, sessionLength: 3));

        Assert.Equal(GameTitle.F1_23, packet.Header.Game);
        Assert.Equal((ushort)2023, packet.Header.PacketFormat);
        Assert.Equal((byte)23, packet.Header.GameYear);
        Assert.Equal(0x2323232323232323UL, packet.Header.SessionUid);
        var session = packet.Session!;
        Assert.Equal((byte)3, session.Weather);
        Assert.Equal((sbyte)33, session.TrackTemperatureC);
        Assert.Equal((sbyte)24, session.AirTemperatureC);
        Assert.Equal((byte)20, session.TotalLaps);
        Assert.Equal((ushort)5412, session.TrackLengthMetres);
        Assert.Equal((byte)10, session.SessionType);
        Assert.Equal((sbyte)1, session.TrackId);
        Assert.Equal((byte)2, session.SafetyCarStatus);
        Assert.Equal((byte)1, session.RuleSetRaw);
        Assert.Equal(600u, session.TimeOfDayMinutes);
        Assert.Equal((byte)3, session.SessionLengthRaw);
        Assert.Equal((byte)0, session.EqualCarPerformanceRaw);

        var semantics = GameSemanticsCatalog.For(GameTitle.F1_23);
        Assert.Equal("未确认场次（R/R2/R3）", semantics.DescribeSessionType(10));
        Assert.Equal("练习", semantics.DescribeSessionType(1));
        Assert.Equal("排位", semantics.DescribeSessionType(8));
        Assert.Equal("计时赛", semantics.DescribeSessionType(13));
        Assert.Equal("短赛程（Short）", semantics.DescribeRaceLength(3, 20));
        Assert.Equal("保罗·里卡德", semantics.ResolveTrack(1));
        Assert.Equal("上海国际赛车场", semantics.ResolveTrack(2));
        Assert.Equal("未识别赛道", semantics.ResolveTrack(32 + 1));
    }

    [Fact]
    public void Lap_telemetry_and_status_decode_f1_23_50_byte_lap_layout_and_other_arrays()
    {
        var laps = Decode(F123PacketBuilder.Laps(player: 4, currentLap: 5, lastLapMs: 91_234, valid: false)).Laps!;
        Assert.Equal(22, laps.Cars.Count);
        Assert.Equal(4, laps.PlayerCarIndex);
        var player = laps.Cars[4];
        Assert.Equal(91_234U, player.LastLapTimeMs);
        Assert.Equal(28_450U, player.Sector1Ms);
        Assert.Equal(64_200U, player.Sector2Ms);
        Assert.Equal(2_100.5f, player.LapDistanceMetres);
        Assert.Equal(8_100.5f, player.TotalDistanceMetres);
        Assert.Equal((byte)4, player.CarPosition);
        Assert.Equal((byte)5, player.CurrentLapNumber);
        Assert.Equal((byte)1, player.PitStatus);
        Assert.Equal((byte)2, player.NumberOfPitStops);
        Assert.Equal((byte)1, player.CurrentLapInvalid);
        Assert.Equal((byte)2, player.ResultStatus);
        Assert.Equal((byte)4, player.DriverStatus);
        Assert.Equal((byte)6, player.GridPosition);
        Assert.Equal((byte)3, player.PenaltiesSeconds);
        Assert.Null(laps.Cars[21].Sector2Ms);

        var telemetry = Decode(F123PacketBuilder.Telemetry(player: 4)).Telemetry!;
        Assert.Equal((ushort)287, telemetry.SpeedKph);
        Assert.Equal(0.95f, telemetry.Throttle);
        Assert.Equal(-0.25f, telemetry.Steering);
        Assert.Equal((sbyte)7, telemetry.Gear);
        Assert.Equal((ushort)11_200, telemetry.EngineRpm);
        Assert.Equal((byte)1, telemetry.Drs);
        Assert.Equal((ushort)402, telemetry.BrakesTemperatureC[2]);
        Assert.Equal(24.5f, telemetry.TyresPressurePsi[2]);

        var status = Decode(F123PacketBuilder.Status(player: 4, compound: 21)).Status!;
        Assert.Equal(18.4f, status.FuelInTankKg);
        Assert.Equal((byte)21, status.ActualTyreCompound);
        Assert.Equal((byte)17, status.VisualTyreCompound);
        Assert.Equal((byte)4, status.TyresAgeLaps);
        Assert.Equal(1_234_567f, status.ErsStoreEnergyJoules);
        Assert.Equal((byte)2, status.ErsDeployMode);
        Assert.Equal("C0", GameSemanticsCatalog.For(GameTitle.F1_23).DescribeActualTyre(21, 17));
    }

    [Fact]
    public void Events_use_f1_23_payloads_and_do_not_invent_scar_or_reasons()
    {
        var fastest = Decode(F123PacketBuilder.Event("FTLP", first: 4, number: 91.25f)).Event!;
        Assert.Equal((byte)4, fastest.VehicleIndex);
        Assert.Equal(91.25f, fastest.Number);

        var retired = Decode(F123PacketBuilder.Event("RTMT", first: 5, second: 99)).Event!;
        Assert.Equal((byte)5, retired.VehicleIndex);
        Assert.Null(retired.SecondaryValue);
        var redFlag = Decode(F123PacketBuilder.Event("RDFL", first: 99)).Event!;
        Assert.Null(redFlag.SecondaryValue);

        var penalty = Decode(F123PacketBuilder.Event("PENA", first: 4, second: 9)).Event!;
        Assert.Equal((byte)4, penalty.SecondaryValue);
        Assert.Equal((byte)9, penalty.VehicleIndex);
        Assert.Equal("SEND", Decode(F123PacketBuilder.Event("SEND")).Event!.Code);
        Assert.Null(Decode(F123PacketBuilder.Event("SEND")).Event!.SecondaryValue);

        var scar = Decode(F123PacketBuilder.Event("SCAR", first: 2, second: 0)).Event!;
        Assert.Equal("SCAR", scar.Code);
        Assert.Equal(TelemetryEventKind.Unknown, GameSemanticsCatalog.For(GameTitle.F1_23).DescribeEvent(scar).Kind);

        var classification = Decode(F123PacketBuilder.Classification(2)).FinalClassification!;
        Assert.Equal((byte)2, classification.NumberOfCars);
        Assert.Equal((byte)1, classification.Entries[0].Position);
        Assert.Null(classification.Entries[0].ResultReason);
        Assert.Equal(90_000U, classification.Entries[0].BestLapTimeMs);
        Assert.Equal(90_001U, classification.Entries[1].BestLapTimeMs);
    }

    [Fact]
    public void Bad_frames_are_rejected_without_partial_or_cross_game_decoding()
    {
        Assert.Equal(TelemetryDecodeError.TruncatedHeader, _codec.Decode(new byte[28]).Error);
        Assert.Equal(TelemetryDecodeError.WrongGame, _codec.Decode(F123PacketBuilder.Create(644, 1, format: 2024, year: 24)).Error);
        Assert.Equal(TelemetryDecodeError.WrongGame, _codec.Decode(F124PacketBuilder.Session()).Error);
        Assert.Equal(TelemetryDecodeError.WrongGame, _codec.Decode(F125PacketBuilder.Session()).Error);
        Assert.Equal(TelemetryDecodeError.UnsupportedVersion, _codec.Decode(F123PacketBuilder.Create(644, 1, version: 2)).Error);
        Assert.Equal(TelemetryDecodeError.UnsupportedPacketType, _codec.Decode(F123PacketBuilder.Create(64, 200)).Error);
        Assert.Equal(TelemetryDecodeError.UnsupportedLength, _codec.Decode(F123PacketBuilder.Session()[..643]).Error);
        Assert.Equal(TelemetryDecodeError.UnsupportedLength, _codec.Decode(F123PacketBuilder.Session().Concat(new byte[] { 0 }).ToArray()).Error);
        Assert.Equal(TelemetryDecodeError.UnsupportedLength, _codec.Decode(F123PacketBuilder.Create(753, 1)).Error);
        Assert.Equal(TelemetryDecodeError.UnsupportedLength, _codec.Decode(F123PacketBuilder.Create(1131, 2).Concat(new byte[] { 0 }).ToArray()).Error);
        Assert.Equal(TelemetryDecodeError.UnsupportedLength, _codec.Decode(F123PacketBuilder.Create(1042, 8)).Error);
        Assert.Equal(TelemetryDecodeError.InvalidValue, _codec.Decode(F123PacketBuilder.Telemetry().Select((value, index) => index == 27 ? (byte)22 : value).ToArray()).Error);

        var badCount = F123PacketBuilder.Session();
        badCount[47] = 22;
        Assert.Equal(TelemetryDecodeError.InvalidValue, _codec.Decode(badCount).Error);
        var badForecast = F123PacketBuilder.Session();
        badForecast[155] = 57;
        Assert.Equal(TelemetryDecodeError.InvalidValue, _codec.Decode(badForecast).Error);
        Assert.Equal(TelemetryDecodeError.InvalidValue, _codec.Decode(F123PacketBuilder.Session(safetyCar: 4)).Error);

        var nonFinite = F123PacketBuilder.Status();
        BinaryPrimitives.WriteSingleLittleEndian(nonFinite.AsSpan(29 + 5), float.NaN);
        Assert.Equal(TelemetryDecodeError.InvalidValue, _codec.Decode(nonFinite).Error);
        var negativeFuel = F123PacketBuilder.Status();
        BinaryPrimitives.WriteSingleLittleEndian(negativeFuel.AsSpan(29 + 5), -1f);
        Assert.Equal(TelemetryDecodeError.InvalidValue, _codec.Decode(negativeFuel).Error);
        var outOfRange = F123PacketBuilder.Telemetry();
        BinaryPrimitives.WriteSingleLittleEndian(outOfRange.AsSpan(31), -0.5f);
        Assert.Equal(TelemetryDecodeError.InvalidValue, _codec.Decode(outOfRange).Error);

        var badClassification = F123PacketBuilder.Classification(0);
        badClassification[29] = 23;
        Assert.Equal(TelemetryDecodeError.InvalidValue, _codec.Decode(badClassification).Error);
        Assert.False(_codec.Decode(new byte[1131]).Success);
    }

    [Fact]
    public void Registry_registers_signed_f123_and_stops_when_catalog_rolls_back()
    {
        var defaultRegistry = GameCodecRegistry.CreateDefault();
        Assert.True(defaultRegistry.TryGet(GameTitle.F1_23, out var signedCodec));
        Assert.True(defaultRegistry.TryGet(GameTitle.F1_25, out _));
        Assert.False(defaultRegistry.TryGet(GameTitle.F1_24, out _));
        Assert.Equal("f1-23-udp/1", signedCodec.Version);
        Assert.True(signedCodec.Capabilities.Source.VerifiedByRealCapture);
        Assert.True(defaultRegistry.Decode(GameTitle.F1_23, F123PacketBuilder.Session()).Success);
        Assert.False(defaultRegistry.Decode(GameTitle.F1_23, F124PacketBuilder.Session()).Success);
        Assert.False(defaultRegistry.Decode(GameTitle.F1_23, F125PacketBuilder.Session()).Success);
        Assert.Contains(signedCodec.Capabilities.Fields, item => item.Support == ProtocolSupport.NotProvidedByGame);

        var rolledBack = new TelemetrySupportCatalog(TelemetrySupportCatalog.Default.Games.Select(entry =>
            entry.Game == GameTitle.F1_23
                ? entry with
                {
                    SupportKind = TelemetrySupportKind.LocalPlan,
                    SyntheticFrameVerified = false,
                    RealCaptureSigned = true,
                    EvidenceReference = "docs/verification/1.0.1/f1-23.md",
                }
                : entry));
        var rolledBackRegistry = GameCodecRegistry.CreateFromSupport(rolledBack);
        Assert.False(rolledBackRegistry.TryGet(GameTitle.F1_23, out _));
        Assert.True(rolledBackRegistry.TryGet(GameTitle.F1_25, out _));
    }

    private DecodedPacket Decode(byte[] packet)
    {
        var result = _codec.Decode(packet);
        Assert.True(result.Success, result.Message);
        return result.Packet!;
    }
}
