using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using static System.Buffers.Binary.BinaryPrimitives;
using static PKHeX.Core.Injection.LiveHeXVersion;

namespace PKHeX.Core.Injection;

/// <summary>
/// Pointer/memory injection protocol implementation for BD/SP/BDSP (Brilliant Diamond/Shining Pearl/Both).
/// Provides box/slot read/write, special block read/write, and parsing/conversion logic for various memory blocks for this platform version.
/// BD/SP/BDSP（剑盾/白金衍生版本） 指针/内存访问注入协议实现。
/// 提供针对该平台版本的盒子/槽位读写、特殊块读取/写入以及若干内存块的解析与转换逻辑。
/// </summary>
public sealed class LPBDSP : InjectionBase
{
    /// <summary>
    /// Collection of supported LiveHeX versions (Read-only span).
    /// 支持的 LiveHeX 版本集合（只读切片）。
    /// </summary>
    public static ReadOnlySpan<LiveHeXVersion> SupportedVersions =>
    [
        BD_v100,
        BD_v110,
        BD_v111,
        BDSP_v112,
        BDSP_v113,
        BDSP_v120,
        BD_v130,
        SP_v100,
        SP_v110,
        SP_v111,
        BDSP_v112,
        BDSP_v113,
        BDSP_v120,
        SP_v130,
    ];

    /// <summary>Item block size in storage representation. / 物品区块在存储表示中的字节大小。</summary>
    private const int ITEM_BLOCK_SIZE = 0xBB80;
    /// <summary>Item block size in RAM (compressed/structured representation). / 物品区块在 RAM 中的字节大小（压缩/结构化表示）。</summary>
    private const int ITEM_BLOCK_SIZE_RAM = (0xBB80 / 0x10) * 0xC;

    /// <summary>Underground Item (UG) block size in storage representation (Entry count * Entry size). / 地下物品（UG）区块在存储表示中的字节大小（条目数 * 条目大小）。</summary>
    private const int UG_ITEM_BLOCK_SIZE = 999 * 0xC;
    /// <summary>Underground Item block size in RAM (compressed representation). / 地下物品在 RAM 中的字节大小（压缩表示）。</summary>
    private const int UG_ITEM_BLOCK_SIZE_RAM = 999 * 0x8;

    /// <summary>Daycare block size in storage representation. / 托儿所区块在存储表示中的字节大小。</summary>
    private const int DAYCARE_BLOCK_SIZE = 0x2C0;
    /// <summary>Daycare block size in RAM (storage/extra fields serialized). / 托儿所区块在 RAM 中的字节大小（存储/额外字段序列化表示）。</summary>
    private const int DAYCARE_BLOCK_SIZE_RAM = 0x8 * 4;

    /// <summary>MyStatus block size in storage representation. / 训练师状态区块在存储表示中的字节大小。</summary>
    private const int MYSTATUS_BLOCK_SIZE = 0x50;
    /// <summary>MyStatus block size in RAM (internal field representation). / 训练师状态区块在 RAM 中的字节大小（内部字段表示）。</summary>
    private const int MYSTATUS_BLOCK_SIZE_RAM = 0x34;

    /// <summary>
    /// Mapping of string block names to operation methods (used for ReadBlockFromString / WriteBlockFromString).
    /// Each entry contains a read function and a write action.
    /// 字符串块到操作方法的映射（用于 ReadBlockFromString / WriteBlockFromString）。
    /// 每个条目包含读取函数与写入动作。
    /// </summary>
    public static readonly Dictionary<string, (Func<PokeSysBotMini, byte[]?>, Action<PokeSysBotMini, byte[]>)> FunctionMap = new()
    {
        { "Items", (GetItemBlock, SetItemBlock) },
        { "MyStatus", (GetMyStatusBlock, SetMyStatusBlock) },
        { "Underground", (GetUGItemBlock, SetUGItemBlock) },
        { "Daycare", (GetDaycareBlock, SetDaycareBlock) },
    };

