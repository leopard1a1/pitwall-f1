using System.Buffers.Binary;

namespace PitWall.Server.Tests;

/// <summary>Server-test-only F1 24 frames using the 2024 lengths/offsets.</summary>
internal static class F124UdpFrames
{
    public static byte[] Session(ulong uid)
    {
        var data = Header(753, 1, uid, 2024, 24);
        data[29] = 1;
        data[30] = 33;
        data[31] = 24;
        data[32] = 20;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(33), 5412);
        data[35] = 15;
        data[36] = 3;
        data[37] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(38), 900);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(40), 1800);
        data[153] = 0;
        data[695] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(696), 600);
        data[700] = 4;
        return data;
    }

    public static byte[] Laps(ulong uid, byte currentLap, uint lastLapMs)
    {
        var data = Header(1285, 2, uid, 2024, 24);
        for (var car = 0; car < 22; car++)
        {
            var offset = 29 + car * 57;
            data[offset + 10] = 255;
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset + 8), ushort.MaxValue);
            data[offset + 13] = 255;
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset + 11), ushort.MaxValue);
        }

        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(29), lastLapMs);
        data[29 + 32] = 1;
        data[29 + 33] = currentLap;
        data[29 + 45] = 2;
        return data;
    }

    public static byte[] Status(ulong uid, byte compound = 17, byte age = 3, float fuel = 20f)
    {
        var data = Header(1239, 7, uid, 2024, 24);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(29 + 5), fuel);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(29 + 9), 110f);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(29 + 13), 6.5f);
        data[29 + 22] = 1;
        data[29 + 25] = compound;
        data[29 + 26] = 17;
        data[29 + 27] = age;
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(29 + 37), 1_000_000f);
        data[29 + 41] = 2;
        return data;
    }

    public static byte[] Classification(ulong uid)
    {
        var data = Header(1020, 8, uid, 2024, 24);
        data[29] = 1;
        data[30] = 1;
        data[31] = 20;
        data[32] = 1;
        data[34] = 1;
        data[35] = 3;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(36), 90_000);
        return data;
    }

    private static byte[] Header(int length, byte packetId, ulong uid, ushort format, byte year)
    {
        var data = new byte[length];
        BinaryPrimitives.WriteUInt16LittleEndian(data, format);
        data[2] = year;
        data[3] = 1;
        data[5] = 1;
        data[6] = packetId;
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(7), uid);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(15), 10f);
        data[27] = 0;
        data[28] = 255;
        return data;
    }
}

/// <summary>Server-test-only F1 23 frames using the 2023 lengths/offsets.</summary>
internal static class F123UdpFrames
{
    public static byte[] Session(ulong uid)
    {
        var data = Header(644, 1, uid, 2023, 23);
        data[29] = 1;
        data[30] = 31;
        data[31] = 23;
        data[32] = 18;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(33), 5841);
        data[35] = 10;
        data[36] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(38), 900);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(40), 1800);
        data[153] = 0;
        data[631] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(632), 600);
        data[636] = 3;
        return data;
    }

    public static byte[] Laps(ulong uid, byte currentLap, uint lastLapMs)
    {
        var data = Header(1131, 2, uid, 2023, 23);
        for (var car = 0; car < 22; car++)
        {
            var offset = 29 + car * 50;
            data[offset + 10] = 255;
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset + 8), ushort.MaxValue);
            data[offset + 13] = 255;
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset + 11), ushort.MaxValue);
        }

        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(29), lastLapMs);
        data[29 + 30] = 1;
        data[29 + 31] = currentLap;
        data[29 + 43] = 2;
        return data;
    }

    public static byte[] Status(ulong uid, byte compound = 17, byte age = 2, float fuel = 19f)
    {
        var data = Header(1239, 7, uid, 2023, 23);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(29 + 5), fuel);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(29 + 9), 110f);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(29 + 13), 6f);
        data[29 + 22] = 1;
        data[29 + 25] = compound;
        data[29 + 26] = 17;
        data[29 + 27] = age;
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(29 + 37), 900_000f);
        data[29 + 41] = 2;
        return data;
    }

    public static byte[] Classification(ulong uid)
    {
        var data = Header(1020, 8, uid, 2023, 23);
        data[29] = 1;
        data[30] = 1;
        data[31] = 18;
        data[32] = 1;
        data[34] = 1;
        data[35] = 3;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(36), 91_000);
        return data;
    }

    private static byte[] Header(int length, byte packetId, ulong uid, ushort format, byte year)
    {
        var data = new byte[length];
        BinaryPrimitives.WriteUInt16LittleEndian(data, format);
        data[2] = year;
        data[3] = 1;
        data[5] = 1;
        data[6] = packetId;
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(7), uid);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(15), 10f);
        data[27] = 0;
        data[28] = 255;
        return data;
    }
}
