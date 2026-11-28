using System;
using System.Linq;
using static System.Buffers.Binary.BinaryPrimitives;

namespace PKHeX.Core.Injection;

/// <summary>
/// Provides utility methods related to injection/memory reading.
/// Contains helper methods for pointer expression parsing, pointer extensions, and searching for key values in save blocks.
/// Designed to be used with `ICommunicatorNX` / `PokeSysBotMini` for reading main module and absolute address data.
/// 提供与注入/内存读取相关的工具方法。
/// 包含指针表达式解析、指针扩展与在存档块中搜索键值的帮助方法。
/// 方法设计用于与 `ICommunicatorNX` / `PokeSysBotMini` 配合使用以读取主模块与绝对地址数据。
/// </summary>
public static class InjectionUtil
{
    /// <summary>
    /// Represents an invalid or failed pointer address value (0 indicates invalid).
    /// 表示无效或解析失败的指针地址值（0 表示无效）。
    /// </summary>
    public const ulong INVALID_PTR = 0;

    /// <summary>
    /// Parses and reads the final address based on a pointer expression like "[[[main+ADDR]+B8]+10]+A0]+20".
    /// 根据类似 "[[[main+ADDR]+B8]+10]+A0]+20" 形式的指针表达式解析并读取最终地址。
    /// </summary>
    /// <param name="sb">Communicator implementing <see cref="ICommunicatorNX"/>, used for reading process memory and heap base. / 实现了 <see cref="ICommunicatorNX"/> 的通信器，用于读取进程内存与堆基址。</param>
    /// <param name="ptr">Pointer chain expression string. Allows "main" as base placeholder, uses '+' to connect offsets. / 指针链表达式字符串。允许使用 "main" 作为基址占位符，使用 '+' 连接偏移。</param>
    /// <param name="heapRelative">If <c>true</c>, the return value is relative to the heap base (subtracted); otherwise returns absolute address. / 若为 <c>true</c>，返回值将相对于堆基址（即减去堆基址）；否则返回绝对地址。</param>
    /// <returns>
    /// The parsed and read address (relative to heap or absolute, depending on <paramref name="heapRelative"/>).
    /// Returns <see cref="INVALID_PTR"/> if parameters are invalid or parsing fails.
    /// 解析并读取后的地址（相对于堆或绝对地址，根据 <paramref name="heapRelative"/>）。
    /// 若参数无效或解析失败，返回 <see cref="INVALID_PTR"/>。
    /// </returns>
    public static ulong GetPointerAddress(this ICommunicatorNX sb, string ptr, bool heapRelative = true)
    {
        if (string.IsNullOrWhiteSpace(ptr) || ptr.AsSpan().IndexOfAny('-', '/', '*') != -1)
            return INVALID_PTR;

        while (ptr.Contains("]]"))
            ptr = ptr.Replace("]]", "]+0]");

        uint finadd = 0;
        if (!ptr.EndsWith(']'))
        {
            finadd = Util.GetHexValue(ptr.Split('+').Last());
            int lastindex = ptr.LastIndexOf('+');
            if (lastindex != -1)
                ptr = ptr[..lastindex];
        }
        var jumps = ptr.Replace("main", "").Replace("[", "").Replace("]", "").Split("+", StringSplitOptions.RemoveEmptyEntries);
        if (jumps.Length == 0)
            return INVALID_PTR;

        var initaddress = Util.GetHexValue(jumps[0].Trim());
        ulong address = ReadUInt64LittleEndian(sb.ReadBytesMain(initaddress, 0x8));
        // Preserve the historical single-main-offset convention.
        if (jumps.Length == 1 && finadd == 0)
            return initaddress;
        for (int i = 1; i < jumps.Length; i++)
        {
            if (address == 0) return INVALID_PTR;
            var val = Util.GetHexValue(jumps[i].Trim());
            address = ReadUInt64LittleEndian(sb.ReadBytesAbsolute(checked(address + val), 0x8));
        }
        if (address == 0) return INVALID_PTR;
        address = checked(address + finadd);
        if (heapRelative)
        {
            ulong heap = sb.GetHeapBase();
            if (heap == 0 || address <= heap) return INVALID_PTR;
            address -= heap;
        }
        return address;
    }

