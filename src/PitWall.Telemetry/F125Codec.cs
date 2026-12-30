using System.Buffers.Binary;
using PitWall.Contracts;

namespace PitWall.Telemetry;

/// <summary>
/// Decoder for the F1 25 UDP layout (packet format 2025). Wire offsets are based on the published
/// 2025 packet layout; conformance still requires real PC capture evidence before claiming game support.
/// </summary>
public sealed class F125Codec : IGameCodec
{
    public const ushort PacketFormat = 2025;
    public const byte GameYear = 25;
    private const int HeaderLength = 29;
    private const int MaxCars = 22;

    public GameTitle Game => GameTitle.F1_25;
    public string Version => "f1-25-udp/1";

    public GameCodecCapabilities Capabilities { get; } = new(
        GameTitle.F1_25,
        "f1-25-udp/1",
        [
            new("场次、赛道、当前/总圈、比赛状态", ProtocolSupport.SpecifiedByProtocol, "Session 与 Lap Data 包；需真实抓包核对。"),
            new("当前与预报天气、气温/赛道温度", ProtocolSupport.SpecifiedByProtocol, "Session 包。"),
            new("玩家圈速、名次、无效圈、进站状态", ProtocolSupport.SpecifiedByProtocol, "Lap Data 包。"),
            new("速度、油门、刹车、挡位、轮胎温度/压力", ProtocolSupport.SpecifiedByProtocol, "Car Telemetry 包。"),
            new("燃油、轮胎配方/年龄、ERS、DRS 允许状态", ProtocolSupport.SpecifiedByProtocol, "Car Status 包。"),
            new("对手逐圈状态与进站", ProtocolSupport.SpecifiedByProtocol, "Lap Data 包含 22 辆车；仅采用游戏直接提供字段。"),
            new("安全车/虚拟安全车", ProtocolSupport.SpecifiedByProtocol, "Session 状态与 SCAR 事件；需真实比赛核对。"),
            new("最终排名与完赛信号", ProtocolSupport.SpecifiedByProtocol, "Event(SEND/CHQF) 与 Final Classification 包。"),
            new("冲刺赛与正赛的明确区分", ProtocolSupport.Unverified, "2025 规范将部分场次标为 Race 变体；真实冲刺赛抓包前不自动猜测场次类型。"),
            new("玩家姓名、车队官方标识", ProtocolSupport.NotProvidedByGame, "不读取也不使用游戏官方素材；参与者展示名需单独验证。"),
        ],
        new("EA SPORTS F1 25 UDP specification（社区整理）", "https://github.com/MacManley/f1-25-udp", "2026-12-29", false));

    public CodecResult Decode(ReadOnlySpan<byte> datagram)
    {
        try
        {
            return DecodeCore(datagram);
        }
        catch (InvalidDataException exception)
        {
            return CodecResult.Fail(TelemetryDecodeError.InvalidValue, exception.Message);
        }
    }