    /// <summary>
    /// Specifies the command mapping to execute in the UI when triggering certain block reads (to open corresponding interface for data consistency).
    /// 指定在触发读取某些块时需要在 UI 上执行的命令映射（便于打开对应界面以保证数据一致性）。
    /// </summary>
    public override Dictionary<string, string> SpecialBlocks { get; } = new()
    {
        { "Items", "B_OpenItemPouch_Click" },
        { "Underground", "B_OpenUGSEditor_Click" },
    };

#pragma warning disable CS8602 // Dereference of a possibly null reference.

    /// <summary>
    /// Dynamically collects the custom block type collection implementing ICustomBlock (used to support extended blocks).
    /// 动态搜集实现了 ICustomBlock 的自定义块类型集合（用于支持扩展块）。
    /// </summary>
    public static readonly IEnumerable<Type> types = Assembly.GetAssembly(typeof(ICustomBlock)).GetTypes().Where(t => typeof(ICustomBlock).IsAssignableFrom(t) && !t.IsInterface);

    /// <summary>
    /// Gets the object pointer array in memory for each Pokemon in the specified box (returns raw pointer array, excluding vtable offset).
    /// This function resolves the box pointer table and reads the corresponding pointer list.
    /// 根据盒子索引获取该盒子内每个精灵在内存中的对象指针数组（返回原始指针数组，不包含 vtable 偏移）。
    /// 该函数会解析盒子指针表并读取对应指针列表。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance, containing communicator and version info. / PokeSysBotMini 实例，包含通讯器与版本信息。</param>
    /// <param name="box">The box index to read (0-based). / 要读取的盒子索引（0-based）。</param>
    /// <returns>Returns the object pointer array for each slot (ulong[]). May return empty array if pointer invalid or table empty. / 返回每个槽位的对象指针数组（ulong[]）。若指针无效或表为空可能返回空数组。</returns>
    private static ulong[] GetPokemonPointers(PokeSysBotMini psb, int box)
    {
        var sb = (ICommunicatorNX)psb.com;
        var (ptr, count) = RamOffsets.BoxOffsets(psb.Version);
        var addr = sb.GetPointerAddress(ptr);
        if (addr == InjectionUtil.INVALID_PTR)
            throw new Exception("Invalid Pointer string.");

        if ((uint)box >= (uint)count) throw new ArgumentOutOfRangeException(nameof(box));
        var b = psb.com.ReadBytes(addr, checked(count * 8));
        if (b.Length != count * 8) throw new System.IO.InvalidDataException("Incomplete box pointer table.");
        var rawBox = ReadUInt64LittleEndian(b.Slice(box * 8, 8));
        if (rawBox == 0) throw new System.IO.InvalidDataException("Null box object pointer.");
        var boxptr = checked(rawBox + 0x20);
        b = sb.ReadBytesAbsolute(boxptr, psb.SlotCount * 8);
        if (b.Length != psb.SlotCount * 8) throw new System.IO.InvalidDataException("Incomplete slot pointer table.");
        var pkmptrs = ArrayUtil.EnumerateSplit(b.ToArray(), 8).Select(z => ReadUInt64LittleEndian(z)).ToArray();
        if (pkmptrs.Any(z => z == 0 || z > ulong.MaxValue - 0x20 - (ulong)psb.SlotSize) || pkmptrs.Distinct().Count() != psb.SlotCount)
            throw new System.IO.InvalidDataException("Invalid or duplicate slot object pointers.");
        return pkmptrs;
    }

