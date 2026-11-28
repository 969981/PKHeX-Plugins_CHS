using System;
using System.Buffers;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace PKHeX.Core.Injection;

/// <summary>
/// Specifies the memory read/write method.
/// 指定内存读写方法。
/// </summary>
public enum RWMethod
{
    /// <summary>
    /// Relative to the heap. / 相对于堆。
    /// </summary>
    Heap,
    /// <summary>
    /// Relative to the main NSO. / 相对于主 NSO。
    /// </summary>
    Main,
    /// <summary>
    /// Absolute memory address. / 绝对内存地址。
    /// </summary>
    Absolute,
}

/// <summary>
/// A miniature bot controller interacting via sockets, supporting NX protocol.
/// 通过套接字交互的微型机器人控制器，支持 NX 协议。
/// </summary>
public sealed class SysBotMini : ICommunicatorNX, IPokeBlocks
{
    public string IP = "192.168.1.65";
    public int Port = 6000;
    public InjectorCommunicationType Protocol = InjectorCommunicationType.SocketNetwork;

    public Socket Connection = new(SocketType.Stream, ProtocolType.Tcp);

    public bool Connected;

    private readonly Lock _sync = new();

    InjectorCommunicationType ICommunicatorNX.Protocol
    {
        get => Protocol;
        set => Protocol = value;
    }
    bool ICommunicator.Connected
    {
        get => Connected;
        set => Connected = value;
    }
    int ICommunicator.Port
    {
        get => Port;
        set => Port = value;
    }
    string ICommunicator.IP
    {
        get => IP;
        set => IP = value;
    }

    /// <summary>
    /// Establishes a connection to the bot.
    /// 建立与机器人的连接。
    /// </summary>
    public void Connect()
    {
        lock (_sync)
        {
            Connected = false;
            Connection.Dispose();
            Connection = new Socket(SocketType.Stream, ProtocolType.Tcp) { ReceiveTimeout = 5000, SendTimeout = 5000 };
            try { Connection.Connect(IP, Port); Connected = true; }
            catch { Connection.Dispose(); throw; }
        }
    }

    /// <summary>
    /// Disconnects from the bot.
    /// 断开与机器人的连接。
    /// </summary>
    public void Disconnect()
    {
        lock (_sync)
        {
            Connected = false;
            Connection.Dispose();
        }
    }

    private void InvalidateConnection()
    {
        Connected = false;
        Connection.Dispose();
    }

    private int ReadInternal(Span<byte> buffer)
    {
        try
        {
            Span<byte> one = stackalloc byte[1];
            int count = 0;
            while (true)
            {
                if (Connection.Receive(one, SocketFlags.None) == 0)
                    throw new EndOfStreamException("TCP peer closed before the response terminator.");
                if (one[0] == (byte)'\n')
                    return count;
                if (count == buffer.Length)
                    throw new InvalidDataException("TCP response exceeded the expected frame size.");
                buffer[count++] = one[0];
            }
        }
        catch { InvalidateConnection(); throw; }
    }

    private int SendInternal(ReadOnlySpan<byte> buffer)
    {
        try
        {
            int sent = 0;
            while (sent < buffer.Length)
            {
                int count = Connection.Send(buffer[sent..], SocketFlags.None);
                if (count <= 0) throw new EndOfStreamException("TCP send made no progress.");
                sent += count;
            }
            return sent;
        }
        catch { InvalidateConnection(); throw; }
    }

    /// <summary>
    /// Reads data into the buffer.
    /// 将数据读取到缓冲区中。
    /// </summary>
    /// <param name="buffer">The buffer to store read data. / 用于存储读取数据的缓冲区。</param>
    /// <returns>The number of bytes read. / 读取的字节数。</returns>
    public int Read(Span<byte> buffer)
    {
        lock (_sync)
            return ReadInternal(buffer);
    }

    /// <summary>
    /// Reads bytes from a specific offset using a specified method.
    /// 使用指定方法从特定偏移量读取字节。
    /// </summary>
    /// <param name="offset">The memory offset. / 内存偏移量。</param>
    /// <param name="length">The length of bytes to read. / 要读取的字节长度。</param>
    /// <param name="method">The read method (Heap, Main, Absolute). / 读取方法（堆、主内存、绝对地址）。</param>
    /// <param name="dest">The destination span for the read data. / 读取数据的目标 span。</param>
    public void ReadBytes(ulong offset, int length, RWMethod method, Span<byte> dest)
    {
        lock (_sync)
        {
            var cmd = method switch
            {
                RWMethod.Heap => SwitchCommand.Peek(offset, length),
                RWMethod.Main => SwitchCommand.PeekMain(offset, length),
                RWMethod.Absolute => SwitchCommand.PeekAbsolute(offset, length),
                _ => SwitchCommand.Peek(offset, length),
            };

            SendInternal(cmd);

            // give it time to push data back
            Thread.Sleep((length / 256) + 100);
            ReadResponse(dest[..length]);
        }
    }

