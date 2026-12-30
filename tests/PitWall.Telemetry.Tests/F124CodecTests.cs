using System.Buffers.Binary;
using PitWall.Contracts;
using PitWall.Core;

namespace PitWall.Telemetry.Tests;

public sealed class F124CodecTests
{
    private readonly F124Codec _codec = new();

    [Fact]
    public void Session_decodes_own_offsets_and_uses_f1_24_semantics()
    {
        var packet = Decode(F124PacketBuilder.Session(sessionType: 15, trackId: 3, sessionLength: 4));

        Assert.Equal(GameTitle.F1_24, packet.Header.Game);
        Assert.Equal((ushort)2024, packet.Header.PacketFormat);
        Assert.Equal((byte)24, packet.Header.GameYear);
        Assert.Equal(0x2424242424242424UL, packet.Header.SessionUid);
        var session = packet.Session!;
        Assert.Equal((byte)3, session.Weather);
        Assert.Equal((sbyte)33, session.TrackTemperatureC);
        Assert.Equal((sbyte)24, session.AirTemperatureC);
        Assert.Equal((byte)20, session.TotalLaps);
        Assert.Equal((ushort)5412, session.TrackLengthMetres);
        Assert.Equal((byte)15, session.SessionType);
        Assert.Equal((sbyte)3, session.TrackId);
        Assert.Equal((byte)2, session.SafetyCarStatus);
        Assert.Equal((byte)1, session.RuleSetRaw);
        Assert.Equal(600u, session.TimeOfDayMinutes);
        Assert.Equal((byte)4, session.SessionLengthRaw);
        Assert.Equal((byte)0, session.EqualCarPerformanceRaw);

        var semantics = GameSemanticsCatalog.For(GameTitle.F1_24);
        Assert.Equal("未确认场次（Race/Sprint）", semantics.DescribeSessionType(15));
        Assert.Equal("冲刺排位", semantics.DescribeSessionType(10));
        Assert.Equal("正赛变体 R2", semantics.DescribeSessionType(16));
        Assert.Equal("中赛程（Medium）", semantics.DescribeRaceLength(4, 20));
        Assert.Equal("巴林国际赛道", semantics.ResolveTrack(3));
        Assert.Equal("保罗·里卡德", semantics.ResolveTrack(1));
    }

    [Fact]
    public void Lap_telemetry_and_status_decode_57_byte_f124_elements()
    {
        var laps = Decode(F124PacketBuilder.Laps(player: 2, currentLap: 3, lastLapMs: 91_234, valid: false)).Laps!;
        Assert.Equal(22, laps.Cars.Count);
        Assert.Equal(2, laps.PlayerCarIndex);
        var player = laps.Cars[2];
        Assert.Equal(91_234U, player.LastLapTimeMs);
        Assert.Equal(28_450U, player.Sector1Ms);
        Assert.Equal(64_200U, player.Sector2Ms);
        Assert.Equal(2_100.5f, player.LapDistanceMetres);
        Assert.Equal(8_100.5f, player.TotalDistanceMetres);
        Assert.Equal((byte)4, player.CarPosition);
        Assert.Equal((byte)3, player.CurrentLapNumber);
        Assert.Equal((byte)1, player.PitStatus);
        Assert.Equal((byte)2, player.NumberOfPitStops);
        Assert.Equal((byte)1, player.CurrentLapInvalid);
        Assert.Equal((byte)2, player.ResultStatus);
        Assert.Equal((byte)4, player.DriverStatus);
        Assert.Equal((byte)6, player.GridPosition);
        Assert.Equal((byte)3, player.PenaltiesSeconds);
        Assert.Null(laps.Cars[21].Sector1Ms);

        var telemetry = Decode(F124PacketBuilder.Telemetry(player: 2)).Telemetry!;
        Assert.Equal((ushort)287, telemetry.SpeedKph);
        Assert.Equal(0.95f, telemetry.Throttle);
        Assert.Equal(-0.25f, telemetry.Steering);
        Assert.Equal(0.1f, telemetry.Brake);
        Assert.Equal((sbyte)7, telemetry.Gear);
        Assert.Equal((ushort)11_200, telemetry.EngineRpm);
        Assert.Equal((byte)1, telemetry.Drs);
        Assert.Equal((ushort)402, telemetry.BrakesTemperatureC[2]);
        Assert.Equal((byte)82, telemetry.TyresSurfaceTemperatureC[2]);
        Assert.Equal((byte)92, telemetry.TyresInnerTemperatureC[2]);
        Assert.Equal(24.5f, telemetry.TyresPressurePsi[2]);
        Assert.Equal((byte)0, telemetry.SurfaceTypes[2]);

        var status = Decode(F124PacketBuilder.Status(player: 2, compound: 21)).Status!;
        Assert.Equal(18.4f, status.FuelInTankKg);
        Assert.Equal(110f, status.FuelCapacityKg);
        Assert.Equal(6.5f, status.FuelRemainingLaps);
        Assert.Equal((byte)1, status.DrsAllowed);
        Assert.Equal((byte)21, status.ActualTyreCompound);
        Assert.Equal((byte)17, status.VisualTyreCompound);
        Assert.Equal((byte)4, status.TyresAgeLaps);
        Assert.Equal(1_234_567f, status.ErsStoreEnergyJoules);
        Assert.Equal((byte)2, status.ErsDeployMode);
        Assert.Equal("C0", GameSemanticsCatalog.For(GameTitle.F1_24).DescribeActualTyre(21, 17));
    }

