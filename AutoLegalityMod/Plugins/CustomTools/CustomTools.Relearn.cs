using System;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

public partial class CustomTools
{
    /// <summary>
    /// Event handler to set four legal relearn moves to all boxes.
    /// 为所有盒子中的宝可梦批量设置四个合规重学技能的事件处理程序。
    /// </summary>
    private void SetAllRelearnMovesBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否为所有盒子中的宝可梦批量设置四个合规的重学技能（遗传招式）？\n\n" +
            "此操作将会：\n" +
            "1. 自动寻找匹配该宝可梦的合法遭遇\n" +
            "2. 基于合法性建议填充四个重学技能位\n" +
            "3. 如果找不到匹配的遭遇，则跳过该宝可梦");

        if (confirmResult != DialogResult.Yes)
            return;

        int count = SetAllRelearnMovesForBoxes(sav);

        if (count > 0)
        {
            SaveFileEditor.ReloadSlots();
            WinFormsUtil.Alert($"批量重学技能设置完成！\n处理了 {count} 只宝可梦。");
        }
        else
        {
            WinFormsUtil.Alert("没有宝可梦被处理（可能是因为无法匹配到合法遭遇）。");
        }
    }
    internal static int SetAllRelearnMovesForBoxes(SaveFile sav)
    {
        int count = 0;
        Span<ushort> suggested = stackalloc ushort[4];
        Span<ushort> existing = stackalloc ushort[4];
        for (int box = 0; box < sav.BoxCount; box++)
        {
            var data = sav.GetBoxData(box);
            for (int slot = 0; slot < data.Length; slot++)
            {
                int index = box * sav.BoxSlotCount + slot;
                var pk = data[slot];
                if (pk.Species == 0 || pk.Format < 6 || sav.IsBoxSlotOverwriteProtected(index))
                    continue;

                var analysis = new LegalityAnalysis(pk);
                if (!analysis.Parsed || analysis.EncounterMatch is EncounterInvalid)
                    continue;
                suggested.Clear();
                analysis.GetSuggestedRelearnMoves(suggested, analysis.EncounterMatch);
                pk.GetRelearnMoves(existing);
                if (suggested.SequenceEqual(existing))
                    continue;

                var candidate = pk.Clone();
                candidate.SetRelearnMoves(suggested);
                candidate.RefreshChecksum();
                if (!FinalLegalityValidator.IsAccepted(candidate) || sav.IsBoxSlotOverwriteProtected(index))
                    continue;
                sav.SetBoxSlotAtIndex(candidate, box, slot);
                count++;
            }
        }
        return count;
    }
}
