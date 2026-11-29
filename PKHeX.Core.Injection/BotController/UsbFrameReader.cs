using System;
using System.Buffers.Binary;
using System.IO;

namespace PKHeX.Core.Injection;

/// <summary>Shared USB frame reader; endpoint callback must throw on transport errors.</summary>
public static class UsbFrameReader
{
    public const int MaxResponseLength = 64 * 1024 * 1024;
    public static byte[] Read(Func<byte[], int, int, int> read, int chunkSize, int? expectedLength = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chunkSize);
        byte[] header = new byte[4];
        // Header is a distinct USB transfer. A short header is a framing fault.
        int count = read(header, 0, header.Length);
        if (count != header.Length)
            throw new IOException($"Incomplete USB response header: {count}/4.");
        int size = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (size < 0 || size > MaxResponseLength || (expectedLength is int expected && size != expected))
            throw new InvalidDataException($"Unexpected USB response size: {size}; expected {expectedLength}.");
        byte[] payload = new byte[size];
        int transferred = 0;
        while (transferred < size)
        {
            int requested = Math.Min(chunkSize, size - transferred);
            count = read(payload, transferred, requested);
            if (count <= 0 || count > requested)
                throw new IOException($"USB payload failed at {transferred}/{size}; count={count}.");
            transferred += count;
        }
        return payload;
    }
}