    // relative to: PlayerWork.SaveData_TypeInfo
    /// <summary>
    /// Gets the base pointer expression for the trainer-related structure (returns different strings for different versions).
    /// Returns null if the current version is not supported or unknown.
    /// 获取训练师相关结构的基准指针表达式（针对不同版本返回不同字符串）。
    /// 返回 null 表示当前版本不支持或未知。
    /// </summary>
    /// <param name="lv">Target version. / 目标版本。</param>
    /// <returns>Pointer expression or null. / 指针表达式或 null。</returns>
    private static string? GetTrainerPointer(LiveHeXVersion lv) => lv switch
    {
        BD_v130 => "[[[main+4C64DC0]+B8]+10]+E0",
        SP_v130 => "[[[main+4E7BE98]+B8]+10]+E0",
        BDSP_v120 => "[[[main+4E36C58]+B8]+10]+E0",
        BDSP_v113 => "[[[main+4E59E60]+B8]+10]+E0",
        BDSP_v112 => "[[[main+4E34DD0]+B8]+10]+E0",
        BD_v111 => "[[[main+4C1DCF8]+B8]+10]+E0",
        SP_v111 => "[[[main+4E34DD0]+B8]+10]+E0",
        _ => null,
    };

    // relative to: PlayerWork.SaveData_TypeInfo
    /// <summary>Gets the pointer expression for the item pointer table (by version). / 获取物品指针表的指针表达式（按版本）。</summary>
    private static string? GetItemPointers(LiveHeXVersion lv) => lv switch
    {
        BD_v130 => "[[[[main+4C64DC0]+B8]+10]+48]+20",
        SP_v130 => "[[[[main+4E7BE98]+B8]+10]+48]+20",
        BDSP_v120 => "[[[[main+4E36C58]+B8]+10]+48]+20",
        BDSP_v113 => "[[[[main+4E59E60]+B8]+10]+48]+20",
        BDSP_v112 => "[[[[main+4E34DD0]+B8]+10]+48]+20",
        BD_v111 => "[[[[main+4C1DCF8]+B8]+10]+48]+20",
        SP_v111 => "[[[[main+4E34DD0]+B8]+10]+48]+20",
        _ => null,
    };

    // relative to: PlayerWork.SaveData_TypeInfo
    /// <summary>Gets the pointer expression for the underground item pointer table (by version). / 获取地下物品指针表的指针表达式（按版本）。</summary>
    private static string? GetUndergroundPointers(LiveHeXVersion lv) => lv switch
    {
        BD_v130 => "[[[[main+4C64DC0]+B8]+10]+50]+20",
        SP_v130 => "[[[[main+4E7BE98]+B8]+10]+50]+20",
        BDSP_v120 => "[[[[main+4E36C58]+B8]+10]+50]+20",
        BDSP_v113 => "[[[[main+4E59E60]+B8]+10]+50]+20",
        BDSP_v112 => "[[[[main+4E34DD0]+B8]+10]+50]+20",
        BD_v111 => "[[[[main+4C1DCF8]+B8]+10]+50]+20",
        SP_v111 => "[[[[main+4E34DD0]+B8]+10]+50]+20",
        _ => null,
    };

    // relative to: PlayerWork.SaveData_TypeInfo
    /// <summary>Gets the daycare-related pointer expression (by version). / 获取托儿所相关指针表达式（按版本）。</summary>
    private static string? GetDaycarePointers(LiveHeXVersion lv) => lv switch
    {
        BD_v130 => "[[[main+4C64DC0]+B8]+10]+450",
        SP_v130 => "[[[main+4E7BE98]+B8]+10]+450",
        BDSP_v120 => "[[[main+4E36C58]+B8]+10]+450",
        BDSP_v113 => "[[[main+4E59E60]+B8]+10]+450",
        BDSP_v112 => "[[[main+4E34DD0]+B8]+10]+450",
        BD_v111 => "[[[main+4C1DCF8]+B8]+10]+450",
        SP_v111 => "[[[main+4E34DD0]+B8]+10]+450",
        _ => null,
    };

