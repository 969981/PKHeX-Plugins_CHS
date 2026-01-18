using System;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

public partial class CustomTools
{
    /// <summary>
    /// Event handler to clear trainer trash bytes for all Pokémon in boxes.
    /// 清除箱子中所有宝可梦训练家垃圾字节的事件处理程序。
    /// </summary>
    private void ClearAllTrainerTrash(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否清除所有盒子中宝可梦的训练家垃圾字节？\n\n" +
            "此操作将会清除OT和HT的垃圾数据。");

        if (confirmResult != DialogResult.Yes)
            return;

        int successCount = ClearAllTrainerTrashBytes(sav);

        // 刷新显示
        SaveFileEditor.ReloadSlots();

        WinFormsUtil.Alert($"垃圾字节清除完成！\n成功处理了 {successCount} 只宝可梦。");
    }

    /// <summary>
    /// Clears trainer trash bytes for all Pokémon in boxes.
    /// 清除所有盒子中宝可梦的训练家垃圾字节。
    /// </summary>
    private static int ClearAllTrainerTrashBytes(SaveFile sav)
    {
        int successCount = 0;

        for (int box = 0; box < sav.BoxCount; box++)
        {
            for (int slot = 0; slot < sav.BoxSlotCount; slot++)
            {
                var pk = sav.GetBoxSlotAtIndex(box, slot);
                if (pk.Species == 0 || !pk.ChecksumValid)
                    continue;

                var clone = pk.Clone();

                ClearOTTrash(clone, clone.OriginalTrainerName);

                if (clone is IHandlerUpdate)
                {
                    var t = clone.GetType();
                    var propName = t.GetProperty("HandlerName");
                    if (propName != null && propName.CanRead)
                    {
                        var htName = propName.GetValue(clone) as string ?? string.Empty;
                        ClearHTTrash(clone, htName);
                    }
                }

                clone.RefreshChecksum();

                sav.SetBoxSlotAtIndex(clone, box, slot);
                successCount++;
            }
        }

        return successCount;
    }
}