    private CodecResult DecodeCore(ReadOnlySpan<byte> datagram)
    {
        if (datagram.Length < HeaderLength)
        {
            return CodecResult.Fail(TelemetryDecodeError.TruncatedHeader, "数据包短于 29 字节头部。");
        }

        var format = BinaryPrimitives.ReadUInt16LittleEndian(datagram);
        var gameYear = datagram[2];
        var major = datagram[3];
        var minor = datagram[4];
        var packetVersion = datagram[5];
        var packetId = datagram[6];
        if (format != PacketFormat || gameYear != GameYear)
        {
            return CodecResult.Fail(
                TelemetryDecodeError.WrongGame,
                $"不是 F1 25 数据：格式 {format}、年份 {gameYear}。");
        }

        if (packetVersion != 1)
        {
            return CodecResult.Fail(TelemetryDecodeError.UnsupportedVersion, $"不支持的包版本 {packetVersion}。");
        }

        var header = new PacketHeader(
            Game,
            format,
            gameYear,
            major,
            minor,
            packetVersion,
            packetId,
            BinaryPrimitives.ReadUInt64LittleEndian(datagram[7..]),
            ReadFloat(datagram, 15),
            BinaryPrimitives.ReadUInt32LittleEndian(datagram[19..]),
            BinaryPrimitives.ReadUInt32LittleEndian(datagram[23..]),
            datagram[27],
            datagram[28]);

        if (!float.IsFinite(header.SessionTimeSeconds) || header.SessionTimeSeconds < 0)
        {
            return CodecResult.Fail(TelemetryDecodeError.InvalidValue, "场次时间不是有限非负数。");
        }

        if (header.PlayerCarIndex >= MaxCars)
        {
            return CodecResult.Fail(TelemetryDecodeError.InvalidValue, "玩家车辆索引越界。");
        }

        return packetId switch
        {
            1 when datagram.Length != 753 => WrongLength("Session", 753, datagram.Length),
            1 => CodecResult.Ok(new DecodedPacket { Header = header, Session = DecodeSession(datagram) }),
            2 when datagram.Length != 1285 => WrongLength("Lap Data", 1285, datagram.Length),
            2 => CodecResult.Ok(new DecodedPacket { Header = header, Laps = DecodeLaps(datagram, header) }),
            3 when datagram.Length != 45 => WrongLength("Event", 45, datagram.Length),
            3 => DecodeEvent(datagram, header),
            6 when datagram.Length != 1352 => WrongLength("Car Telemetry", 1352, datagram.Length),
            6 => CodecResult.Ok(new DecodedPacket { Header = header, Telemetry = DecodeTelemetry(datagram, header) }),
            7 when datagram.Length != 1239 => WrongLength("Car Status", 1239, datagram.Length),
            7 => CodecResult.Ok(new DecodedPacket { Header = header, Status = DecodeStatus(datagram, header) }),
            8 when datagram.Length != 1042 => WrongLength("Final Classification", 1042, datagram.Length),
            8 => CodecResult.Ok(new DecodedPacket { Header = header, FinalClassification = DecodeClassification(datagram) }),
            _ => CodecResult.Fail(TelemetryDecodeError.UnsupportedPacketType, $"不支持的包类型 {packetId} 或长度。"),
        };
    }

    private static SessionPacketData DecodeSession(ReadOnlySpan<byte> data)
    {
        var marshalZones = data[47];
        var forecasts = data[155];
        if (marshalZones > 21 || forecasts > 64)
        {
            throw new InvalidDataException("Session 包的数组计数越界。");
        }

        return new SessionPacketData(
            data[29],
            unchecked((sbyte)data[30]),
            unchecked((sbyte)data[31]),
            data[32],
            BinaryPrimitives.ReadUInt16LittleEndian(data[33..]),
            data[35],
            unchecked((sbyte)data[36]),
            data[37],
            BinaryPrimitives.ReadUInt16LittleEndian(data[38..]),
            BinaryPrimitives.ReadUInt16LittleEndian(data[40..]),
            data[153],
            data[708],
            data[695],
            data[700],
            BinaryPrimitives.ReadUInt32LittleEndian(data[696..]));
    }

