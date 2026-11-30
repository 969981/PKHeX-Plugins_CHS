using System;
using System.Buffers.Binary;

namespace AutoModPlugins.GUI;

/// <summary>Complete SHA-256 digest stored inline as four 64-bit values.</summary>
internal readonly record struct ReportImageHash(ulong A, ulong B, ulong C, ulong D)
{
    internal static ReportImageHash FromDigest(ReadOnlySpan<byte> digest)
    {
        if (digest.Length != 32)
            throw new ArgumentException("SHA-256 digest must be exactly 32 bytes.", nameof(digest));

        return new(
            BinaryPrimitives.ReadUInt64LittleEndian(digest),
            BinaryPrimitives.ReadUInt64LittleEndian(digest[8..]),
            BinaryPrimitives.ReadUInt64LittleEndian(digest[16..]),
            BinaryPrimitives.ReadUInt64LittleEndian(digest[24..]));
    }
}