    /// <summary>
    /// Reads all slot data for the specified box (using absolute pointers to read multiple addresses).
    /// If communicator does not support pointer resolution, returns concatenated allpkm.
    /// 读取指定盒子的所有槽位数据（使用绝对指针读取多个地址）。
    /// 若通讯器不支持指针解析则返回合并的 allpkm。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance. / PokeSysBotMini 实例。</param>
    /// <param name="box">Box index (0-based). / 盒子索引（0-based）。</param>
    /// <param name="_">Unused length parameter (reserved to match base class signature). / 未使用的长度参数（保留以匹配基类签名）。</param>
    /// <param name="allpkm">Optional list of collected slot data (base class compatibility). / 可选的已收集槽位数据列表（兼容基类）。</param>
    /// <returns>Returns byte concatenation of all slots in the box. / 返回盒子所有槽位的字节拼接。</returns>
    public override Span<byte> ReadBox(PokeSysBotMini psb, int box, int _, List<byte[]> allpkm)
    {
        if (psb.com is not ICommunicatorNX sb)
            return ArrayUtil.ConcatAll(allpkm.ToArray());

        var pkmptrs = GetPokemonPointers(psb, box);
        if (pkmptrs.Length == 0)
            return ArrayUtil.ConcatAll(allpkm.ToArray());
        var offsets = pkmptrs.ToDictionary(p => p + 0x20, _ => psb.SlotSize);
        return sb.ReadBytesAbsoluteMulti(offsets);
    }

    /// <summary>
    /// Reads data for the specified slot (based on object pointer + 0x20 offset to skip vtable).
    /// 读取指定槽位的数据（基于对象指针 + 0x20 偏移以跳过 vtable）。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance. / PokeSysBotMini 实例。</param>
    /// <param name="box">Box index. / 盒子索引。</param>
    /// <param name="slot">Slot index. / 槽位索引。</param>
    /// <returns>Returns byte array of the slot (Span&lt;byte&gt;), returns empty array if failed. / 返回槽位的字节数组（Span&lt;byte&gt;），若失败返回空长度的数组。</returns>
    public override Span<byte> ReadSlot(PokeSysBotMini psb, int box, int slot)
    {
        if (psb.com is not ICommunicatorNX sb)
            return new byte[psb.SlotSize];

        var pkmptrs = GetPokemonPointers(psb, box);
        if (pkmptrs.Length == 0)
            return [];
        var pkmptr = pkmptrs[slot];
        return sb.ReadBytesAbsolute(pkmptr + 0x20, psb.SlotSize);
    }

    /// <summary>
    /// Writes single slot data back to memory (writes absolutely to object data pointer + 0x20).
    /// 将单个槽位数据写回到内存（使用绝对写入到对象数据指针 + 0x20）。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance. / PokeSysBotMini 实例。</param>
    /// <param name="data">Slot data to write (read-only span). / 要写入的槽位数据（只读切片）。</param>
    /// <param name="box">Box index. / 盒子索引。</param>
    /// <param name="slot">Slot index. / 槽位索引。</param>
    public override void SendSlot(PokeSysBotMini psb, ReadOnlySpan<byte> data, int box, int slot)
    {
        if (psb.com is not ICommunicatorNX sb)
            return;

        var pkmptrs = GetPokemonPointers(psb, box);
        if (pkmptrs.Length == 0)
            return;
        var pkmptr = pkmptrs[slot];
        sb.WriteBytesAbsolute(data, pkmptr + 0x20);
    }

    public override void SendBox(PokeSysBotMini psb, Span<byte> boxData, int box)
    {
        if (psb.com is not ICommunicatorNX sb)
            return;

        int size = psb.SlotSize;
        var pkmptrs = GetPokemonPointers(psb, box);
        if (pkmptrs.Length == 0)
            return;
        for (int i = 0; i < psb.SlotCount; i++)
            sb.WriteBytesAbsolute(boxData.Slice(i * size, size), pkmptrs[i] + 0x20);
    }