    /// <summary>
    /// Reads bytes from a specific offset using a specified method returning a new span.
    /// 使用指定方法从特定偏移量读取字节并返回新的 span。
    /// </summary>
    /// <param name="offset">The memory offset. / 内存偏移量。</param>
    /// <param name="length">The length of bytes to read. / 要读取的字节长度。</param>
    /// <param name="method">The read method. / 读取方法。</param>
    /// <returns>The read data. / 读取的数据。</returns>
    public Span<byte> ReadBytes(ulong offset, int length, RWMethod method)
    {
        var result = new byte[length];
        ReadBytes(offset, length, method, result);
        return result;
    }

    /// <summary>
    /// Reads multiple absolute memory ranges.
    /// 读取多个绝对内存范围。
    /// </summary>
    /// <param name="offsets">A dictionary of offsets and their lengths. / 偏移量及其长度的字典。</param>
    /// <returns>The combined read data. / 合并的读取数据。</returns>
    public byte[] ReadAbsoluteMulti(Dictionary<ulong, int> offsets)
    {
        lock (_sync)
        {
            var cmd = SwitchCommand.PeekAbsoluteMulti(offsets);
            SendInternal(cmd);

            // give it time to push data back
            var length = offsets.Values.Sum();
            Thread.Sleep((length / 256) + 100);
            var result = new byte[length];
            ReadResponse(result);
            return result;
        }
    }

    private void ReadResponse(Span<byte> result)
    {
        int size = checked(result.Length * 2);
        var rent = ArrayPool<byte>.Shared.Rent(size);
        try
        {
            var buffer = rent.AsSpan(0, size);
            int count = ReadInternal(buffer);
            if (count != size)
                throw new InvalidDataException($"Expected {size} hexadecimal bytes, got {count}.");
            Decoder.ConvertHexByteStringToBytes(buffer, result);
        }
        catch { InvalidateConnection(); throw; }
        finally { ArrayPool<byte>.Shared.Return(rent, clearArray: true); }
    }

    /// <summary>
    /// Writes bytes to a specific offset using a specified method.
    /// 使用指定方法将字节写入特定偏移量。
    /// </summary>
    /// <param name="data">The data to write. / 要写入的数据。</param>
    /// <param name="offset">The memory offset. / 内存偏移量。</param>
    /// <param name="method">The write method. / 写入方法。</param>
    public void WriteBytes(ReadOnlySpan<byte> data, ulong offset, RWMethod method)
    {
        lock (_sync)
        {
            var cmd = method switch
            {
                RWMethod.Heap => SwitchCommand.Poke(offset, data),
                RWMethod.Main => SwitchCommand.PokeMain(offset, data),
                RWMethod.Absolute => SwitchCommand.PokeAbsolute(offset, data),
                _ => SwitchCommand.Poke(offset, data),
            };

            SendInternal(cmd);

            // give it time to push data back
            Thread.Sleep((data.Length / 256) + 100);
        }
    }

    /// <summary>
    /// Reads large amounts of data by chunking the request.
    /// 通过分块请求读取大量数据。
    /// </summary>
    /// <param name="offset">The memory offset. / 内存偏移量。</param>
    /// <param name="length">The total length to read. / 要读取的总长度。</param>
    /// <param name="method">The read method. / 读取方法。</param>
    /// <param name="dest">The destination span. / 目标 span。</param>
    public void ReadLargeBytes(ulong offset, int length, RWMethod method, Span<byte> dest)
    {
        const int maxlength = 344 * 30;
        while (length > 0)
        {
            var readlength = Math.Min(maxlength, length);
            length -= readlength;
            ReadBytes(offset, readlength, method, dest);
            offset += (ulong)readlength;
            dest = dest[readlength..];
        }
    }

    /// <summary>
    /// Reads large amounts of data and returns a new array.
    /// 读取大量数据并返回新数组。
    /// </summary>
    /// <param name="offset">The memory offset. / 内存偏移量。</param>
    /// <param name="length">The length to read. / 要读取的长度。</param>
    /// <param name="method">The read method. / 读取方法。</param>
    /// <returns>The read data. / 读取的数据。</returns>
    public byte[] ReadLargeBytes(ulong offset, int length, RWMethod method)
    {
        var result = new byte[length];
        ReadLargeBytes(offset, length, method, result);
        return result;
    }

    /// <summary>
    /// Writes large amounts of data by chunking.
    /// 通过分块写入大量数据。
    /// </summary>
    /// <param name="data">The data to write. / 要写入的数据。</param>
    /// <param name="offset">The memory offset. / 内存偏移量。</param>
    /// <param name="method">The write method. / 写入方法。</param>
    public void WriteLargeBytes(ReadOnlySpan<byte> data, ulong offset, RWMethod method)
    {
        const int maxlength = 344 * 30;
        if (data.Length <= maxlength)
        {
            WriteBytes(data, offset, method);
            return;
        }

        int byteCount = data.Length;
        for (int i = 0; i < byteCount; i += maxlength)
        {
            var ba = SliceSafe(data, i, maxlength);
            WriteBytes(ba, offset, method);
            offset += maxlength;
        }
    }

