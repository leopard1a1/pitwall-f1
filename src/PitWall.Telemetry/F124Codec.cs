using System.Buffers.Binary;
using System.Text;
using PitWall.Contracts;

namespace PitWall.Telemetry;

/// <summary>
/// Independent F1 24 (packet format 2024) decoder. Packet lengths, offsets, events and results are
/// owned by this file; no F1 23 or F1 25 production constant is consulted.
/// </summary>
public sealed class F124Codec : IGameCodec
{
    public const ushort PacketFormat = 2024;
    public const byte GameYear = 24;
    private const int HeaderLength = 29;
    private const int MaxCars = 22;

    public GameTitle Game => GameTitle.F1_24;
    public string Version => "f1-24-udp/1";

    public GameCodecCapabilities Capabilities { get; } = new(
        GameTitle.F1_24,
        "f1-24-udp/1",
        [
            new("场次、赛道、当前/总圈、比赛状态", ProtocolSupport.SpecifiedByProtocol, "F1 24 Session 与 Lap Data；协议有定义，真实抓包尚未签收。"),
            new("当前天气、气温/赛道温度", ProtocolSupport.SpecifiedByProtocol, "F1 24 Session 偏移；不把预报数组作为已验证能力。"),
            new("玩家圈速、名次、无效圈、进站状态", ProtocolSupport.SpecifiedByProtocol, "Lap Data 22 车、57 字节/车；分段缺失哨兵未确认。"),
            new("22 车逐圈状态与进站", ProtocolSupport.SpecifiedByProtocol, "Lap Data 固定 22 车槽位。"),
            new("速度、油门、刹车、转向、挡位、转速、DRS、轮温/胎压", ProtocolSupport.SpecifiedByProtocol, "Car Telemetry，四轮顺序 RL/RR/FL/FR。"),
            new("燃油、轮胎实际/视觉配方、年龄、ERS 能量/模式、DRS 允许", ProtocolSupport.SpecifiedByProtocol, "Car Status 玩家车；ERS 只提供焦耳，不提供百分比。"),
            new("安全车/虚拟安全车", ProtocolSupport.SpecifiedByProtocol, "Session 状态与 F1 24 SCAR safetyCarType/eventType；真实场景尚未验证。"),
            new("事件、方格旗与结束信号", ProtocolSupport.SpecifiedByProtocol, "F1 24 独立事件表；SEND/CHQF 不保证最终分类已到达。"),
            new("最终排名与分类", ProtocolSupport.SpecifiedByProtocol, "Final Classification 1020 字节、45 字节/条，最佳圈在 +6；无 resultReason。"),
            new("冲刺赛与正赛的明确区分", ProtocolSupport.Unverified, "F1 24 会话表无独立 Sprint Race 类型；15 不自动判定为正赛，需真实抓包。"),
            new("ResultReason、退赛原因、ERS 百分比", ProtocolSupport.NotProvidedByGame, "F1 24 未提供这些字段；不以占位值伪装读数。"),
            new("分段缺失哨兵、无圈速值、未知枚举、未知事件码", ProtocolSupport.Unverified, "保留原始码，缺失/未知不猜测；真实抓包尚未签收。"),
        ],
        new(
            "EA SPORTS F1 24 UDP Specification（官方 v27.2x；vandorst 结构体转录与 racehub 镜像交叉核对）",
            "https://forums.ea.com/discussions/f1-24-general-discussion-en/f1-24-udp-specification/8369125",
            "2026-12-30",
            false));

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

