using System;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

public partial class CustomTools
{
    /// <summary>
    /// Event handler to legalize all boxes.
    /// 批量合法化所有盒子的事件处理程序。
    /// </summary>
    private void LegalizeAllBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否尝试合法化所有盒子中的非法宝可梦？\n\n" +
            "此操作将会：\n" +
            "1. 跳过已经合法的宝可梦\n" +
            "2. 尝试生成非法宝可梦的合法版本\n" +
            "3. 如果合法化失败，保持原样\n" +
            "4. 如果合法化成功，替换原始宝可梦");

        if (confirmResult != DialogResult.Yes)
            return;

        int? count = RunStagedCandidateBatch(sav, "一键合法", (source, context) =>
            LegalityCore.GetLegalizationCandidate(source, context));
        if (count is null)
            return;

        if (count <= 0)
        {
            WinFormsUtil.Alert("没有宝可梦被合法化。\n可能是所有宝可梦原本就是合法的，或者无法为非法宝可梦生成合法数据。");
        }
        else
        {
            SaveFileEditor.ReloadSlots();
            WinFormsUtil.Alert($"批量合法化完成！\n成功合法化了 {count} 只宝可梦。");
        }
    }
}