    /// <summary>
    /// Appends a series of offsets to create a new pointer chain expression.
    /// For example, calling <c>"main+ADDR".ExtendPointer(0xB8, 0x10)</c> yields <c>"[main+ADDR]+B8]+10"</c>.
    /// 将一系列偏移追加为新的指针链表达式。
    /// 例如调用 <c>"main+ADDR".ExtendPointer(0xB8, 0x10)</c> 会生成 <c>"[main+ADDR]+B8]+10"</c> 的链式表达。
    /// </summary>
    /// <param name="pointer">Existing pointer expression (e.g. "main+ADDR" or already chained with brackets). / 已有的指针表达式（如 "main+ADDR" 或已包含方括号的链）。</param>
    /// <param name="jumps">List of hexadecimal offsets to append. / 要追加的十六进制偏移列表。</param>
    /// <returns>New pointer expression string containing appended offsets. / 包含追加偏移的新指针表达式字符串。</returns>
    public static string ExtendPointer(this string pointer, params uint[] jumps)
    {
        foreach (var jump in jumps)
            pointer = $"[{pointer}]+{jump:X}";

        return pointer;
    }

    /// <summary>
    /// Binary searches for a specified key value in the specified save block array, returning the start address of the found block.
    /// Used to locate specific blocks within Switch save block indices (saveblocks).
    /// 在指定的存档块数组中二分搜索指定的键值（key），返回找到的块起始地址。
    /// 用于在 Switch 存档块索引（saveblocks）中查找特定的块位置。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance containing version info and communicator. / PokeSysBotMini 实例，包含版本信息与通信器。</param>
    /// <param name="saveblocks">Pointer expression to the save block array (passed to <see cref="ICommunicatorNX.GetPointerAddress(string, bool)"/>). / 指向保存块数组的指针表达式（传入给 <see cref="ICommunicatorNX.GetPointerAddress(string, bool)"/>）。</param>
    /// <param name="key">The 32-bit key value to search for. / 要搜索的 32 位键值。</param>
    /// <returns>
    /// Returns the absolute address (mid) containing the block if found; otherwise, 0.
    /// Returns 0 if communicator type mismatch or error.
    /// 若找到返回该块的绝对地址（mid），否则返回 0。
    /// 如果通信器类型不匹配或出错，也会返回 0。
    /// </returns>
    public static ulong SearchSaveKey(this PokeSysBotMini psb, string saveblocks, uint key)
    {
        if (psb.com is not ICommunicatorNX nx)
            return 0;

        var ptr = nx.GetPointerAddress(saveblocks, false);
        var dt = nx.ReadBytesAbsolute(ptr + 8, 16).AsSpan();
        var start = ReadUInt64LittleEndian(dt[..8]);
        var end = ReadUInt64LittleEndian(dt[8..]);
        var size = (ulong)GetBlockSize(psb.Version);

        while (start < end)
        {
            var count = (end - start) / size;
            var mid = start + ((count >> 1) * size);
            var found = ReadUInt32LittleEndian(nx.ReadBytesAbsolute(mid, 4));
            if (found == key)
                return mid;

            if (found >= key)
                end = mid;
            else
                start = mid + size;
        }
        return 0;
    }

    /// <summary>
    /// Returns the save block size based on the running LiveHeX version.
    /// 根据运行的 LiveHeX 版本返回存档块的大小。
    /// </summary>
    /// <param name="version">Target LiveHeX version. / 目标的 LiveHeX 运行版本。</param>
    /// <returns>Byte size of the save block; returns 48 for newer versions, otherwise 32. / 存档块的字节大小；对较新版本返回 48，否则返回 32。</returns>
    private static int GetBlockSize(LiveHeXVersion version) => version switch
    {
        
        >= LiveHeXVersion.SV_v130 and < LiveHeXVersion.ZA_v101 => 48,
        _ => 32,
    };
}