    private CodecResult DecodeCore(ReadOnlySpan<byte> data)
    {
        if (data.Length < HeaderLength)
        {
            return CodecResult.Fail(TelemetryDecodeError.TruncatedHeader, "数据包短于 29 字节头部。");
        }

        var format = BinaryPrimitives.ReadUInt16LittleEndian(data);
        var year = data[2];
        if (format != PacketFormat || year != GameYear)
        {
            return CodecResult.Fail(TelemetryDecodeError.WrongGame, $"不是 F1 24 数据：格式 {format}、年份 {year}。");
        }

        if (data[5] != 1)
        {
            return CodecResult.Fail(TelemetryDecodeError.UnsupportedVersion, $"不支持的 F1 24 包版本 {data[5]}。");
        }

        var player = data[27];
        if (player >= MaxCars)
        {
            return CodecResult.Fail(TelemetryDecodeError.InvalidValue, "F1 24 玩家车辆索引越界。");
        }

        var sessionTime = ReadFloat(data, 15, "场次时间");
        if (sessionTime < 0)
        {
            throw new InvalidDataException("F1 24 场次时间为负数。");
        }

        var header = new PacketHeader(
            Game,
            format,
            year,
            data[3],
            data[4],
            data[5],
            data[6],
            BinaryPrimitives.ReadUInt64LittleEndian(data[7..]),
            sessionTime,
            BinaryPrimitives.ReadUInt32LittleEndian(data[19..]),
            BinaryPrimitives.ReadUInt32LittleEndian(data[23..]),
            player,
            data[28]);

        return header.PacketId switch
        {
            1 when data.Length != 753 => WrongLength("Session", 753, data.Length),
            1 => CodecResult.Ok(new DecodedPacket { Header = header, Session = DecodeSession(data) }),
            2 when data.Length != 1285 => WrongLength("Lap Data", 1285, data.Length),
            2 => CodecResult.Ok(new DecodedPacket { Header = header, Laps = DecodeLaps(data, player) }),
            3 when data.Length != 45 => WrongLength("Event", 45, data.Length),
            3 => CodecResult.Ok(new DecodedPacket { Header = header, Event = DecodeEvent(data) }),
            6 when data.Length != 1352 => WrongLength("Car Telemetry", 1352, data.Length),
            6 => CodecResult.Ok(new DecodedPacket { Header = header, Telemetry = DecodeTelemetry(data, player) }),
            7 when data.Length != 1239 => WrongLength("Car Status", 1239, data.Length),
            7 => CodecResult.Ok(new DecodedPacket { Header = header, Status = DecodeStatus(data, player) }),
            8 when data.Length != 1020 => WrongLength("Final Classification", 1020, data.Length),
            8 => CodecResult.Ok(new DecodedPacket { Header = header, FinalClassification = DecodeClassification(data) }),
            _ => CodecResult.Fail(TelemetryDecodeError.UnsupportedPacketType, $"不支持的 F1 24 包类型 {header.PacketId}。"),
        };
    }

    private static SessionPacketData DecodeSession(ReadOnlySpan<byte> data)
    {
        if (data[47] > 21)
        {
            throw new InvalidDataException("F1 24 Session 裁判区计数越界。");
        }

        if (data[155] > 64)
        {
            throw new InvalidDataException("F1 24 Session 天气预报计数越界。");
        }

        if (data[153] > 3)
        {
            throw new InvalidDataException("F1 24 Session 安全车状态超出规范取值。");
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

    private static LapPacketData DecodeLaps(ReadOnlySpan<byte> data, byte player)
    {
        var cars = new LapData[MaxCars];
        for (var index = 0; index < MaxCars; index++)
        {
            var offset = HeaderLength + index * 57;
            cars[index] = new LapData(
                BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]),
                BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 4)..]),
                Sector(data, offset + 8, offset + 10, "F1 24 第一段"),
                Sector(data, offset + 11, offset + 13, "F1 24 第二段"),
                ReadFloat(data, offset + 20, "F1 24 单圈距离"),
                ReadFloat(data, offset + 24, "F1 24 总距离"),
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

