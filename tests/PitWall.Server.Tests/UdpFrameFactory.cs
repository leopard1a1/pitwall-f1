using System.Buffers.Binary;
using System.Text;

namespace PitWall.Server.Tests;

internal static class UdpFrameFactory
{
    public static byte[] Session(ulong uid = 77, byte weather = 1, byte safetyCar = 0)
    {
        var data = new byte[753];
        BinaryPrimitives.WriteUInt16LittleEndian(data, 2025);
        data[2] = 25;
        data[5] = 1;
        data[6] = 1;
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(7), uid);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(15), 10f);
        data[27] = 0;
        data[28] = 255;
        data[29] = weather;
        data[32] = 20;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(33), 5412);
        data[35] = 15;
        data[36] = 2;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(40), 1800);
        data[47] = 0;
        data[153] = safetyCar;
        data[155] = 0;
        data[695] = 1;
        data[700] = 4;
        return data;
    }

    public static byte[] Laps(
        ulong uid = 77,
        byte player = 0,
        byte currentLap = 3,
        byte? opponentPitCar = null,
        byte opponentPitStatus = 0,
        byte opponentPitStops = 0,
        byte? playerPitStatus = null,
        byte? playerPitStops = null,
        uint lastLapMs = 0)
    {
        var data = new byte[1285];
        WriteHeader(data, packetId: 2, uid: uid, player: player);
        for (var car = 0; car < 22; car++)
        {
            var offset = 29 + car * 57;
            data[offset + 10] = 255;
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset + 8), ushort.MaxValue);
            data[offset + 13] = 255;
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset + 11), ushort.MaxValue);
        }

        var playerOffset = 29 + player * 57;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(playerOffset), lastLapMs);
        data[playerOffset + 32] = 3;
        data[playerOffset + 33] = currentLap;
        if (playerPitStatus is { } pitStatus)
        {
            data[playerOffset + 34] = pitStatus;
        }

        if (playerPitStops is { } pitStops)
        {
            data[playerOffset + 35] = pitStops;
        }

        data[playerOffset + 45] = 2;
        if (opponentPitCar is { } opponent && opponent != player && opponent < 22)
        {
            var opponentOffset = 29 + opponent * 57;
            data[opponentOffset + 34] = opponentPitStatus;
            data[opponentOffset + 35] = opponentPitStops;
        }

        return data;
    }

    public static byte[] Status(ulong uid = 77, byte player = 0, byte compound = 17, byte tyreAge = 3, float fuelKg = 20f)
    {
        var data = new byte[1239];
        WriteHeader(data, packetId: 7, uid: uid, player: player);
        var offset = 29 + player * 55;
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset + 5), fuelKg);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset + 9), 110f);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset + 13), 6.5f);
        data[offset + 22] = 1;
        data[offset + 25] = compound;
        data[offset + 26] = compound;
        data[offset + 27] = tyreAge;
        data[offset + 28] = 0;
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset + 37), 1_234_567f);
        data[offset + 41] = 2;
        return data;
    }

    public static byte[] Event(ulong uid = 77, string code = "SEND", byte first = 0, byte second = 0)
    {
        var data = new byte[45];
        WriteHeader(data, packetId: 3, uid: uid, player: 0);
        Encoding.ASCII.GetBytes(code, data.AsSpan(29, 4));
        data[33] = first;
        data[34] = second;
        return data;
    }

    private static void WriteHeader(byte[] data, byte packetId, ulong uid, byte player)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(data, 2025);
        data[2] = 25;
        data[3] = 1;
        data[5] = 1;
        data[6] = packetId;
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(7), uid);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(15), 10f);
        data[27] = player;
        data[28] = 255;
    }
}
