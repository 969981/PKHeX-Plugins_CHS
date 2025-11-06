using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using static PKHeX.Core.Injection.LiveHeXVersion;

namespace PKHeX.Core.Injection;

/// <summary>
/// 基于通用注入基类的简单协议实现，负责处理 LiveHeX/Rigel2 风格的内存块读取与写入。
/// 提供支持版本列表、SCBlock 映射以及常见的盒子/槽位读写操作。
/// </summary>
public sealed class LPBasic : InjectionBase
{
    /// <summary>
    /// 此协议支持的 LiveHeX 版本集合（只读切片）。
    /// </summary>
    public static ReadOnlySpan<LiveHeXVersion> SupportedVersions =>
    [
        SWSH_v132, SWSH_v121, SWSH_v111,
        LGPE_v102,
        ORAS_v140,
        XY_v150,
        US_v120,
        UM_v120,
        SM_v120,
    ];

    /// <summary>
    /// 辅助构造函数：创建并填充一个 <see cref="BlockData"/> 实例。
    /// </summary>
    /// <param name="offset">内存偏移地址（绝对地址）。</param>
    /// <param name="key">SCBlock 的键值（用于与存档块匹配）。</param>
    /// <param name="name">内部名称标识（例如 "MyStatus"）。</param>
    /// <param name="display">显示名称或描述（例如 "Trainer Data"）。</param>
    /// <returns>构造好的 <see cref="BlockData"/> 实例。</returns>
    private static BlockData Get(uint offset, uint key, string name, string display) => new()
    {
        Name = name,
        Display = display,
        SCBKey = key,
        Offset = offset,
    };
    
    /// <summary>
    /// 针对 Rigel2 内存布局预定义的一组块描述（包含偏移与 SCBlock 键）。
    /// </summary>
    public static readonly BlockData[] Blocks_Rigel2 =
    [
        Get(0x45068F18, 0xF25C070E, "MyStatus", "Trainer Data"),
        Get(0x45067A98, 0x1177C2C4, "KItem", "Items"),
        Get(0x45072DF0, 0x1B882B09, "Misc", "Miscellaneous"),
        Get(0x45127098, 0x874DA6FA, "TrainerCard", "Trainer Card"),
        Get(0x450748E8, 0xD224F9AC, "Fashion", "Fashion"),
        Get(0x450C8A70, 0x9033eb7b, "Raid", "Raid"),
        Get(0x450C94D8, 0x158DA896, "RaidArmor", "RaidArmor"),
        Get(0x450C9F40, 0x148DA703, "RaidCrown", "RaidCrown"),
        Get(0x45069120, 0x4716C404, "KZukan", "Pokedex Base"),
        Get(0x45069120, 0x3F936BA9, "KZukanR1", "Pokedex Armor"),
        Get(0x45069120, 0x3C9366F0, "KZukanR2", "Pokedex Crown"),
    ];

    // LiveHexVersion -> Blockname -> List of <SCBlock Keys, OffsetValues>
    /// <summary>
    /// 将 LiveHeX 版本映射到对应的 <see cref="BlockData"/> 数组（表示特定版本的 SCBlocks 布局）。
    /// 键为运行时 LiveHeX 版本，值为该版本支持的块描述列表。
    /// </summary>
    public static readonly Dictionary<LiveHeXVersion, BlockData[]> SCBlocks = new()
    {
        { SWSH_v132, Blocks_Rigel2 },
    };
    
    /// <summary>
    /// 指示某些特殊块在 UI 中对应的打开动作字符串（用于触发客户端的打开行为）。
    /// Key = 显示名, Value = 对应的按钮/操作名称。
    /// </summary>
    public override Dictionary<string, string> SpecialBlocks { get; } = new()
    {
        { "Items", "B_OpenItemPouch_Click" },
        { "Raid", "B_OpenRaids_Click" },
        { "RaidArmor", "B_OpenRaids_Click" },
        { "RaidCrown", "B_OpenRaids_Click" },
        { "Pokedex Base", "B_OpenPokedex_Click" },
        { "Pokedex Armor", "B_OpenPokedex_Click" },
        { "Pokedex Crown", "B_OpenPokedex_Click" },
    };

    /// <summary>
    /// 读取指定盒子的数据并返回连续的字节切片。
    /// 若存在 GapSize（槽间间隔），会按槽大小与间隔分割并将每槽数据收集到 allpkm，然后合并返回。
    /// </summary>
    /// <param name="psb">目标的 <see cref="PokeSysBotMini"/> 实例，用于与设备/进程通信。</param>
    /// <param name="box">要读取的盒子索引。</param>
    /// <param name="len">要读取的字节长度（通常为整盒字节长度）。</param>
    /// <param name="allpkm">用于收集每个槽的原始字节数组的列表（输出参数，内含每槽的独立数据）。</param>
    /// <returns>包含盒子内所有槽连续数据的 <see cref="Span{Byte}"/>。</returns>
    public override Span<byte> ReadBox(PokeSysBotMini psb, int box, int len, List<byte[]> allpkm)
    {
        var bytes = psb.com.ReadBytes(psb.GetBoxOffset(box), len);
        if (psb.GapSize == 0)
            return bytes.ToArray();

        var currofs = 0;
        for (int i = 0; i < psb.SlotCount; i++)
        {
            var stored = bytes.Slice(currofs, psb.SlotSize);
            allpkm.Add(stored.ToArray());
            currofs += psb.SlotSize + psb.GapSize;
        }

        return ArrayUtil.ConcatAll(allpkm.ToArray());
    }

