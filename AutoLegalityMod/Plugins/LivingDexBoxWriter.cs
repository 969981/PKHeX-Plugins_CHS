using System.Collections.Generic;
using PKHeX.Core;

namespace AutoModPlugins;

/// <summary>
/// Streams generated Living Dex entries into the destination save file.
/// 将活图鉴生成结果流式写入目标存档。
/// </summary>
internal sealed class LivingDexBoxWriter
{
    private readonly SaveFile _save;
    private readonly bool _overwrite;

    public LivingDexBoxWriter(SaveFile save, bool overwrite)
    {
        _save = save;
        _overwrite = overwrite;
    }

    public int NextSlot { get; private set; }
    public int WrittenCount { get; private set; }
    public List<PKM> Extra { get; } = [];

    /// <summary>
    /// Writes one generated entry immediately, or records it as extra when storage is full.
    /// 立即写入一个生成结果；存储已满时记录到 extra。
    /// </summary>
    public void Add(PKM pk)
    {
        while (NextSlot < _save.SlotCount)
        {
            if (!CanWriteAt(NextSlot))
            {
                NextSlot++;
                continue;
            }

            _save.SetBoxSlotAtIndex(pk, NextSlot++);
            WrittenCount++;
            return;
        }

        Extra.Add(pk);
    }

    private bool CanWriteAt(int slot)
    {
        if (_save.IsBoxSlotOverwriteProtected(slot))
            return false;

        return _overwrite || _save.NextOpenBoxSlot(slot - 1) == slot;
    }
}