    /// <summary>
    /// Gets trainer data (converting RAM representation to save representation).
    /// Reads name and other fields from memory, combines them into a fixed-length buffer, and returns it.
    /// 获取训练师数据（将 RAM 表示转换为保存表示）。
    /// 从内存读取名字以及其他字段并合并到固定长度缓冲区返回。
    /// </summary>
    public static readonly Func<PokeSysBotMini, byte[]?> GetTrainerData = psb =>
    {
        var lv = psb.Version;
        var ptr = GetTrainerPointer(lv);
        if (ptr is null || psb.com is not ICommunicatorNX sb)
            return null;

        var retval = new byte[MYSTATUS_BLOCK_SIZE];
        var ram_block = sb.GetPointerAddress(ptr);
        if (ram_block == InjectionUtil.INVALID_PTR)
            throw new Exception("Invalid Pointer string.");

        var trainer_name = ptr.ExtendPointer(0x14);
        var trainer_name_addr = sb.GetPointerAddress(trainer_name);
        if (trainer_name_addr == InjectionUtil.INVALID_PTR)
            throw new Exception("Invalid Pointer string.");

        psb.com.ReadBytes(trainer_name_addr, 0x1A).CopyTo(retval.AsSpan());

        var extra = psb.com.ReadBytes(ram_block, MYSTATUS_BLOCK_SIZE_RAM);
        // TID, SID, Money, Male
        extra.Slice(0x8, 0x9).CopyTo(retval.AsSpan(0x1C));
        // Region Code, Badge Count, TrainerView, ROMCode, GameClear
        extra.Slice(0x11, 0x5).CopyTo(retval.AsSpan(0x28));
        // BodyType, Fashion ID
        extra.Slice(0x16, 0x2).CopyTo(retval.AsSpan(0x30));
        // StarterType, DSPlayer, FollowIndex, X, Y, Height, Rotation
        extra[0x18..].ToArray().CopyTo(retval, 0x34);

        return retval;
    };

    /// <summary>
    /// Reads and expands the Item RAM representation to storage representation (reassembles 0xC entries from compressed RAM representation into 0x10 entries).
    /// 从物品 RAM 表示读取并展开到保存表示（将 0xC 条目从压缩的 RAM 表示重组为 0x10 条目）。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance. / PokeSysBotMini 实例。</param>
    /// <returns>Returns item block byte array or null (if unavailable). / 返回物品区块字节数组或 null（如不可用）。</returns>
    private static byte[]? GetItemBlock(PokeSysBotMini psb)
    {
        var ptr = GetItemPointers(psb.Version);
        if (ptr is null)
            return null;

        var nx = (ICommunicatorNX)psb.com;
        var addr = nx.GetPointerAddress(ptr);
        if (addr == InjectionUtil.INVALID_PTR)
            throw new Exception("Invalid Pointer string.");

        var item_blk = psb.com.ReadBytes(addr, ITEM_BLOCK_SIZE_RAM);
        var items = ArrayUtil.EnumerateSplit(item_blk.ToArray(), 0xC).Select(z =>
        {
            var retval = new byte[0x10];
            var zSpan = z.AsSpan();
            var rSpan = retval.AsSpan();
            zSpan[..0x5].CopyTo(rSpan);
            zSpan[0x5..0x6].CopyTo(rSpan[0x8..]);
            zSpan[0xA..].CopyTo(rSpan[0xC..]);
            return retval;
        }).ToArray();
        return ArrayUtil.ConcatAll(items);
    }