    /// <summary>
    /// Safely slices a ReadOnlySpan.
    /// 安全地切片 ReadOnlySpan。
    /// </summary>
    /// <param name="src">The source span. / 源 span。</param>
    /// <param name="offset">The start offset. / 起始偏移量。</param>
    /// <param name="length">The length to slice. / 切片长度。</param>
    /// <returns>The sliced span. / 切片后的 span。</returns>
    public static ReadOnlySpan<byte> SliceSafe(ReadOnlySpan<byte> src, int offset, int length)
    {
        var delta = src.Length - offset;
        if (delta < length)
            length = delta;
        return src.Slice(offset, length);
    }

    /// <summary>
    /// Gets the heap base address.
    /// 获取堆基地址。
    /// </summary>
    /// <returns>The heap base address. / 堆基地址。</returns>
    public ulong GetHeapBase()
    {
        lock (_sync)
        {
            SendInternal(SwitchCommand.GetHeapBase());
            Span<byte> result = stackalloc byte[8];
            ReadResponse(result);
            return System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(result);
        }
    }

    /// <summary>
    /// Gets the current Title ID.
    /// 获取当前 Title ID。
    /// </summary>
    /// <returns>The Title ID string. / Title ID 字符串。</returns>
    public string GetTitleID()
    {
        lock (_sync)
        {
            SendInternal(SwitchCommand.GetTitleID());
            Span<byte> buffer = stackalloc byte[16];
            int count = ReadInternal(buffer);
            if (count != 16) throw new InvalidDataException("Invalid Title ID length.");
            return Encoding.ASCII.GetString(buffer);
        }
    }

    /// <summary>
    /// Gets the botbase version.
    /// 获取 botbase 版本。
    /// </summary>
    /// <returns>The version string. / 版本字符串。</returns>
    public string GetBotbaseVersion()
    {
        lock (_sync)
        {
            SendInternal(SwitchCommand.GetBotbaseVersion());
            return Encoding.ASCII.GetString(FlexRead()).Trim('\0', '\r');
        }
    }

    /// <summary>
    /// Gets specific game information.
    /// 获取特定游戏信息。
    /// </summary>
    /// <param name="info">The info key to retrieve. / 要检索的信息键。</param>
    /// <returns>The info value. / 信息值。</returns>
    public string GetGameInfo(string info)
    {
        lock (_sync)
        {
            SendInternal(SwitchCommand.GetGameInfo(info));
            return Encoding.UTF8.GetString(FlexRead()).Trim('\0', '\r');
        }
    }

    /// <summary>
    /// Checks if a program is running.
    /// 检查程序是否正在运行。
    /// </summary>
    /// <param name="pid">The process ID. / 进程 ID。</param>
    /// <returns>True if running, false otherwise. / 如果正在运行则为 true，否则为 false。</returns>
    public bool IsProgramRunning(ulong pid)
    {
        lock (_sync)
        {
            SendInternal(SwitchCommand.IsProgramRunning(pid));
            Span<byte> buffer = stackalloc byte[17];
            int count = ReadInternal(buffer);
            if (!ulong.TryParse(Encoding.ASCII.GetString(buffer[..count]).Trim(), out var value) || value > 1)
                throw new InvalidDataException("Invalid program status response.");
            return value == 1;
        }
    }

    /// <summary>
    /// Reads bytes from the heap using default method.
    /// 使用默认方法从堆读取字节。
    /// </summary>
    public Span<byte> ReadBytes(ulong offset, int length) => ReadLargeBytes(offset, length, RWMethod.Heap);

    /// <summary>
    /// Writes bytes to the heap using default method.
    /// 使用默认方法向堆写入字节。
    /// </summary>
    public void WriteBytes(ReadOnlySpan<byte> data, ulong offset) => WriteLargeBytes(data, offset, RWMethod.Heap);

    /// <summary>
    /// Reads bytes from main memory.
    /// 从主内存读取字节。
    /// </summary>
    public byte[] ReadBytesMain(ulong offset, int length) => ReadLargeBytes(offset, length, RWMethod.Main);

    /// <summary>
    /// Writes bytes to main memory.
    /// 向主内存写入字节。
    /// </summary>
    public void WriteBytesMain(ReadOnlySpan<byte> data, ulong offset) => WriteLargeBytes(data, offset, RWMethod.Main);

    /// <summary>
    /// Reads bytes from absolute memory address.
    /// 从绝对内存地址读取字节。
    /// </summary>
    public byte[] ReadBytesAbsolute(ulong offset, int length) => ReadLargeBytes(offset, length, RWMethod.Absolute);

    /// <summary>
    /// Writes bytes to absolute memory address.
    /// 向绝对内存地址写入字节。
    /// </summary>
    public void WriteBytesAbsolute(ReadOnlySpan<byte> data, ulong offset) => WriteLargeBytes(data, offset, RWMethod.Absolute);

    /// <summary>
    /// Reads bytes from multiple absolute memory ranges.
    /// 读取多个绝对内存范围。
    /// </summary>
    public byte[] ReadBytesAbsoluteMulti(Dictionary<ulong, int> offsets) => ReadAbsoluteMulti(offsets);

    private byte[] FlexRead()
    {
        var buffer = new byte[4096];
        int count = ReadInternal(buffer);
        return buffer[..count];
    }
}
