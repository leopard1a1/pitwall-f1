using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

// Development-only UDP sender. It builds bytes independently of the production decoder and must
// never be shipped in the installer or used as evidence of real-game protocol support.
var options = Parse(args);
var host = options.GetValueOrDefault("--host", "127.0.0.1");
var port = int.Parse(options.GetValueOrDefault("--port", "20777"));
var mode = options.GetValueOrDefault("--mode", "session");
var uid = ulong.Parse(options.GetValueOrDefault("--uid", "990001"));
var frames = mode switch
{
    "session" => new[] { Session(uid) },
    "complete" => new[]
    {
        Session(uid),
        Laps(uid, 2, 0),
        Laps(uid, 3, 91_234),
        Event(uid, "SEND"),
    },
    "bad" => new[] { new byte[] { 0xDE, 0xAD, 0xBE, 0xEF, 1, 2, 3 } },
    _ => throw new ArgumentException($"未知模式：{mode}。可用：session、complete、bad。"),
};

using var udp = new UdpClient();
foreach (var frame in frames)
{
    await udp.SendAsync(frame, frame.Length, host, port);
    await Task.Delay(40);
}

Console.WriteLine($"ProtocolLab sent {frames.Length} frame(s), mode={mode}, target={host}:{port}");

static byte[] Header(int length, byte packetId, ulong uid, float sessionTime = 10f, uint frame = 1)
{
    var data = new byte[length];
    BinaryPrimitives.WriteUInt16LittleEndian(data, 2025);
    data[2] = 25;
    data[3] = 1;
    data[5] = 1;
    data[6] = packetId;
    BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(7), uid);
    BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(15), sessionTime);
    BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(19), frame);
    BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(23), frame);
    data[27] = 0;
    data[28] = 255;
    return data;
}

static byte[] Session(ulong uid)
{
    var data = Header(753, 1, uid);
    data[29] = 1;
    data[30] = 33;
    data[31] = 24;
    data[32] = 20;
    BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(33), 5412);
    data[35] = 15;
    data[36] = 2;
    BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(40), 1800);
    data[153] = 0;
    data[695] = 1;
    data[700] = 4;
    return data;
}

static byte[] Laps(ulong uid, byte currentLap, uint lastLapMs)
{
    var data = Header(1285, 2, uid);
    for (var car = 0; car < 22; car++)
    {
        var offset = 29 + car * 57;
        data[offset + 10] = 255;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset + 8), ushort.MaxValue);
        data[offset + 13] = 255;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset + 11), ushort.MaxValue);
    }

    BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(29), lastLapMs);
    BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(33), 12_000);
    data[29 + 32] = 3;
    data[29 + 33] = currentLap;
    data[29 + 45] = 2;
    return data;
}

static byte[] Event(ulong uid, string code)
{
    var data = Header(45, 3, uid);
    Encoding.ASCII.GetBytes(code, data.AsSpan(29, 4));
    return data;
}

static Dictionary<string, string> Parse(string[] raw)
{
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (var index = 0; index < raw.Length; index++)
    {
        if (!raw[index].StartsWith("--", StringComparison.Ordinal) || index + 1 >= raw.Length)
        {
            throw new ArgumentException($"无法识别的参数：{raw[index]}");
        }

        result[raw[index]] = raw[++index];
    }

    return result;
}