        return new LapPacketData(player, cars);
    }

    private static uint? Sector(ReadOnlySpan<byte> data, int millisecondsOffset, int minutesOffset, string label)
    {
        var milliseconds = BinaryPrimitives.ReadUInt16LittleEndian(data[millisecondsOffset..]);
        var minutes = data[minutesOffset];
        // These sentinels are an integration convention, not a F1 24 protocol guarantee; the capability
        // entry marks them unverified until real captures confirm empty sectors.
        return minutes == 255 || milliseconds == 65535 ? null : (uint)(minutes * 60_000 + milliseconds);
    }

    private static CarTelemetryData DecodeTelemetry(ReadOnlySpan<byte> data, byte player)
    {
        var offset = HeaderLength + player * 60;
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
            pressures[wheel] = ReadFloat(data, offset + 40 + wheel * 4, "F1 24 胎压");
            if (pressures[wheel] < 0)
            {
                throw new InvalidDataException("F1 24 胎压为负数。");
            }

            surfaceTypes[wheel] = data[offset + 56 + wheel];
        }

        var throttle = ReadFloat(data, offset + 2, "F1 24 油门");
        var steering = ReadFloat(data, offset + 6, "F1 24 转向");
        var brake = ReadFloat(data, offset + 10, "F1 24 刹车");
        if (throttle is < 0 or > 1 || brake is < 0 or > 1 || steering is < -1 or > 1)
        {
            throw new InvalidDataException("F1 24 驾驶输入超出协议范围。");
        }

        return new CarTelemetryData(
            BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]),
            throttle,
            steering,
            brake,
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

    private static CarStatusData DecodeStatus(ReadOnlySpan<byte> data, byte player)
    {
        var offset = HeaderLength + player * 55;
        var fuel = ReadFloat(data, offset + 5, "F1 24 燃油");
        var capacity = ReadFloat(data, offset + 9, "F1 24 燃油容量");
        var remaining = ReadFloat(data, offset + 13, "F1 24 剩余圈燃油");
        var ers = ReadFloat(data, offset + 37, "F1 24 ERS 能量");
        if (fuel < 0 || capacity < 0 || ers < 0)
        {
            throw new InvalidDataException("F1 24 燃油或 ERS 数值超出协议范围。");
        }

        return new CarStatusData(
            fuel,
            capacity,
            remaining,
            data[offset + 22],
            data[offset + 25],
            data[offset + 26],
            data[offset + 27],
            unchecked((sbyte)data[offset + 28]),
            ers,
            data[offset + 41],
            data[offset + 54]);
    }

    private static RaceEventData DecodeEvent(ReadOnlySpan<byte> data)
    {
        var code = Encoding.ASCII.GetString(data.Slice(29, 4));
        byte? vehicle = null;
        byte? secondary = null;
        float? number = null;
        switch (code)
        {
            case "SSTA":
            case "SEND":
            case "DRSE":
            case "DRSD":
            case "CHQF":
            case "LGOT":
            case "RDFL":
                break;
            case "FTLP":
                vehicle = data[33];
                number = ReadFloat(data, 34, "F1 24 最快圈时间");
                break;
            case "RTMT":
            case "TMPT":
            case "RCWN":
            case "DTSV":
            case "SGSV":
                vehicle = data[33];
                break;
            case "PENA":
                secondary = data[33];
                vehicle = data[35];
                break;
            case "SPTP":
                vehicle = data[33];
                secondary = data[38];
                number = ReadFloat(data, 34, "F1 24 测速点速度");
                break;
            case "STLG":
                secondary = data[33];
                break;
            case "FLBK":
                number = ReadFloat(data, 37, "F1 24 闪回时间");
                break;
            case "BUTN":
                break;
            case "OVTK":
                vehicle = data[33];
                secondary = data[34];
                break;
            case "SCAR":
                vehicle = data[33];
                secondary = data[34];
                break;
            case "COLL":
                vehicle = data[33];
                secondary = data[34];
                break;
            default:
                break;
        }

        return new RaceEventData(code, vehicle, secondary, number);
    }

    private static FinalClassificationData DecodeClassification(ReadOnlySpan<byte> data)
    {
        var count = data[29];
        if (count > MaxCars)
        {
            throw new InvalidDataException("F1 24 最终分类车辆数超过 22。");
        }

        var entries = new FinalClassificationEntry[count];
        for (var index = 0; index < count; index++)
        {
            var offset = 30 + index * 45;
            entries[index] = new FinalClassificationEntry(
                data[offset],
                data[offset + 1],
                data[offset + 2],
                data[offset + 3],
                data[offset + 4],
                data[offset + 5],
                null,
                BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 6)..]));
        }

        return new FinalClassificationData(count, entries);
    }

    private static float ReadFloat(ReadOnlySpan<byte> data, int offset, string label)
    {
        var value = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
        return float.IsFinite(value) ? value : throw new InvalidDataException($"{label}不是有限数值。");
    }

    private static CodecResult WrongLength(string name, int expected, int actual) =>
        CodecResult.Fail(
            TelemetryDecodeError.UnsupportedLength,
            $"F1 24 {name} 包应为 {expected} 字节，实际 {actual} 字节。");
}