    private static LapPacketData DecodeLaps(ReadOnlySpan<byte> data, PacketHeader header)
    {
        var cars = new LapData[MaxCars];
        for (var index = 0; index < MaxCars; index++)
        {
            var offset = HeaderLength + index * 57;
            cars[index] = new LapData(
                BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]),
                BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 4)..]),
                CombineMinuteSeconds(data[(offset + 10)..], data[(offset + 8)..]),
                CombineMinuteSeconds(data[(offset + 13)..], data[(offset + 11)..]),
                ReadFloat(data, offset + 20),
                ReadFloat(data, offset + 24),
                data[offset + 32],
                data[offset + 33],
                data[offset + 34],
                data[offset + 35],
                data[offset + 37],
                data[offset + 45],
                data[offset + 44],
                data[offset + 43],
                data[offset + 38]);
        }

        if (header.PlayerCarIndex >= MaxCars)
        {
            throw new InvalidDataException("玩家车辆索引越界。");
        }

        return new LapPacketData(header.PlayerCarIndex, cars);
    }

    private static uint? CombineMinuteSeconds(ReadOnlySpan<byte> minutesSpan, ReadOnlySpan<byte> millisecondsSpan)
    {
        var minutes = minutesSpan[0];
        var milliseconds = BinaryPrimitives.ReadUInt16LittleEndian(millisecondsSpan);
        return minutes == 255 || milliseconds == 65535
            ? null
            : (uint)(minutes * 60_000 + milliseconds);
    }

    private static CarTelemetryData DecodeTelemetry(ReadOnlySpan<byte> data, PacketHeader header)
    {
        var offset = HeaderLength + header.PlayerCarIndex * 60;
        var brakes = new ushort[4];
        var surfaces = new byte[4];
        var inner = new byte[4];
        var pressures = new float[4];
        var surfaceTypes = new byte[4];
        for (var wheel = 0; wheel < 4; wheel++)
        {
            brakes[wheel] = BinaryPrimitives.ReadUInt16LittleEndian(data[(offset + 22 + wheel * 2)..]);
            surfaces[wheel] = data[offset + 30 + wheel];
            inner[wheel] = data[offset + 34 + wheel];
            pressures[wheel] = ReadFloat(data, offset + 40 + wheel * 4);
            surfaceTypes[wheel] = data[offset + 56 + wheel];
            if (!float.IsFinite(pressures[wheel]) || pressures[wheel] < 0)
            {
                pressures[wheel] = 0;
            }
        }

        return new CarTelemetryData(
            BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]),
            Math.Clamp(ReadFloat(data, offset + 2), 0f, 1f),
            Math.Clamp(ReadFloat(data, offset + 6), -1f, 1f),
            Math.Clamp(ReadFloat(data, offset + 10), 0f, 1f),
            unchecked((sbyte)data[offset + 15]),
            BinaryPrimitives.ReadUInt16LittleEndian(data[(offset + 16)..]),
            data[offset + 18],
            brakes,
            surfaces,
            inner,
            BinaryPrimitives.ReadUInt16LittleEndian(data[(offset + 38)..]),
            pressures,
            surfaceTypes);
    }

    private static CarStatusData DecodeStatus(ReadOnlySpan<byte> data, PacketHeader header)
    {
        var offset = HeaderLength + header.PlayerCarIndex * 55;
        return new CarStatusData(
            ReadFloat(data, offset + 5),
            ReadFloat(data, offset + 9),
            ReadFloat(data, offset + 13),
            data[offset + 22],
            data[offset + 25],
            data[offset + 26],
            data[offset + 27],
            unchecked((sbyte)data[offset + 28]),
            ReadFloat(data, offset + 37),
            data[offset + 41],
            data[offset + 54]);
    }

    private static CodecResult DecodeEvent(ReadOnlySpan<byte> data, PacketHeader header)
    {
        var code = System.Text.Encoding.ASCII.GetString(data.Slice(29, 4));
        byte? vehicle = null;
        byte? secondary = null;
        float? number = null;
        switch (code)
        {
            case "SSTA":
            case "SEND":
            case "CHQF":
            case "LGOT":
            case "RDFL":
            case "DRSE":
            case "DRSD":
                break;
            case "SCAR":
                vehicle = data[33];
                secondary = data[34];
                break;
            case "RTMT":
            case "RCWN":
                vehicle = data[33];
                secondary = data[34];
                break;
            case "FTLP":
                vehicle = data[33];
                number = ReadFloat(data, 34);
                break;
            case "PENA":
                vehicle = data[35];
                secondary = data[33];
                break;
            default:
                secondary = data[33];
                break;
        }

        return CodecResult.Ok(new DecodedPacket
        {
            Header = header,
            Event = new RaceEventData(code, vehicle, secondary, number),
        });
    }

    private static FinalClassificationData DecodeClassification(ReadOnlySpan<byte> data)
    {
        var count = Math.Min(data[29], (byte)MaxCars);
        var entries = new FinalClassificationEntry[count];
        for (var index = 0; index < count; index++)
        {
            var offset = 30 + index * 46;
            entries[index] = new FinalClassificationEntry(
                data[offset],
                data[offset + 1],
                data[offset + 2],
                data[offset + 3],
                data[offset + 4],
                data[offset + 5],
                data[offset + 6],
                BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 7)..]));
        }

        return new FinalClassificationData(count, entries);
    }

    private static float ReadFloat(ReadOnlySpan<byte> data, int offset)
    {
        var value = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
        return float.IsFinite(value)
            ? value
            : throw new InvalidDataException("数据包含非有限浮点值。");
    }

    private static CodecResult WrongLength(string name, int expected, int actual) =>
        CodecResult.Fail(
            TelemetryDecodeError.UnsupportedLength,
            $"{name} 包应为 {expected} 字节，实际 {actual} 字节。");
}
