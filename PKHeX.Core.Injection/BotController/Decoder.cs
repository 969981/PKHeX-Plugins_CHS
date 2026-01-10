using System;

namespace PKHeX.Core.Injection;

public static class Decoder
{
    private static bool IsNum(char c) => (uint)(c - '0') <= 9;

    private static bool IsHexUpper(char c) => (uint)(c - 'A') <= 5;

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
        for (int i = 0; i < dest.Length; i++)
        {
            var _0 = (char)bytes[(i * 2) + 0];
            var _1 = (char)bytes[(i * 2) + 1];
            dest[i] = DecodeTuple(_0, _1);
        }
    }

    /// <summary>
    /// Converts a hex string to a byte array.
    /// 将十六进制字符串转换为字节数组。
    /// </summary>
    /// <param name="hex">The hex string. / 十六进制字符串。</param>
    /// <returns>The converted byte array. / 转换后的字节数组。</returns>
    public static byte[] StringToByteArray(ReadOnlySpan<char> hex) => Convert.FromHexString(hex);

    private static byte DecodeTuple(char _0, char _1)
    {
        byte result;
        if (IsNum(_0))
            result = (byte)((_0 - '0') << 4);
        else if (IsHexUpper(_0))
            result = (byte)((_0 - 'A' + 10) << 4);
        else
            throw new ArgumentOutOfRangeException(nameof(_0));

        if (IsNum(_1))
            result |= (byte)(_1 - '0');
        else if (IsHexUpper(_1))
            result |= (byte)(_1 - 'A' + 10);
        else
            throw new ArgumentOutOfRangeException(nameof(_1));

        return result;
    }
}
