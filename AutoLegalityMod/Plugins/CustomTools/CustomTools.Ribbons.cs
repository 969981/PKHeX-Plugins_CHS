using System;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    /// <summary>
    /// Event handler to apply all legal ribbons to all boxes.
    /// 为所有盒子中的宝可梦批量添加所有合规缎带的事件处理程序。
    /// </summary>
    private void SetAllRibbonsBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否为所有盒子中的宝可梦批量添加所有合规的缎带和标记？\n\n" +
            "此操作将会：\n" +
            "1. 自动识别并添加该宝可梦在当前存档下所有合法的缎带\n" +
            "2. 对于第 8/9 世代，还会尝试分配一个随机的合法标记 (Mark)\n" +
            "3. 接下来会按需询问是否补齐缎带前置条件，以及在剑盾存档中是否处理 BattleVersion / 洗技能");

        if (confirmResult != DialogResult.Yes)
            return;

        var options = PromptRibbonBatchOptions(sav, forcePrerequisites: false);
        if (options == null)
            return;

        int count = 0;
        for (int i = 0; i < sav.BoxCount; i++)
        {
            var data = sav.GetBoxData(i);
            bool modified = false;
            for (int j = 0; j < data.Length; j++)
            {
                var pk = data[j];
                if (pk.Species == 0) continue;

                data[j] = ApplyRibbonBatchProfile(pk, sav, options.Value);
                count++;
                modified = true;
            }
            if (modified)
                sav.SetBoxData(data, i);
        }

        if (count > 0)
        {
            SaveFileEditor.ReloadSlots();
            WinFormsUtil.Alert($"批量缎带添加完成！\n处理了 {count} 只宝可梦。");
        }
        else
        {
            WinFormsUtil.Alert("没有宝可梦被处理。");
        }
    }
}
