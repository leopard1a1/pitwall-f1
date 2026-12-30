using System.Buffers.Binary;
using PitWall.Contracts;
using PitWall.Telemetry;

namespace PitWall.Telemetry.Tests;

public sealed class F125CodecTests
{
    private readonly F125Codec _codec = new();

    [Fact]
    public void Session_packet_decodes_spec_offsets_without_trimming_unknown_fields()
    {
        var packet = Decode(F125PacketBuilder.Session());

        Assert.Equal(GameTitle.F1_25, packet.Header.Game);
        Assert.Equal(0x1122334455667788UL, packet.Header.SessionUid);
        Assert.Equal(123.5f, packet.Header.SessionTimeSeconds);
        var session = Assert.IsType<SessionPacketData>(packet.Session);
        Assert.Equal((byte)3, session.Weather);
        Assert.Equal((sbyte)33, session.TrackTemperatureC);
        Assert.Equal((sbyte)24, session.AirTemperatureC);
        Assert.Equal((byte)20, session.TotalLaps);
        Assert.Equal((ushort)5412, session.TrackLengthMetres);
        Assert.Equal((sbyte)1, session.TrackId);
        Assert.Equal((byte)15, session.SessionType);
        Assert.Equal((byte)2, session.SafetyCarStatus);
        Assert.Equal((byte)0, session.EqualCarPerformanceRaw);
        Assert.Equal((byte)1, session.RuleSetRaw);
        Assert.Equal(600u, session.TimeOfDayMinutes);
    }

    [Fact]
    public void Lap_packet_decodes_player_and_rival_and_null_for_unset_sectors()
    {
        var packet = Decode(F125PacketBuilder.Laps(player: 0, currentLap: 3, lastLapMs: 91_234, valid: false));
        var laps = packet.Laps!;

        Assert.Equal(22, laps.Cars.Count);
        Assert.Equal(91_234U, laps.Cars[0].LastLapTimeMs);
        Assert.Equal(28_450U, laps.Cars[0].Sector1Ms);
        Assert.Equal(64_200U, laps.Cars[0].Sector2Ms);
        Assert.Equal((byte)4, laps.Cars[0].CarPosition);
        Assert.Equal((byte)3, laps.Cars[0].CurrentLapNumber);
        Assert.Equal((byte)2, laps.Cars[0].NumberOfPitStops);
        Assert.Equal((byte)1, laps.Cars[0].CurrentLapInvalid);
        Assert.Equal(92_000U, laps.Cars[3].LastLapTimeMs);
        Assert.Equal((byte)1, laps.Cars[3].CarPosition);
        Assert.Null(laps.Cars[21].Sector1Ms);
    }

    [Fact]
    public void Telemetry_and_status_decode_selected_player_and_reject_non_finite_values()
    {
        var telemetry = Decode(F125PacketBuilder.Telemetry(player: 3)).Telemetry!;
        Assert.Equal((ushort)287, telemetry.SpeedKph);
        Assert.Equal(0.95f, telemetry.Throttle);
        Assert.Equal((sbyte)7, telemetry.Gear);
        Assert.Equal((ushort)402, telemetry.BrakesTemperatureC[2]);
        Assert.Equal(22.5f, telemetry.TyresPressurePsi[0]);

        var status = Decode(F125PacketBuilder.Status(player: 3)).Status!;
        Assert.Equal(18.4f, status.FuelInTankKg);
        Assert.Equal((byte)17, status.ActualTyreCompound);
        Assert.Equal((byte)4, status.TyresAgeLaps);
        Assert.Equal(1_234_567f, status.ErsStoreEnergyJoules);

        var corrupt = F125PacketBuilder.Telemetry();
        BinaryPrimitives.WriteSingleLittleEndian(corrupt.AsSpan(31), float.NaN);
        var result = _codec.Decode(corrupt);
        Assert.False(result.Success);
        Assert.Equal(TelemetryDecodeError.InvalidValue, result.Error);
    }

    [Fact]
    public void Events_and_final_classification_provide_end_and_result_signals()
    {
        var safetyCar = Decode(F125PacketBuilder.Event("SCAR", first: 2, second: 0));
        Assert.Equal("SCAR", safetyCar.Event!.Code);
        Assert.Equal((byte)2, safetyCar.Event.VehicleIndex);
        Assert.Equal((byte)0, safetyCar.Event.SecondaryValue);

        var ended = Decode(F125PacketBuilder.Event("SEND"));
        Assert.Equal("SEND", ended.Event!.Code);

        var classification = Decode(F125PacketBuilder.Classification(2)).FinalClassification!;
        Assert.Equal((byte)2, classification.NumberOfCars);
        Assert.Equal((byte)1, classification.Entries[0].Position);
        Assert.Equal((byte)3, classification.Entries[0].ResultStatus);
        Assert.Equal(90_001U, classification.Entries[1].BestLapTimeMs);
    }