    /// <summary>
    /// Converts storage representation Item block back to RAM representation and writes to memory (performs field packing/truncation).
    /// 将保存表示的物品区块转换回 RAM 表示并写入内存（执行字段打包/截断）。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance. / PokeSysBotMini 实例。</param>
    /// <param name="data">Input item block data. / 输入的物品区块数据。</param>
    private static void SetItemBlock(PokeSysBotMini psb, byte[] data)
    {
        var ptr = GetItemPointers(psb.Version);
        if (ptr is null)
            return;

        var nx = (ICommunicatorNX)psb.com;
        var addr = nx.GetPointerAddress(ptr);
        if (addr == InjectionUtil.INVALID_PTR)
            throw new Exception("Invalid Pointer string.");

        data = data.AsSpan(0, ITEM_BLOCK_SIZE).ToArray();
        var items = ArrayUtil.EnumerateSplit(data, 0x10).Select(z =>
        {
            var retval = new byte[0xC];
            var zSpan = z.AsSpan();
            var rSpan = retval.AsSpan();
            zSpan[..0x5].CopyTo(rSpan);
            zSpan[0x8..0x9].CopyTo(rSpan[0x5..]);
            zSpan[0xC..0xE].CopyTo(rSpan[0xA..]);
            return retval;
        }).ToArray();
        var payload = ArrayUtil.ConcatAll(items);
        psb.com.WriteBytes(payload, addr);
    }

    /// <summary>
    /// Reads from Underground Item RAM representation and expands to storage representation (expands each 8-byte entry to 12 bytes).
    /// 从地下物品 RAM 表示读取并展开为保存表示（将每个 8 字节条目扩展为 12 字节）。
    /// </summary>
    private static byte[]? GetUGItemBlock(PokeSysBotMini psb)
    {
        var ptr = GetUndergroundPointers(psb.Version);
        if (ptr is null)
            return null;

        var nx = (ICommunicatorNX)psb.com;
        var addr = nx.GetPointerAddress(ptr);
        if (addr == InjectionUtil.INVALID_PTR)
            throw new Exception("Invalid Pointer string.");

        var item_blk = psb.com.ReadBytes(addr, UG_ITEM_BLOCK_SIZE_RAM);

        // 8 byte entries need to be expanded to 12 bytes
        var result = new byte[12 * (item_blk.Length / 8)];
        for (int i = 0, j = 0; i < item_blk.Length; i += 8, j += 12)
        {
            var src = item_blk.Slice(i, 8);
            var dest = result.AsSpan(j, 12);
            src.CopyTo(dest);
        }
        return result;
    }

    /// <summary>
    /// Compresses storage representation Underground Item block back to RAM representation and writes to memory (truncates each entry to 8 bytes).
    /// 将保存表示的地下物品区块压缩回 RAM 表示并写入内存（截断每条为 8 字节）。
    /// </summary>
    private static void SetUGItemBlock(PokeSysBotMini psb, byte[] data)
    {
        var ptr = GetUndergroundPointers(psb.Version);
        if (ptr is null)
            return;

        var nx = (ICommunicatorNX)psb.com;
        var addr = nx.GetPointerAddress(ptr);
        if (addr == InjectionUtil.INVALID_PTR)
            throw new Exception("Invalid Pointer string.");

        data = data.AsSpan(0, UG_ITEM_BLOCK_SIZE).ToArray();
        var items = ArrayUtil.EnumerateSplit(data, 0xC).Select(z => z.AsSpan(0, 0x8).ToArray()).ToArray();
        var payload = ArrayUtil.ConcatAll(items);
        psb.com.WriteBytes(payload, addr);
    }

    /// <summary>
    /// Gets the MyStatus block (calls GetTrainerData directly).
    /// 获取 MyStatus 区块（直接调用 GetTrainerData）。
    /// </summary>
    private static byte[]? GetMyStatusBlock(PokeSysBotMini psb) => GetTrainerData(psb);

