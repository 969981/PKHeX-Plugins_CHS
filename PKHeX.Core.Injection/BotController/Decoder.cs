using System;
using System.Buffers;
using System.IO;

namespace PKHeX.Core.Injection;

public static class Decoder
{

    /// <summary>
    /// Converts a hex string represented as bytes to a byte array.
    /// 将以字节表示的十六进制字符串转换为字节数组。
    /// </summary>
    /// <param name="bytes">The byte span containing the hex string characters. / 包含十六进制字符串字符的字节跨度。</param>
    /// <returns>The converted byte array. / 转换后的字节数组。</returns>
    public static byte[] ConvertHexByteStringToBytes(ReadOnlySpan<byte> bytes)
    {
        var dest = new byte[bytes.Length / 2];
        ConvertHexByteStringToBytes(bytes, dest);
        return dest;
    }

    /// <summary>
    /// Converts a hex string represented as bytes to a byte span.
    /// 将以字节表示的十六进制字符串转换为字节跨度。
    /// </summary>
    /// <param name="bytes">The byte span containing the hex string characters. / 包含十六进制字符串字符的字节跨度。</param>
    /// <param name="dest">The destination byte span. / 目标字节跨度。</param>
    public static void ConvertHexByteStringToBytes(ReadOnlySpan<byte> bytes, Span<byte> dest)
    {
        if (bytes.Length != checked(dest.Length * 2))
            throw new InvalidDataException("Hex response length does not match destination.");
        var decoded = new byte[dest.Length];
        var status = Convert.FromHexString(bytes, decoded, out int consumed, out int written);
        if (status != OperationStatus.Done || consumed != bytes.Length || written != dest.Length)
            throw new InvalidDataException("Malformed hexadecimal response.");
        decoded.AsSpan().CopyTo(dest);
    }

    /// <summary>
    /// Converts a hex string to a byte array.
    /// 将十六进制字符串转换为字节数组。
    /// </summary>
    /// <param name="hex">The hex string. / 十六进制字符串。</param>
    /// <returns>The converted byte array. / 转换后的字节数组。</returns>
    public static byte[] StringToByteArray(ReadOnlySpan<char> hex) => Convert.FromHexString(hex);

}
