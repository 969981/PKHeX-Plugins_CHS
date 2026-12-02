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

        var operation = BatchOperationRegistry.Get(BatchOperationRegistry.RelearnMoves);
        if (!operation.Supports(sav))
        {
            WinFormsUtil.Alert("当前存档格式不支持重学技能。");
            return;
        }
        int? count = RunStagedCandidateBatch(sav, operation.DisplayName, operation.Bind(sav, new()),
            importSettings: operation.ImportSettings, mutationPolicy: operation.MutationPolicy);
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
        => BoxBatchCore.Run(sav, (source, _) => EntityEditCore.GetRelearnMoveCandidate(source),
            EntityImportSettings.None, BatchMutationPolicy.RelearnOnly).AppliedCount;

    internal static PKM? GetRelearnMoveCandidate(PKM source)
        => EntityEditCore.GetRelearnMoveCandidate(source);
}