    /// <summary>
    /// Writes storage representation MyStatus block back to memory (splits name and RAM fields and writes to corresponding addresses).
    /// 将保存表示的 MyStatus 区块写回到内存（拆分名字与 RAM 字段并写入对应地址）。
    /// </summary>
    private static void SetMyStatusBlock(PokeSysBotMini psb, byte[] data)
    {
        var lv = psb.Version;
        var ptr = GetTrainerPointer(lv);
        if (ptr is null || psb.com is not ICommunicatorNX sb)
            return;

        data = data.AsSpan(0, MYSTATUS_BLOCK_SIZE).ToArray();
        var trainer_name = ptr.ExtendPointer(0x14);
        var trainer_name_addr = sb.GetPointerAddress(trainer_name);
        if (trainer_name_addr == InjectionUtil.INVALID_PTR)
            throw new Exception("Invalid Pointer string.");

        var retval = new byte[MYSTATUS_BLOCK_SIZE_RAM];
        // TID, SID, Money, Male
        data.AsSpan(0x1C, 0x9).CopyTo(retval.AsSpan(0x8));
        // Region Code, Badge Count, TrainerView, ROMCode, GameClear
        data.AsSpan(0x28, 0x5).CopyTo(retval.AsSpan(0x11));
        // BodyType, Fashion ID
        data.AsSpan(0x30, 0x2).CopyTo(retval.AsSpan(0x16));
        // StarterType, DSPlayer, FollowIndex, X, Y, Height, Rotation
        data.AsSpan(0x34).ToArray().CopyTo(retval, 0x18);

        psb.com.WriteBytes(data.AsSpan(0, 0x1A), trainer_name_addr);
        psb.com.WriteBytes(retval.AsSpan(0x8).ToArray(), sb.GetPointerAddress(ptr) + 0x8);
    }

    /// <summary>
    /// Reads parent data and extra fields from daycare-related pointers and assembles into storage representation DAYCARE_BLOCK.
    /// 从托儿所相关指针处读取父母数据与额外字段并组装为保存表示的 DAYCARE_BLOCK。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance. / PokeSysBotMini 实例。</param>
    /// <returns>Returns assembled daycare block byte array or null (if unavailable). / 返回拼装好的托儿所区块字节数组或 null（不可用时）。</returns>
    private static byte[]? GetDaycareBlock(PokeSysBotMini psb)
    {
        var ptr = GetDaycarePointers(psb.Version);
        if (ptr is null)
            return null;

        var nx = (ICommunicatorNX)psb.com;
        var addr = nx.GetPointerAddress(ptr);
        var p1ptr = nx.GetPointerAddress(ptr.ExtendPointer(0x20, 0x20));
        var p2ptr = nx.GetPointerAddress(ptr.ExtendPointer(0x28, 0x20));
        var parent_one = psb.com.ReadBytes(p1ptr, 0x158);
        var parent_two = psb.com.ReadBytes(p2ptr, 0x158);
        var extra = psb.com.ReadBytes(addr + 0x8, 0x18);
        var extra_arr = ArrayUtil.EnumerateSplit(extra.ToArray(), 0x8).ToArray();
        var block = new byte[DAYCARE_BLOCK_SIZE];
        parent_one.CopyTo(block);
        parent_two.CopyTo(block.AsSpan(0x158));
        extra_arr[0].AsSpan(0, 4).CopyTo(block.AsSpan(0x158 * 2));
        extra_arr[1].CopyTo(block, (0x158 * 2) + 0x4);
        extra_arr[2].AsSpan(0, 4).CopyTo(block.AsSpan((0x158 * 2) + 0x4 + 0x8));
        return block;
    }

    /// <summary>
    /// Splits storage representation Daycare block and writes back to memory addresses of parent objects and extra fields.
    /// 将保存表示的托儿所区块拆分并写回到父母对象与额外字段的内存地址。
    /// </summary>
    private static void SetDaycareBlock(PokeSysBotMini psb, byte[] data)
    {
        var ptr = GetDaycarePointers(psb.Version);
        if (ptr is null)
            return;

        var nx = (ICommunicatorNX)psb.com;
        var addr = nx.GetPointerAddress(ptr);
        var parent_one_addr = nx.GetPointerAddress(ptr.ExtendPointer(0x20, 0x20));
        var parent_two_addr = nx.GetPointerAddress(ptr.ExtendPointer(0x28, 0x20));

        data = data.AsSpan(0, DAYCARE_BLOCK_SIZE).ToArray();
        psb.com.WriteBytes(data.AsSpan(0, 0x158), parent_one_addr);
        psb.com.WriteBytes(data.AsSpan(0x158, 0x158), parent_two_addr);

        var payload = new byte[DAYCARE_BLOCK_SIZE_RAM - 0x8];
        data.AsSpan(0x158 * 2, 4).CopyTo(payload.AsSpan());
        data.AsSpan((0x158 * 2) + 0x4, 0x8).CopyTo(payload.AsSpan(0x8));
        data.AsSpan((0x158 * 2) + 0x4 + 0x8, 0x4).CopyTo(payload.AsSpan(0x8 * 2));
        psb.com.WriteBytes(payload, addr + 0x8);
    }