    [Fact]
    public void Events_and_f124_final_classification_use_own_payload_and_45_byte_entries()
    {
        var fastest = Decode(F124PacketBuilder.Event("FTLP", first: 4, number: 91.25f)).Event!;
        Assert.Equal((byte)4, fastest.VehicleIndex);
        Assert.Equal(91.25f, fastest.Number);

        var retired = Decode(F124PacketBuilder.Event("RTMT", first: 5, second: 99)).Event!;
        Assert.Equal((byte)5, retired.VehicleIndex);
        Assert.Null(retired.SecondaryValue);

        var penalty = Decode(F124PacketBuilder.Event("PENA", first: 4, second: 9)).Event!;
        Assert.Equal((byte)4, penalty.SecondaryValue);
        Assert.Equal((byte)9, penalty.VehicleIndex);

        var ended = Decode(F124PacketBuilder.Event("SEND"));
        Assert.Equal(TelemetryEventKind.SessionEnded, GameSemanticsCatalog.For(GameTitle.F1_24).DescribeEvent(ended.Event!).Kind);
        Assert.Equal(TelemetryEventKind.ChequeredFlag, GameSemanticsCatalog.For(GameTitle.F1_24).DescribeEvent(Decode(F124PacketBuilder.Event("CHQF")).Event!).Kind);

        var vsc = Decode(F124PacketBuilder.Event("SCAR", first: 2, second: 0)).Event!;
        var vscMeaning = GameSemanticsCatalog.For(GameTitle.F1_24).DescribeEvent(vsc);
        Assert.Equal(TelemetryEventKind.VirtualSafetyCarDeployed, vscMeaning.Kind);
        Assert.Equal((byte)2, vscMeaning.SafetyCarStatus);
        var cleared = GameSemanticsCatalog.For(GameTitle.F1_24)
            .DescribeEvent(Decode(F124PacketBuilder.Event("SCAR", first: 1, second: 3)).Event!);
        Assert.Equal(TelemetryEventKind.SafetyCarCleared, cleared.Kind);
        Assert.Equal((byte)0, cleared.SafetyCarStatus);
        var returning = GameSemanticsCatalog.For(GameTitle.F1_24)
            .DescribeEvent(Decode(F124PacketBuilder.Event("SCAR", first: 1, second: 1)).Event!);
        Assert.Equal(TelemetryEventKind.Unknown, returning.Kind);
        Assert.Null(returning.SafetyCarStatus);

        var classification = Decode(F124PacketBuilder.Classification(2)).FinalClassification!;
        Assert.Equal((byte)2, classification.NumberOfCars);
        Assert.Equal((byte)1, classification.Entries[0].Position);
        Assert.Equal((byte)3, classification.Entries[0].ResultStatus);
        Assert.Null(classification.Entries[0].ResultReason);
        Assert.Equal(90_000U, classification.Entries[0].BestLapTimeMs);
        Assert.Equal(90_001U, classification.Entries[1].BestLapTimeMs);
    }

