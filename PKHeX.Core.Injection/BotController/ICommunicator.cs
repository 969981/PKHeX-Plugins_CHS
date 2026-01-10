using System;
using System.Collections.Generic;

namespace PKHeX.Core.Injection;

/// <summary>
/// Defines the type of communication protocol used by the injector.
/// 定义注入器使用的通信协议类型。
/// </summary>
public enum InjectorCommunicationType
{
    /// <summary>
    /// Network communication via Sockets. / 通过套接字的网络通信。
    /// </summary>
    SocketNetwork = 0,
    /// <summary>
    /// USB communication. / USB 通信。
    /// </summary>
    USB = 1,
}

/// <summary>
/// Defines the basic communication interface for sending and receiving data.
/// 定义用于发送和接收数据的基本通信接口。
/// </summary>
public interface ICommunicator
{
    /// <summary>
    /// Establishes a connection.
    /// 建立连接。
    /// </summary>
    void Connect();

    /// <summary>
    /// Terminates the connection.
    /// 终止连接。
    /// </summary>
    void Disconnect();

    /// <summary>
    /// Writes data to a specified offset.
    /// 将数据写入指定的偏移量。
    /// </summary>
    /// <param name="data">The data to write. / 要写入的数据。</param>
    /// <param name="offset">The memory offset to write to. / 要写入的内存偏移量。</param>
    void WriteBytes(ReadOnlySpan<byte> data, ulong offset);

    /// <summary>
    /// Reads data from a specified offset.
    /// 从指定的偏移量读取数据。
    /// </summary>
    /// <param name="offset">The memory offset to read from. / 要读取的内存偏移量。</param>
    /// <param name="length">The number of bytes to read. / 要读取的字节数。</param>
    /// <returns>The read data. / 读取的数据。</returns>
    Span<byte> ReadBytes(ulong offset, int length);

    /// <summary>
    /// Gets or sets the connection status.
    /// 获取或设置连接状态。
    /// </summary>
    bool Connected { get; set; }

    /// <summary>
    /// Gets or sets the port number.
    /// 获取或设置端口号。
    /// </summary>
    int Port { get; set; }

    /// <summary>
    /// Gets or sets the IP address.
    /// 获取或设置 IP 地址。
    /// </summary>
    string IP { get; set; }
}

/// <summary>
/// Defines an extended communication interface for Nintendo Switch (NX).
/// 定义 Nintendo Switch (NX) 的扩展通信接口。
/// </summary>
public interface ICommunicatorNX : ICommunicator
{
    /// <summary>
    /// Gets or sets the communication protocol.
    /// 获取或设置通信协议。
    /// </summary>
    InjectorCommunicationType Protocol { get; set; }

    /// <summary>
    /// Reads bytes from the main memory.
    /// 从主内存读取字节。
    /// </summary>
    /// <param name="offset">The offset relative to the main memory base. / 相对于主内存基址的偏移量。</param>
    /// <param name="length">The number of bytes to read. / 要读取的字节数。</param>
    /// <returns>The read bytes. / 读取的字节。</returns>
    byte[] ReadBytesMain(ulong offset, int length);

    /// <summary>
    /// Reads bytes from an absolute memory address.
    /// 从绝对内存地址读取字节。
    /// </summary>
    /// <param name="offset">The absolute memory address. / 绝对内存地址。</param>
    /// <param name="length">The number of bytes to read. / 要读取的字节数。</param>
    /// <returns>The read bytes. / 读取的字节。</returns>
    byte[] ReadBytesAbsolute(ulong offset, int length);

    /// <summary>
    /// Gets the base address of the heap.
    /// 获取堆的基地址。
    /// </summary>
    /// <returns>The heap base address. / 堆基地址。</returns>
    ulong GetHeapBase();

    /// <summary>
    /// Gets the version of the botbase.
    /// 获取 botbase 的版本。
    /// </summary>
    /// <returns>The botbase version string. / botbase 版本字符串。</returns>
    string GetBotbaseVersion();

    /// <summary>
    /// Gets the Title ID of the currently running game.
    /// 获取当前运行游戏的 Title ID。
    /// </summary>
    /// <returns>The Title ID string. / Title ID 字符串。</returns>
    string GetTitleID();

    /// <summary>
    /// Gets game-specific information.
    /// 获取游戏特定信息。
    /// </summary>
    /// <param name="info">The key for the information to retrieve. / 要检索的信息键。</param>
    /// <returns>The information value. / 信息值。</returns>
    string GetGameInfo(string info);

    /// <summary>
    /// Checks if a program with the specified PID is running.
    /// 检查具有指定 PID 的程序是否正在运行。
    /// </summary>
    /// <param name="pid">The Process ID. / 进程 ID。</param>
    /// <returns>True if the program is running, otherwise false. / 如果程序正在运行则为 true，否则为 false。</returns>
    bool IsProgramRunning(ulong pid);

    /// <summary>
    /// Writes bytes to the main memory.
    /// 将字节写入主内存。
    /// </summary>
    /// <param name="data">The data to write. / 要写入的数据。</param>
    /// <param name="offset">The offset relative to the main memory base. / 相对于主内存基址的偏移量。</param>
    void WriteBytesMain(ReadOnlySpan<byte> data, ulong offset);

    /// <summary>
    /// Writes bytes to an absolute memory address.
    /// 将字节写入绝对内存地址。
    /// </summary>
    /// <param name="data">The data to write. / 要写入的数据。</param>
    /// <param name="offset">The absolute memory address. / 绝对内存地址。</param>
    void WriteBytesAbsolute(ReadOnlySpan<byte> data, ulong offset);

    /// <summary>
    /// Reads bytes from multiple absolute memory addresses.
    /// 从多个绝对内存地址读取字节。
    /// </summary>
    /// <param name="offsets">A dictionary of offsets and lengths to read. / 要读取的偏移量和长度的字典。</param>
    /// <returns>The read bytes concatenated. / 连接后的读取字节。</returns>
    byte[] ReadBytesAbsoluteMulti(Dictionary<ulong, int> offsets);
}

/// <summary>
/// Marker interface for Pokémon block communication.
/// 宝可梦数据块通信的标记接口。
/// </summary>
public interface IPokeBlocks : ICommunicator;