/// <summary>F1 24-only display and state semantics; values never fall back to F1 25 tables.</summary>
internal sealed class F124GameSemantics : IGameSemantics
{
    private static readonly IReadOnlyDictionary<int, string> Tracks = new Dictionary<int, string>
    {
        [0] = "墨尔本", [1] = "保罗·里卡德", [2] = "上海国际赛车场", [3] = "巴林国际赛道",
        [4] = "巴塞罗那-加泰罗尼亚", [5] = "摩纳哥", [6] = "蒙特利尔", [7] = "银石",
        [8] = "霍根海姆", [9] = "亨格罗宁", [10] = "斯帕-弗朗科尔尚", [11] = "蒙扎",
        [12] = "新加坡滨海湾", [13] = "铃鹿", [14] = "亚斯码头", [15] = "美洲赛道",
        [16] = "因特拉戈斯", [17] = "红牛环", [18] = "索契", [19] = "墨西哥城",
        [20] = "巴库城市赛道", [21] = "萨基尔短赛道", [22] = "银石短赛道", [23] = "美洲短赛道",
        [24] = "铃鹿短赛道", [25] = "河内", [26] = "赞德沃特", [27] = "伊莫拉",
        [28] = "波尔蒂芒", [29] = "吉达滨海赛道", [30] = "迈阿密", [31] = "拉斯维加斯",
        [32] = "卢赛尔",
    };

    public static F124GameSemantics Instance { get; } = new();
    public GameTitle Game => GameTitle.F1_24;

    public string DescribeSessionType(byte raw) => raw switch
    {
        0 => "未识别场次",
        >= 1 and <= 4 => "练习",
        >= 5 and <= 9 => "排位",
        >= 10 and <= 14 => "冲刺排位",
        15 => "未确认场次（Race/Sprint）",
        16 => "正赛变体 R2",
        17 => "正赛变体 R3",
        18 => "计时赛",
        _ => "未识别场次",
    };

    public string DescribeRaceLength(byte sessionLength, byte totalLaps) => sessionLength switch
    {
        2 => "极短赛程（Very Short）",
        3 => "短赛程（Short）",
        4 => "中赛程（Medium）",
        5 => "中长赛程（Medium Long）",
        6 => "长赛程（Long）",
        7 => "全程（Full）",
        _ => totalLaps > 0 ? $"{totalLaps} 圈" : "未知",
    };

    public string ResolveTrack(sbyte raw) =>
        raw >= 0 && Tracks.TryGetValue(raw, out var name) ? name : "未识别赛道";

    public string DescribeActualTyre(byte actual, byte visual) => actual switch
    {
        7 => "雨胎（半雨）",
        8 => "雨胎（全雨）",
        16 => "C5",
        17 => "C4",
        18 => "C3",
        19 => "C2",
        20 => "C1",
        21 => "C0",
        _ => "未知",
    };

    public TelemetryEventMeaning DescribeEvent(RaceEventData raceEvent)
    {
        if (raceEvent.Code == "SCAR")
        {
            var carType = raceEvent.VehicleIndex ?? 255;
            var eventType = raceEvent.SecondaryValue ?? 255;
            return eventType switch
            {
                0 when carType == 2 => new(TelemetryEventKind.VirtualSafetyCarDeployed, "SafetyCar", 2),
                0 when carType is 1 or 3 => new(TelemetryEventKind.SafetyCarDeployed, "SafetyCar", 1),
                0 when carType == 0 => new(TelemetryEventKind.SafetyCarCleared, "SafetyCar", 0),
                3 => new(TelemetryEventKind.SafetyCarCleared, "SafetyCar", 0),
                1 or 2 => new(TelemetryEventKind.Unknown, "SafetyCar", null),
                _ => new(TelemetryEventKind.Unknown, null, null),
            };
        }

        return raceEvent.Code switch
        {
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
}
