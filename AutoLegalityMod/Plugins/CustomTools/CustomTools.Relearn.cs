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

        int? count = RunStagedCandidateBatch(sav, "重学技能", (source, _) => GetRelearnMoveCandidate(source));
        if (count is null)
            return;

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
        for (int index = 0; index < sav.BoxCount * sav.BoxSlotCount; index++)
        {
            var source = sav.GetBoxSlotAtIndex(index);
            if (source.Species == 0 || sav.IsBoxSlotOverwriteProtected(index))
                continue;
            var candidate = GetRelearnMoveCandidate(source);
            if (candidate is null || sav.IsBoxSlotOverwriteProtected(index))
                continue;
            sav.SetBoxSlotAtIndex(candidate, index);
            count++;
        }
        return count;
    }

    internal static PKM? GetRelearnMoveCandidate(PKM source)
    {
        if (source.Format < 6)
            return null;
        var analysis = new LegalityAnalysis(source);
        if (!analysis.Parsed || analysis.EncounterMatch is EncounterInvalid)
            return null;
        Span<ushort> suggested = stackalloc ushort[4];
        Span<ushort> existing = stackalloc ushort[4];
        suggested.Clear();
        analysis.GetSuggestedRelearnMoves(suggested, analysis.EncounterMatch);
        source.GetRelearnMoves(existing);
        if (suggested.SequenceEqual(existing))
            return null;
        var candidate = source.Clone();
        candidate.SetRelearnMoves(suggested);
        candidate.RefreshChecksum();
        return FinalLegalityValidator.IsAccepted(candidate) ? candidate : null;
    }
}