    [Fact]
    public void Bad_frames_are_rejected_and_never_count_as_decoded()
    {
        var truncated = _codec.Decode(new byte[28]);
        Assert.Equal(TelemetryDecodeError.TruncatedHeader, truncated.Error);

        var wrongFormat = _codec.Decode(F125PacketBuilder.Create(753, 1, format: 2024));
        Assert.Equal(TelemetryDecodeError.WrongGame, wrongFormat.Error);

        var wrongYear = _codec.Decode(F125PacketBuilder.Create(753, 1, year: 24));
        Assert.Equal(TelemetryDecodeError.WrongGame, wrongYear.Error);

        var wrongVersion = _codec.Decode(F125PacketBuilder.Create(753, 1, version: 2));
        Assert.Equal(TelemetryDecodeError.UnsupportedVersion, wrongVersion.Error);

        var shortSession = _codec.Decode(F125PacketBuilder.Session()[..500]);
        Assert.Equal(TelemetryDecodeError.UnsupportedLength, shortSession.Error);

        var unknown = _codec.Decode(F125PacketBuilder.Create(64, 200));
        Assert.Equal(TelemetryDecodeError.UnsupportedPacketType, unknown.Error);

        var badIndex = _codec.Decode(F125PacketBuilder.Create(1352, 6, player: 22));
        Assert.Equal(TelemetryDecodeError.InvalidValue, badIndex.Error);

        var badCount = F125PacketBuilder.Session();
        badCount[47] = 50;
        Assert.Equal(TelemetryDecodeError.InvalidValue, _codec.Decode(badCount).Error);
    }

    [Fact]
    public void Registry_keeps_game_codecs_independent_and_capabilities_are_not_marked_capture_verified()
    {
        var registry = GameCodecRegistry.CreateDefault();
        Assert.True(registry.TryGet(GameTitle.F1_25, out var codec));
        Assert.Equal("f1-25-udp/1", codec.Version);
        Assert.False(codec.Capabilities.Source.VerifiedByRealCapture);
        Assert.Contains(codec.Capabilities.Fields, item => item.Support == ProtocolSupport.Unverified);
        Assert.False(registry.Decode(GameTitle.F1_23, F125PacketBuilder.Session()).Success);
    }

    [Fact]
    public void Shared_semantics_adapter_freezes_existing_f125_labels_tyres_and_event_meaning()
    {
        var semantics = GameSemanticsCatalog.For(GameTitle.F1_25);

        Assert.Equal("正赛", semantics.DescribeSessionType(15));
        Assert.Equal("冲刺排位", semantics.DescribeSessionType(10));
        Assert.Equal("计时赛", semantics.DescribeSessionType(18));
        Assert.Equal("50%", semantics.DescribeRaceLength(4, 20));
        Assert.Equal("完整", semantics.DescribeRaceLength(7, 20));
        Assert.Equal("上海国际赛车场", semantics.ResolveTrack(1));
        Assert.Equal("巴林国际赛道", semantics.ResolveTrack(2));
        Assert.Equal("C4", semantics.DescribeActualTyre(17, 17));
        Assert.Equal("雨胎（半雨）", semantics.DescribeActualTyre(7, 7));
        Assert.Equal("雨胎（全雨）", semantics.DescribeActualTyre(8, 8));
        Assert.Equal("未知", semantics.DescribeActualTyre(21, 17));

        var deployed = semantics.DescribeEvent(new RaceEventData("SCAR", 2, 0, null));
        Assert.Equal(TelemetryEventKind.VirtualSafetyCarDeployed, deployed.Kind);
        Assert.Equal("SafetyCar", deployed.StoredType);
        Assert.Equal((byte)2, deployed.SafetyCarStatus);
        var cleared = semantics.DescribeEvent(new RaceEventData("SCAR", 1, 2, null));
        Assert.Equal(TelemetryEventKind.SafetyCarCleared, cleared.Kind);
        Assert.Equal((byte)0, cleared.SafetyCarStatus);
        var normal = semantics.DescribeEvent(new RaceEventData("SCAR", 1, 0, null));
        Assert.Equal(TelemetryEventKind.SafetyCarDeployed, normal.Kind);
        Assert.Equal((byte)1, normal.SafetyCarStatus);
        Assert.Equal("SessionEnded", semantics.DescribeEvent(new RaceEventData("SEND", null, null, null)).StoredType);
        Assert.Null(semantics.DescribeEvent(new RaceEventData("F125_UNKNOWN", null, null, null)).StoredType);
    }

    private DecodedPacket Decode(byte[] packet)
    {
        var result = _codec.Decode(packet);
        Assert.True(result.Success, result.Message);
        return result.Packet!;
    }
}
