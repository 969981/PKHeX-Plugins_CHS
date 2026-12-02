using System;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    private void ClearAllBoxPokemonMenu(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(
            MessageBoxButtons.YesNo,
            "是否清空所有盒子中的宝可梦？\n\n提交后无法直接撤销，请确认已备份存档。\n受保护的槽位不会被清空。\n\n随后可选择具体范围，校验和异常个体也会保留。");
        if (confirmResult != DialogResult.Yes)
            return;

        int? cleared = RunStagedCandidateBatch(sav, "清空盒子", (_, context) => GetClearSlotCandidate(context),
            importSettings: EntityImportSettings.None);
        if (cleared is null)
            return;
        SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"盒子清空完成！\n已清空 {cleared} 只宝可梦。\n受保护的槽位未修改。");
    }

    internal static PKM GetClearSlotCandidate(SaveFile sav)
    {
        var blank = EntityBlank.GetBlank(sav);
        blank.RefreshChecksum();
        return blank;
    }

    // Retain the non-UI helper for existing callers and tests.
    internal static int ClearAllBoxPokemon(SaveFile sav)
    {
        var plan = PrepareCandidateBatch(sav.Clone(), (_, context) => GetClearSlotCandidate(context),
            System.Threading.CancellationToken.None, importSettings: EntityImportSettings.None);
        return TryCommitOTBatch(sav, plan) ? plan.Changes.Count : 0;
    }

    private void SetMinimumLegalLevelBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(
            MessageBoxButtons.YesNo,
            "是否将所有盒子中宝可梦的当前等级设置为最低合法等级？\n\n每只宝可梦会逐级验证合法性，其他属性保持不变。\n无法在保持其他属性合法的前提下降级的宝可梦将跳过。\n\n注意：这不是只处理当前盒子，而是处理所有盒子。");
        if (confirmResult != DialogResult.Yes)
            return;

        int? changed = RunStagedCandidateBatch(sav, "最低合法等级", (source, _) => GetMinimumLevelCandidate(source));
        if (changed is null)
            return;
        SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"最低合法等级设置完成！\n成功调整 {changed} 只宝可梦。\n无法安全调整的宝可梦已跳过。");
    }

    internal static int SetMinimumLegalLevelForBoxes(SaveFile sav)
    {
        var plan = PrepareCandidateBatch(sav.Clone(), (source, _) => GetMinimumLevelCandidate(source),
            System.Threading.CancellationToken.None);
        return TryCommitOTBatch(sav, plan) ? plan.Changes.Count : 0;
    }

    internal static PKM? GetMinimumLevelCandidate(PKM source)
    {
        var candidate = source.Clone();
        var isLegal = new LegalityAnalysis(candidate).Valid;
        if (!EncounterSuggestion.IterateMinimumCurrentLevel(candidate, isLegal) ||
            !new LegalityAnalysis(candidate).Valid ||
            candidate.CurrentLevel == source.CurrentLevel)
            return null;
        candidate.RefreshChecksum();
        return candidate;
    }
}
