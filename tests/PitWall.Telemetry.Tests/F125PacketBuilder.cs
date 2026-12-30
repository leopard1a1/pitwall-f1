using System.Buffers.Binary;
using System.Text;
using PitWall.Telemetry;

namespace PitWall.Telemetry.Tests;

/// <summary>
/// Independent fixture writer using protocol byte offsets. It does not call production encode helpers,
/// so a changed decoder offset cannot silently move its own fixture.
/// </summary>
internal static class F125PacketBuilder
{
    public const int HeaderLength = 29;

    public static byte[] Create(int length, byte packetId, byte player = 0, ushort format = 2025, byte year = 25, byte version = 1)
    {
        var data = new byte[length];
        BinaryPrimitives.WriteUInt16LittleEndian(data, format);
        data[2] = year;
        data[3] = 1;
        data[4] = 0;
        data[5] = version;
        data[6] = packetId;
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(7), 0x1122334455667788UL);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(15), 123.5f);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(19), 100);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(23), 101);
        data[27] = player;
        data[28] = 255;
        return data;
    }

    public static byte[] WithUid(byte[] packet, ulong uid)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(7), uid);
        return packet;
    }

    public static byte[] Session(
        byte weather = 3,
        sbyte trackTemp = 33,
        sbyte airTemp = 24,
        byte totalLaps = 20,
        int trackId = 1,
        byte sessionType = 15,
        byte safetyCar = 2,
        byte equalPerformance = 0)
    {
        var data = Create(753, 1);
        data[29] = weather;
        data[30] = unchecked((byte)trackTemp);
        data[31] = unchecked((byte)airTemp);
        data[32] = totalLaps;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(33), 5412);
        data[35] = sessionType;
        data[36] = unchecked((byte)(sbyte)trackId);
        data[37] = 0;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(38), 900);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(40), 1800);
        data[47] = 0;
        data[153] = safetyCar;
        data[155] = 0;
        data[695] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(696), 600);
        data[700] = 4;
        data[708] = equalPerformance;
        return data;
    }

    public static byte[] Laps(
        byte player = 0,
        byte currentLap = 3,
        uint lastLapMs = 91_234,
    bool valid = true,
    byte? opponentPitCar = null,
    byte opponentPitStatus = 0,
    byte opponentPitStops = 0,
    byte? playerPitStatus = null,
    byte? playerPitStops = null)
    {
        var data = Create(1285, 2, player);
        for (var car = 0; car < 22; car++)
        {
            var baseOffset = HeaderLength + car * 57;
            data[baseOffset + 10] = 255;
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(baseOffset + 8), ushort.MaxValue);
            data[baseOffset + 13] = 255;
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(baseOffset + 11), ushort.MaxValue);
        }

        var offset = HeaderLength + player * 57;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), lastLapMs);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset + 4), 12_345);
        data[offset + 10] = 0;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset + 8), 28_450);
        data[offset + 13] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset + 11), 4_200);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset + 20), 2_100.5f);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset + 24), 8_100.5f);
        data[offset + 32] = 4;
        data[offset + 33] = currentLap;
        data[offset + 34] = playerPitStatus ?? 1;
        data[offset + 35] = playerPitStops ?? 2;
        data[offset + 36] = 1;
        data[offset + 37] = valid ? (byte)0 : (byte)1;
        data[offset + 38] = 3;
        data[offset + 43] = 6;
        data[44 + offset] = 4;
        data[offset + 45] = 2;

        var rival = HeaderLength + 3 * 57;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(rival), 92_000);
        data[rival + 32] = 1;
        data[rival + 33] = 3;
        if (opponentPitCar is { } opponentCar && opponentCar != player && opponentCar < 22)
        {
            var opponent = HeaderLength + opponentCar * 57;
            data[opponent + 34] = opponentPitStatus;
            data[opponent + 35] = opponentPitStops;
        }

        return data;
    }

    public static byte[] Telemetry(byte player = 0)
    {
        var data = Create(1352, 6, player);
        var offset = HeaderLength + player * 60;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset), 287);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset + 2), 0.95f);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset + 6), -0.25f);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset + 10), 0.1f);
        data[offset + 15] = unchecked((byte)(sbyte)7);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset + 16), 11_200);
        data[offset + 18] = 1;
        for (var wheel = 0; wheel < 4; wheel++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset + 22 + wheel * 2), (ushort)(400 + wheel));
            data[offset + 30 + wheel] = (byte)(80 + wheel);
            data[offset + 34 + wheel] = (byte)(90 + wheel);
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset + 40 + wheel * 4), 22.5f + wheel);
            data[offset + 56 + wheel] = 0;
        }

        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset + 38), 105);
        return data;
    }

    public static byte[] Status(byte player = 0, float fuelKg = 18.4f, byte compound = 17, byte tyreAge = 4)
    {
        var data = Create(1239, 7, player);
        var offset = HeaderLength + player * 55;
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset + 5), fuelKg);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset + 9), 110f);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset + 13), 6.5f);
        data[offset + 22] = 1;
        data[offset + 25] = compound;
        data[offset + 26] = compound;
        data[offset + 27] = tyreAge;
        data[offset + 28] = 1;
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset + 37), 1_234_567f);
        data[offset + 41] = 2;
        return data;
    }

    public static byte[] Event(string code, byte first = 0, byte second = 0, float number = 0)
    {
        var data = Create(45, 3);
        Encoding.ASCII.GetBytes(code, data.AsSpan(29, 4));
        data[33] = first;
        data[34] = second;
        if (code == "FTLP")
        {
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(34), number);
        }

        return data;
    }

    public static byte[] Classification(byte count = 2)
    {
        var data = Create(1042, 8);
        data[29] = count;
        for (var index = 0; index < count; index++)
        {
            var offset = 30 + index * 46;
            data[offset] = (byte)(index + 1);
            data[offset + 1] = 20;
            data[offset + 2] = (byte)(index + 1);
            data[offset + 4] = 1;
            data[offset + 5] = 3;
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset + 7), 90_000U + (uint)index);
        }

        return data;
    }
}
