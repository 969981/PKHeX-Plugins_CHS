using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PKHeX.Core.Injection;

/// <summary>
/// Encodes commands to be sent as a <see cref="byte"/> array to a Nintendo Switch running a sys-module.
/// </summary>
public static class SwitchCommand
{
    private static readonly Encoding Encoder = Encoding.ASCII;

    private static byte[] Encode(string command, bool crlf = true)
    {
        if (crlf)
            command += "\r\n";
        return Encoder.GetBytes(command);
    }

    private static string Encode(IEnumerable<long> jumps) => string.Concat(jumps.Select(z => $" {z}"));
    private static string Encode(IReadOnlyDictionary<ulong, int> offsetSizeDictionary) => string.Concat(offsetSizeDictionary.Select(z => $" 0x{z.Key:X16} {z.Value}"));

    private static string ToHex(ReadOnlySpan<byte> data)
    {
        var result = new StringBuilder(data.Length * 2);
        foreach (var b in data)
            result.Append(b.ToString("X2"));
        return result.ToString();
    }

    /// <summary>
    /// Removes the virtual controller from the bot. Allows physical controllers to control manually.
    /// 从机器人移除虚拟控制器。允许物理控制器手动控制。
    /// </summary>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] DetachController(bool crlf = true) => Encode("detachController", crlf);

    /*
     *
     * Controller Button Commands
     *
     */

    /// <summary>
    /// Presses and releases a <see cref="SwitchButton"/> for 50ms.
    /// 按下并释放 <see cref="SwitchButton"/> 50 毫秒。
    /// </summary>
    /// <remarks>Press &amp; Release timing is performed by the console automatically. / 按下和释放的时间由控制台自动执行。</remarks>
    /// <param name="button">Button to click. / 要点击的按钮。</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] Click(SwitchButton button, bool crlf = true) => Encode($"click {button}", crlf);

    /// <summary>
    /// Presses and does NOT release a <see cref="SwitchButton"/>.
    /// 按下且不释放 <see cref="SwitchButton"/>。
    /// </summary>
    /// <param name="button">Button to hold. / 要按住的按钮。</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] Hold(SwitchButton button, bool crlf = true) => Encode($"press {button}", crlf);

    /// <summary>
    /// Releases the held <see cref="SwitchButton"/>.
    /// 释放按住的 <see cref="SwitchButton"/>。
    /// </summary>
    /// <param name="button">Button to release. / 要释放的按钮。</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] Release(SwitchButton button, bool crlf = true) => Encode($"release {button}", crlf);

    /*
     *
     * Controller Stick Commands
     *
     */

    /// <summary>
    /// Sets the specified <see cref="stick"/> to the desired <see cref="x"/> and <see cref="y"/> positions.
    /// 将指定的 <see cref="stick"/> 设置为所需的 <see cref="x"/> 和 <see cref="y"/> 位置。
    /// </summary>
    /// <param name="stick">Stick to reset / 要重置的摇杆</param>
    /// <param name="x">X position / X 位置</param>
    /// <param name="y">Y position / Y 位置</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] SetStick(SwitchStick stick, short x, short y, bool crlf = true) => Encode($"setStick {stick} {x} {y}", crlf);

    /// <summary>
    /// Resets the specified <see cref="stick"/> to (0,0)
    /// 将指定的 <see cref="stick"/> 重置为 (0,0)。
    /// </summary>
    /// <param name="stick">Stick to reset / 要重置的摇杆</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] ResetStick(SwitchStick stick, bool crlf = true) => SetStick(stick, 0, 0, crlf);

    /*
     *
     * Memory I/O Commands
     *
     */

    /// <summary>
    /// Requests the Bot to send <see cref="count"/> bytes from <see cref="offset"/>.
    /// 请求机器人从 <see cref="offset"/> 发送 <see cref="count"/> 个字节。
    /// </summary>
    /// <param name="offset">Address of the data / 数据地址</param>
    /// <param name="count">Amount of bytes / 字节数</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] Peek(ulong offset, int count, bool crlf = true) => Encode($"peek 0x{offset:X16} {count}", crlf);

    /// <summary>
    /// Requests the Bot to send concat bytes from offsets of sizes in the <see cref="offsetSizeDictionary"/> relative to the heap.
    /// 请求机器人从相对于堆的 <see cref="offsetSizeDictionary"/> 中的大小偏移量发送合并字节。
    /// </summary>
    /// <param name="offsetSizeDictionary">Dictionary of offset and sizes to be looked up / 要查找的偏移量和大小的字典</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] PeekMulti(IReadOnlyDictionary<ulong, int> offsetSizeDictionary, bool crlf = true) => Encode($"peekMulti{Encode(offsetSizeDictionary)}", crlf);

