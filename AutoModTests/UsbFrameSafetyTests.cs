using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using PKHeX.Core.Injection;
using Xunit;

namespace AutoModTests;

public static class UsbFrameSafetyTests
{
    private static byte[] Header(int size)
    {
        var data = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(data, size);
        return data;
    }

    private static Func<byte[], int, int, int> Endpoint(params byte[][] chunks)
    {
        var queue = new Queue<byte[]>(chunks);
        return (dest, offset, length) =>
        {
            if (queue.Count == 0) return 0;
            var chunk = queue.Dequeue();
            chunk.AsSpan(0, Math.Min(chunk.Length, length)).CopyTo(dest.AsSpan(offset));
            return chunk.Length;
        };
    }

    [Fact]
    public static void FragmentedPayloadIsReassembled() =>
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, UsbFrameReader.Read(Endpoint(Header(4), [1], [2, 3], [4]), 2, 4));

    [Theory]
    [InlineData(-1)]
    [InlineData(67108865)]
    [InlineData(3)]
    public static void InvalidSizeIsRejectedBeforePayload(int size) =>
        Assert.Throws<InvalidDataException>(() => UsbFrameReader.Read(Endpoint(Header(size)), 2, 4));

    [Fact]
    public static void ShortHeaderIsRejected() =>
        Assert.Throws<IOException>(() => UsbFrameReader.Read(Endpoint([4, 0]), 2, 4));

    [Fact]
    public static void ZeroProgressIsRejected() =>
        Assert.Throws<IOException>(() => UsbFrameReader.Read(Endpoint(Header(4), [1, 2], []), 2, 4));

    [Fact]
    public static void ExcessTransferIsRejected() =>
        Assert.Throws<IOException>(() => UsbFrameReader.Read(Endpoint(Header(4), [1, 2, 3]), 2, 4));

    [Fact]
    public static void EndpointErrorPropagates()
    {
        int calls = 0;
        Assert.Throws<IOException>(() => UsbFrameReader.Read((dest, offset, length) =>
        {
            if (calls++ != 0) throw new IOException("simulated disconnect");
            Header(4).CopyTo(dest, offset);
            return 4;
        }, 2, 4));
    }
}