    /// <summary>
    /// 读取指定盒子与槽位的原始字节（包含可能的 GapSize）。
    /// </summary>
    /// <param name="psb">目标通信封装。</param>
    /// <param name="box">盒子索引。</param>
    /// <param name="slot">槽位索引。</param>
    /// <returns>包含槽位原始数据与间隔的字节切片。</returns>
    public override Span<byte> ReadSlot(PokeSysBotMini psb, int box, int slot) => psb.com.ReadBytes(psb.GetSlotOffset(box, slot), psb.SlotSize + psb.GapSize);
    
    /// <summary>
    /// 将指定槽的数据写回到目标进程/设备。
    /// </summary>
    /// <param name="psb">目标通信封装。</param>
    /// <param name="data">要写入的槽数据（只读切片）。</param>
    /// <param name="box">盒子索引。</param>
    /// <param name="slot">槽位索引。</param>
    public override void SendSlot(PokeSysBotMini psb, ReadOnlySpan<byte> data, int box, int slot) => psb.com.WriteBytes(data, psb.GetSlotOffset(box, slot));

    /// <summary>
    /// 将整个盒子的每个槽按顺序写入目标。
    /// </summary>
    /// <param name="psb">目标通信封装。</param>
    /// <param name="boxData">包含整盒连续槽数据（不含 Gap）</param>
    /// <param name="box">盒子索引。</param>
    public override void SendBox(PokeSysBotMini psb, ReadOnlySpan<byte> boxData, int box)
    {
        var size = psb.SlotSize;
        for (int i = 0; i < psb.SlotCount; i++)
            SendSlot(psb, boxData.Slice(i * size, size), box, i);
    }

    /// <summary>
    /// 从 RAM 中读取训练师块的静态方法（若偏移或大小不可用则返回 null）。
    /// </summary>
    public static readonly Func<PokeSysBotMini, byte[]?> GetTrainerData = psb =>
    {
        var lv = psb.Version;
        var ofs = RamOffsets.GetTrainerBlockOffset(lv);
        var size = RamOffsets.GetTrainerBlockSize(lv);
        if (size <= 0 || ofs == 0)
            return null;

        var data = psb.com.ReadBytes(ofs, size);
        return data.ToArray();
    };

    // Reflection method
    /// <summary>
    /// 通过块显示名从运行时读取对应的 SCBlock 数据（反射获取 SaveFile 的 Blocks 并写入）。
    /// 该方法尝试读取 SCBlocks 映射中与指定显示名匹配的所有块到保存对象，并将读取的数据返回到 out 参数中。
    /// </summary>
    /// <param name="psb">目标 <see cref="PokeSysBotMini"/> 实例。</param>
    /// <param name="sav">目标 <see cref="SaveFile"/> 实例，方法会通过反射访问其 Blocks 属性。</param>
    /// <param name="block">要读取的块的显示名称（Display 字段）。</param>
    /// <param name="read">输出参数，包含逐块读取到的原始字节数组列表（或 null）。</param>
    /// <returns>若成功读取并写入到 <paramref name="sav"/> 返回 true，否则返回 false。</returns>
    public override bool ReadBlockFromString(PokeSysBotMini psb, SaveFile sav, string block, out List<byte[]>? read)
    {
        read = null;
        try
        {
            var offsets = SCBlocks[psb.Version].Where(z => z.Display == block);
            var props = sav.GetType().GetProperty("Blocks") ?? throw new Exception("Blocks don't exist");
            var allblocks = props.GetValue(sav);
            if (allblocks is not SCBlockAccessor scba)
                return false;

            foreach (var sub in offsets)
            {
                var scbkey = sub.SCBKey;
                var offset = sub.Offset;
                var scb = scba.GetBlock(scbkey);
                var ram = psb.com.ReadBytes(offset, scb.Data.Length);
                ram.CopyTo(scb.Data);
                if (read == null)
                {
                    read = [ram.ToArray()];
                }
                else
                {
                    read.Add(ram.ToArray());
                }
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
    /// 将保存文件中指定显示名的 SCBlock 数据写回到目标的内存偏移位置（通过 SCBlocks 映射查找偏移）。
    /// </summary>
    /// <param name="psb">目标 <see cref="PokeSysBotMini"/> 实例。</param>
    /// <param name="block">要写入的块的显示名称（Display 字段）。</param>
    /// <param name="sav">包含块数据的 <see cref="SaveFile"/> 实例（Blocks 将被反射访问）。</param>
    public override void WriteBlocksFromSAV(PokeSysBotMini psb, string block, SaveFile sav)
    {
        var props = sav.GetType().GetProperty("Blocks") ?? throw new Exception("Blocks don't exist");
        var allblocks = props.GetValue(sav);
        if (allblocks is not SCBlockAccessor scba)
            return;

        var offsets = SCBlocks[psb.Version].Where(z => z.Display == block);
        foreach (var sub in offsets)
        {
            var scbkey = sub.SCBKey;
            var offset = sub.Offset;
            var scb = scba.GetBlock(scbkey);
            psb.com.WriteBytes(scb.Data, offset);
        }
    }
}