    /// <summary>
    /// Sends the Bot <see cref="data"/> to be written to <see cref="offset"/>.
    /// 发送要在 <see cref="offset"/> 处写入的 <see cref="data"/> 给机器人。
    /// </summary>
    /// <param name="offset">Address of the data / 数据地址</param>
    /// <param name="data">Data to write / 要写入的数据</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] Poke(ulong offset, ReadOnlySpan<byte> data, bool crlf = true) => Encode($"poke 0x{offset:X16} 0x{ToHex(data)}", crlf);

    /// <summary>
    /// Requests the Bot to send <see cref="count"/> bytes from absolute <see cref="offset"/>.
    /// 请求机器人从绝对 <see cref="offset"/> 发送 <see cref="count"/> 个字节。
    /// </summary>
    /// <param name="offset">Absolute address of the data / 数据的绝对地址</param>
    /// <param name="count">Amount of bytes / 字节数</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] PeekAbsolute(ulong offset, int count, bool crlf = true) => Encode($"peekAbsolute 0x{offset:X16} {count}", crlf);

    /// <summary>
    /// Requests the Bot to send concat bytes from offsets of sizes in the <see cref="offsetSizeDictionary"/> in absolute space.
    /// 请求机器人从绝对空间中的 <see cref="offsetSizeDictionary"/> 中的大小偏移量发送合并字节。
    /// </summary>
    /// <param name="offsetSizeDictionary">Dictionary of offset and sizes to be looked up / 要查找的偏移量和大小的字典</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] PeekAbsoluteMulti(IReadOnlyDictionary<ulong, int> offsetSizeDictionary, bool crlf = true) => Encode($"peekAbsoluteMulti{Encode(offsetSizeDictionary)}", crlf);

    /// <summary>
    /// Sends the Bot <see cref="data"/> to be written to absolute <see cref="offset"/>.
    /// 发送要在绝对 <see cref="offset"/> 处写入的 <see cref="data"/> 给机器人。
    /// </summary>
    /// <param name="offset">Absolute address of the data / 数据的绝对地址</param>
    /// <param name="data">Data to write / 要写入的数据</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] PokeAbsolute(ulong offset, ReadOnlySpan<byte> data, bool crlf = true) => Encode($"pokeAbsolute 0x{offset:X16} 0x{ToHex(data)}", crlf);

    /// <summary>
    /// Requests the Bot to send <see cref="count"/> bytes from main <see cref="offset"/>.
    /// 请求机器人从主 <see cref="offset"/> 发送 <see cref="count"/> 个字节。
    /// </summary>
    /// <param name="offset">Main NSO address of the data / 数据的主 NSO 地址</param>
    /// <param name="count">Amount of bytes / 字节数</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] PeekMain(ulong offset, int count, bool crlf = true) => Encode($"peekMain 0x{offset:X16} {count}", crlf);

    /// <summary>
    /// Requests the Bot to send concat bytes from offsets of sizes in the <see cref="offsetSizeDictionary"/> relative to the main region.
    /// 请求机器人从相对于主区域的 <see cref="offsetSizeDictionary"/> 中的大小偏移量发送合并字节。
    /// </summary>
    /// <param name="offsetSizeDictionary">Dictionary of offset and sizes to be looked up / 要查找的偏移量和大小的字典</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] PeekMainMulti(IReadOnlyDictionary<ulong, int> offsetSizeDictionary, bool crlf = true) => Encode($"peekMainMulti{Encode(offsetSizeDictionary)}", crlf);

    /// <summary>
    /// Sends the Bot <see cref="data"/> to be written to main <see cref="offset"/>.
    /// 发送要在主 <see cref="offset"/> 处写入的 <see cref="data"/> 给机器人。
    /// </summary>
    /// <param name="offset">Main NSO address of the data / 数据的主 NSO 地址</param>
    /// <param name="data">Data to write / 要写入的数据</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] PokeMain(ulong offset, ReadOnlySpan<byte> data, bool crlf = true) => Encode($"pokeMain 0x{offset:X16} 0x{ToHex(data)}", crlf);

    /*
     *
     * Pointer Commands
     *
     */

