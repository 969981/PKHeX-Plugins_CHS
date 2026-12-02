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

        int? successCount = RunStagedCandidateBatch(sav, "垃圾字节清理", (source, _) => GetTrainerTrashCandidate(source), importSettings: EntityImportSettings.None);
        if (successCount is null)
            return;

        // 刷新显示
        SaveFileEditor.ReloadSlots();

        WinFormsUtil.Alert($"垃圾字节清除完成！\n成功处理了 {successCount} 只宝可梦。");
    }

    /// <summary>
    /// Clears trainer trash bytes for all Pokémon in boxes.
    /// 清除所有盒子中宝可梦的训练家垃圾字节。
    /// </summary>
    internal static PKM? GetTrainerTrashCandidate(PKM source)
    {
        var clone = source.Clone();
        ClearOTTrash(clone, clone.OriginalTrainerName);
        if (clone is IHandlerUpdate)
            ClearHTTrash(clone, clone.HandlingTrainerName);
        clone.RefreshChecksum();
        if (new LegalityAnalysis(source).Valid && !new LegalityAnalysis(clone).Valid)
            return null;
        return clone;
    }
}
