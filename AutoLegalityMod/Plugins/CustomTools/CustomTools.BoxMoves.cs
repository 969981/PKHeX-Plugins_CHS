using System;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    private void SetRecommendedMovesBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(
            MessageBoxButtons.YesNo,
            "是否为所有盒子中的宝可梦一键设置推荐技能？\n\n将依据每只宝可梦的合法遭遇和当前等级生成推荐的当前技能。\n此操作会覆盖当前技能，但不会修改重学技能。\n无法生成合法推荐技能的宝可梦将跳过。\n\n注意：这不是只处理当前盒子，而是处理所有盒子。");
        if (confirmResult != DialogResult.Yes)
            return;

        int? changed = RunStagedCandidateBatch(sav, "推荐技能", (source, _) => GetRecommendedMoveCandidate(source),
            importSettings: EntityImportSettings.None, mutationPolicy: BatchMutationPolicy.MovesOnly);
        if (changed is null)
            return;
        if (changed > 0)
        {
            SaveFileEditor.ReloadSlots();
            WinFormsUtil.Alert($"推荐技能设置完成！\n成功调整 {changed} 只宝可梦。\n无法安全调整的宝可梦已跳过。");
        }
        else
        {
            WinFormsUtil.Alert("没有宝可梦被调整（可能是当前技能已经是推荐技能，或无法生成合法推荐技能）。");
        }
    }

    internal static int SetRecommendedMovesForBoxes(SaveFile sav)
        => BoxBatchCore.Run(sav, (source, _) => EntityEditCore.GetRecommendedMoveCandidate(source),
            EntityImportSettings.None, BatchMutationPolicy.MovesOnly).AppliedCount;

    internal static PKM? GetRecommendedMoveCandidate(PKM source)
        => EntityEditCore.GetRecommendedMoveCandidate(source);
}