    /// <summary>
    /// Requests the Bot to send <see cref="count"/> bytes from pointer traversals defined by <see cref="jumps"/>
    /// 请求机器人从 <see cref="jumps"/> 定义的指针遍历发送 <see cref="count"/> 个字节。
    /// </summary>
    /// <param name="jumps">All traversals in the pointer expression / 指针表达式中的所有遍历</param>
    /// <param name="count">Amount of bytes / 字节数</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] PointerPeek(IEnumerable<long> jumps, int count, bool crlf = true) => Encode($"pointerPeek {count}{Encode(jumps)}", crlf);

    /// <summary>
    /// Sends the Bot <see cref="data"/> to be written to the offset at the end pointer traversals defined by <see cref="jumps"/>.
    /// 发送要在 <see cref="jumps"/> 定义的结束指针遍历的偏移量处写入的 <see cref="data"/> 给机器人。
    /// </summary>
    /// <param name="jumps">All traversals in the pointer expression / 指针表达式中的所有遍历</param>
    /// <param name="data">Data to write / 要写入的数据</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] PointerPoke(IEnumerable<long> jumps, ReadOnlySpan<byte> data, bool crlf = true) => Encode($"pointerPoke 0x{ToHex(data)}{Encode(jumps)}", crlf);

    /// <summary>
    /// Requests the Bot to solve the pointer traversals defined by <see cref="jumps"/> and send the final absolute offset.
    /// 请求机器人解析 <see cref="jumps"/> 定义的指针遍历并发送最终绝对偏移量。
    /// </summary>
    /// <param name="jumps">All traversals in the pointer expression / 指针表达式中的所有遍历</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] PointerAll(IEnumerable<long> jumps, bool crlf = true) => Encode($"pointerAll{Encode(jumps)}", crlf);

    /// <summary>
    /// Requests the Bot to solve the pointer traversals defined by <see cref="jumps"/> and send the final offset relative to the heap region.
    /// 请求机器人解析 <see cref="jumps"/> 定义的指针遍历并发送相对于堆区域的最终偏移量。
    /// </summary>
    /// <param name="jumps">All traversals in the pointer expression / 指针表达式中的所有遍历</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] PointerRelative(IEnumerable<long> jumps, bool crlf = true) => Encode($"pointerRelative{Encode(jumps)}", crlf);

    /*
     *
     * Process Info Commands
     *
     */

    /// <summary>
    /// Requests the main NSO base of attached process.
    /// 请求附加进程的主 NSO 基址。
    /// </summary>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] GetMainNsoBase(bool crlf = true) => Encode("getMainNsoBase", crlf);

    /// <summary>
    /// Requests the heap base of attached process.
    /// 请求附加进程的堆基址。
    /// </summary>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] GetHeapBase(bool crlf = true) => Encode("getHeapBase", crlf);

    /// <summary>
    /// Requests the title id of attached process.
    /// 请求附加进程的 title id。
    /// </summary>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] GetTitleID(bool crlf = true) => Encode("getTitleID", crlf);

    /// <summary>
    /// Requests the build id of attached process.
    /// 请求附加进程的 build id。
    /// </summary>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] GetBuildID(bool crlf = true) => Encode("getBuildID", crlf);

    /// <summary>
    /// Requests the sys-botbase or usb-botbase version.
    /// 请求 sys-botbase 或 usb-botbase 版本。
    /// </summary>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] GetBotbaseVersion(bool crlf = true) => Encode("getVersion", crlf);

    /// <summary>
    /// Receives requested information about the currently running game application.
    /// 接收有关当前运行的游戏应用程序的请求信息。
    /// </summary>
    /// <param name="info">Valid parameters and their return types: icon (byte[]), version (string), rating (int), author (string), name (string) / 有效参数及其返回基类型：icon (byte[]), version (string), rating (int), author (string), name (string)</param>
    /// <param name="crlf">Line terminator (unused by USB's protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] GetGameInfo(ReadOnlySpan<char> info, bool crlf = true) => Encode($"game {info}", crlf);

    /// <summary>
    /// Checks if a process is running.
    /// 检查进程是否正在运行。
    /// </summary>
    /// <param name="pid">Process ID / 进程 ID</param>
    /// <param name="crlf">Line terminator (unused by USB protocol) / 行终止符（USB 协议不使用）</param>
    /// <returns>Encoded command bytes / 编码的命令字节</returns>
    public static byte[] IsProgramRunning(ulong pid, bool crlf = true) => Encode($"isProgramRunning 0x{pid:x16}", crlf);
}
