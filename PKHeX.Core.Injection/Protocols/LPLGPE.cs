using System;
using System.Collections.Generic;
using static PKHeX.Core.Injection.LiveHeXVersion;

namespace PKHeX.Core.Injection;

/// <summary>
/// Injection protocol implementation for handling LGPE (Let's Go Pikachu/Eevee).
/// Provides specific layout logic for reading/writing boxes and slots, handling slot storage formats with GapSize.
/// 表示用于处理 LGPE (Let's Go Pikachu/Eevee) 的注入协议实现。
/// 提供读取/写入盒子与槽位的特定布局逻辑，处理带有间隙（GapSize）的槽位存储格式。
/// </summary>
public sealed class LPLGPE : InjectionBase
{
    /// <summary>
    /// Collection of supported LiveHeX versions (Read-only span), indicating the game/runtime versions this protocol applies to.
    /// 支持的 LiveHeX 版本列表（只读切片），用于指示该协议可应用的游戏/运行时版本。
    /// </summary>
    public static ReadOnlySpan<LiveHeXVersion> SupportedVersions => [LGPE_v102];

    /// <summary>
    /// Reads all slot data for a box.
    /// 读取一个盒子的所有槽位数据。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance communicating with the Switch. / 与 Switch 进行通信的 PokeSysBotMini 实例。</param>
    /// <param name="box">The box index to read. / 要读取的盒子索引。</param>
    /// <param name="len">Total byte length to read. / 要读取的总字节长度。</param>
    /// <param name="allpkm">List to collect combined data for each slot (output container). / 用于收集每个槽位组合后数据的列表（输出容器）。</param>
    /// <returns>Returns a byte span containing all slot data. / 返回包含所有槽位数据的字节切片（Span&lt;byte&gt;）。</returns>
    public override Span<byte> ReadBox(PokeSysBotMini psb, int box, int len, List<byte[]> allpkm)
    {
        var bytes = psb.com.ReadBytes(psb.GetBoxOffset(box), len);
        if (psb.GapSize == 0)
            return bytes;

        var currofs = 0;
        for (int i = 0; i < psb.SlotCount; i++)
        {
            var StoredLength = psb.SlotSize - 0x1C;
            var stored = bytes.Slice(currofs, StoredLength).ToArray();
            var party = bytes.Slice(currofs + StoredLength + 0x70, 0x1C).ToArray();
            allpkm.Add([.. stored, .. party]);
            currofs += psb.SlotSize + psb.GapSize;
        }
        return ArrayUtil.ConcatAll(allpkm.ToArray());
    }

    /// <summary>
    /// Reads data for a single slot and returns the combined byte span (stored area first, then party area).
    /// 读取单个槽位的数据并返回合并后的字节切片（先存储区再 party 区）。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance communicating with the Switch. / 与 Switch 进行通信的 PokeSysBotMini 实例。</param>
    /// <param name="box">Box index of the slot. / 槽位所属盒子索引。</param>
    /// <param name="slot">Slot index to read. / 要读取的槽位索引。</param>
    /// <returns>Returns the byte span representing the slot content. / 返回表示槽位内容的字节切片（Span&lt;byte&gt;）。</returns>
    public override Span<byte> ReadSlot(PokeSysBotMini psb, int box, int slot)
    {
        var bytes = psb.com.ReadBytes(psb.GetSlotOffset(box, slot), psb.SlotSize + psb.GapSize);
        var StoredLength = psb.SlotSize - 0x1C;
        var stored = bytes[..StoredLength].ToArray();
        var party = bytes.Slice(StoredLength + 0x70, 0x1C).ToArray();
        Span<byte> value = new byte[stored.Length + party.Length];
        stored.CopyTo(value);
        party.CopyTo(value[stored.Length..]);
        return value;
    }

    /// <summary>
    /// Writes single slot data back to the target location, writing storage area and party area separately according to LGPE memory layout.
    /// 将单个槽位的数据写回到目标位置，按 LGPE 的内存布局分别写入存储区与 party 区。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance communicating with the Switch. / 与 Switch 进行通信的 PokeSysBotMini 实例。</param>
    /// <param name="data">Slot data to write (contains stored part and party part). / 要写入的槽位数据（包含 stored 部分与 party 部分）。</param>
    /// <param name="box">Target box index. / 目标盒子索引。</param>
    /// <param name="slot">Target slot index. / 目标槽位索引。</param>
    public override void SendSlot(PokeSysBotMini psb, ReadOnlySpan<byte> data, int box, int slot)
    {
        var slotofs = psb.GetSlotOffset(box, slot);
        var StoredLength = psb.SlotSize - 0x1C;
        psb.com.WriteBytes(data[..StoredLength], slotofs);
        psb.com.WriteBytes(data[StoredLength..], slotofs + (ulong)StoredLength + 0x70);
    }

    /// <summary>
    /// Writes the entire box slot data back to the device. Splits by slot size and calls <see cref="SendSlot"/>.
    /// 将整个盒子的槽位数据写回设备。按槽位大小拆分并调用 <see cref="SendSlot"/>。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance communicating with the Switch. / 与 Switch 进行通信的 PokeSysBotMini 实例。</param>
    /// <param name="boxData">Byte span containing the entire box data, arranged by slot order. / 包含整个盒子数据的字节切片，按槽位顺序排列。</param>
    /// <param name="box">Target box index. / 目标盒子索引。</param>
    public override void SendBox(PokeSysBotMini psb, ReadOnlySpan<byte> boxData, int box)
    {
        int size = psb.SlotSize;
        for (int i = 0; i < psb.SlotCount; i++)
            SendSlot(psb, boxData.Slice(i * size, size), box, i);
    }

    /// <summary>
    /// Helper function to get trainer data. Reads the trainer block from memory offset based on the current version and returns a byte array.
    /// Returns null if offset or size is unavailable.
    /// 获取训练师数据的帮助函数。根据当前版本从内存偏移读取训练师块并返回字节数组。
    /// 若偏移或大小不可用则返回 null。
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
}