    /// <summary>
    /// Reads the corresponding block from device based on display name and writes data back to corresponding fields in SaveFile (supports built-in and custom blocks).
    /// Returns whether the read was successful, and returns the list of raw byte arrays read via out parameter.
    /// 根据显示名称从设备读取对应块并将数据写回到 SaveFile 的相应字段（支持内置与自定义块）。
    /// 返回是否读取成功，并通过 out 参数返回读取的原始字节数组列表。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance. / PokeSysBotMini 实例。</param>
    /// <param name="sav">Target SaveFile instance. / 目标 SaveFile 实例。</param>
    /// <param name="block">Name of the block (display name or custom type name). / 块的名称（显示名或自定义类型名）。</param>
    /// <param name="read">Output: List of read byte arrays (one array per sub-block). / 输出：已读取的字节数组列表（每个子块一个数组）。</param>
    /// <returns>Returns true on success, otherwise false. / 成功返回 true，否则 false。</returns>
    public override bool ReadBlockFromString(PokeSysBotMini psb, SaveFile sav, string block, out List<byte[]>? read)
    {
        read = null;
        if (!FunctionMap.TryGetValue(block, out (Func<PokeSysBotMini, byte[]?>, Action<PokeSysBotMini, byte[]>) value))
        {
            // Check for custom blocks
            foreach (Type t in types)
            {
                if (t.Name != block)
                    continue;

                var m = t.GetMethod("Getter", BindingFlags.Public | BindingFlags.Static);
                if (m is null)
                    return false;

                var funcout = (byte[]?)m.Invoke(null, [psb]);
                if (funcout is not null)
                    read = [funcout];

                return true;
            }
            return false;
        }
        try
        {
            var data = (sav.GetType().GetProperty(block) ?? throw new Exception("Invalid Block")).GetValue(sav);

            if (data is IDataIndirect sb)
            {
                var getter = value.Item1;
                var funcout = getter.Invoke(psb);
                if (funcout is null)
                    return false;

                funcout.CopyTo(sb.Data);
                read = [funcout];
            }
            else
            {
                return false;
            }
            return true;
        }
        catch (Exception e)
        {
            Debug.WriteLine(e.StackTrace);
            return false;
        }
    }

    /// <summary>
    /// Writes the given byte data back to the specified block (supports built-in mapping and custom ICustomBlock).
    /// 将给定字节数据写回到指定块（支持内置映射与自定义 ICustomBlock）。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance. / PokeSysBotMini 实例。</param>
    /// <param name="block">Target block name. / 目标块名称。</param>
    /// <param name="data">Data span to write. / 要写入的数据切片。</param>
    /// <param name="sb">Target block object (pass object implementing ICustomBlock for custom blocks). / 目标块对象（用于自定义块时传入实现了 ICustomBlock 的实例）。</param>
    public override void WriteBlockFromString(PokeSysBotMini psb, string block, ReadOnlySpan<byte> data, object sb)
    {
        if (!FunctionMap.TryGetValue(block, out (Func<PokeSysBotMini, byte[]?>, Action<PokeSysBotMini, byte[]>) value))
        {
            // Custom Blocks
            ((ICustomBlock)sb).Setter(psb, data);
            return;
        }
        var setter = value.Item2;
        setter.Invoke(psb, [.. data]);
    }
}