    [Fact]
    public void Bad_frames_are_rejected_without_partial_or_cross_game_decoding()
    {
        Assert.Equal(TelemetryDecodeError.TruncatedHeader, _codec.Decode(new byte[28]).Error);
        Assert.Equal(TelemetryDecodeError.WrongGame, _codec.Decode(F124PacketBuilder.Create(753, 1, format: 2025, year: 25)).Error);
        Assert.Equal(TelemetryDecodeError.WrongGame, _codec.Decode(F124PacketBuilder.Create(753, 1, format: 2023, year: 23)).Error);
        Assert.Equal(TelemetryDecodeError.WrongGame, _codec.Decode(F125PacketBuilder.Session()).Error);
        Assert.Equal(TelemetryDecodeError.WrongGame, _codec.Decode(F123PacketBuilder.Session()).Error);
        Assert.Equal(TelemetryDecodeError.UnsupportedVersion, _codec.Decode(F124PacketBuilder.Create(753, 1, version: 2)).Error);
        Assert.Equal(TelemetryDecodeError.UnsupportedPacketType, _codec.Decode(F124PacketBuilder.Create(64, 200)).Error);
        Assert.Equal(TelemetryDecodeError.UnsupportedLength, _codec.Decode(F124PacketBuilder.Session()[..752]).Error);
        Assert.Equal(TelemetryDecodeError.UnsupportedLength, _codec.Decode(F124PacketBuilder.Session().Concat(new byte[] { 0 }).ToArray()).Error);
        Assert.Equal(TelemetryDecodeError.UnsupportedLength, _codec.Decode(F124PacketBuilder.Create(644, 1)).Error);
        Assert.Equal(TelemetryDecodeError.UnsupportedLength, _codec.Decode(F124PacketBuilder.Create(1285, 2)[..1131]).Error);
        Assert.Equal(TelemetryDecodeError.InvalidValue, _codec.Decode(F124PacketBuilder.Telemetry()[..1352].Select((value, index) => index == 27 ? (byte)22 : value).ToArray()).Error);

        var badCount = F124PacketBuilder.Session();
        badCount[47] = 22;
        Assert.Equal(TelemetryDecodeError.InvalidValue, _codec.Decode(badCount).Error);
        var badForecast = F124PacketBuilder.Session();
        badForecast[155] = 65;
        Assert.Equal(TelemetryDecodeError.InvalidValue, _codec.Decode(badForecast).Error);
        var badSafety = F124PacketBuilder.Session(safetyCar: 4);
        Assert.Equal(TelemetryDecodeError.InvalidValue, _codec.Decode(badSafety).Error);

        var nonFinite = F124PacketBuilder.Telemetry();
        BinaryPrimitives.WriteSingleLittleEndian(nonFinite.AsSpan(31), float.NaN);
        Assert.Equal(TelemetryDecodeError.InvalidValue, _codec.Decode(nonFinite).Error);
        var outOfRange = F124PacketBuilder.Telemetry();
        BinaryPrimitives.WriteSingleLittleEndian(outOfRange.AsSpan(31), 1.5f);
        Assert.Equal(TelemetryDecodeError.InvalidValue, _codec.Decode(outOfRange).Error);

        var badClassification = F124PacketBuilder.Classification(0);
        badClassification[29] = 23;
        Assert.Equal(TelemetryDecodeError.InvalidValue, _codec.Decode(badClassification).Error);
        Assert.False(_codec.Decode(new byte[1352]).Success);
    }

    [Fact]
    public void Registry_registers_f124_only_when_the_catalog_promotes_it_and_never_falls_back()
    {
        var defaultRegistry = GameCodecRegistry.CreateDefault();
        Assert.False(defaultRegistry.TryGet(GameTitle.F1_24, out _));
        Assert.True(defaultRegistry.TryGet(GameTitle.F1_25, out _));

        var promoted = new TelemetrySupportCatalog(TelemetrySupportCatalog.Default.Games.Select(entry =>
            entry.Game == GameTitle.F1_24
                ? entry with
                {
                    SupportKind = TelemetrySupportKind.LiveTelemetry,
                    SyntheticFrameVerified = true,
                    RealCaptureSigned = true,
                    EvidenceReference = "docs/verification/1.0.1/f1-24.md",
                }
                : entry));
        var registry = GameCodecRegistry.CreateFromSupport(promoted);
        Assert.True(registry.TryGet(GameTitle.F1_24, out var codec));
        Assert.Equal("f1-24-udp/1", codec.Version);
        Assert.True(registry.TryGet(GameTitle.F1_23, out _));
        Assert.True(registry.Decode(GameTitle.F1_24, F124PacketBuilder.Session()).Success);
        Assert.False(registry.Decode(GameTitle.F1_24, F125PacketBuilder.Session()).Success);
        Assert.False(registry.Decode(GameTitle.F1_24, F123PacketBuilder.Session()).Success);
        Assert.False(codec.Capabilities.Source.VerifiedByRealCapture);
        Assert.Contains(codec.Capabilities.Fields, item => item.Support == ProtocolSupport.NotProvidedByGame);
    }

    private DecodedPacket Decode(byte[] packet)
    {
        var result = _codec.Decode(packet);
        Assert.True(result.Success, result.Message);
        return result.Packet!;
    }
}
