using System;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    /// <summary>
    /// Event handler to set "Completionist" status (Max Ribbons, Friendship, Affection, Contest Stats) for all boxes.
    /// 批量设置所有盒子宝可梦为“完美”状态（缎带、亲密度、友好度、华丽大赛属性均拉满或合规）。
    /// </summary>
    private void SetCompletionistStatusBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        bool shiftPressed = (Control.ModifierKeys & Keys.Shift) == Keys.Shift;
        bool useSavedDefaults = ShouldUseSavedRibbonBatchDefaults(AutoModPlugin._settings, shiftPressed);
        string confirmText;
        if (useSavedDefaults)
        {
            var defaults = GetRibbonBatchOptionsFromSettings(AutoModPlugin._settings, sav, forcePrerequisites: true) with
            {
                MaximizeRibbonPrerequisites = true,
            };
            confirmText =
                "是否为所有盒子中的宝可梦批量设置“完美状态”？\n\n" +
                "此操作会固定补齐缎带前置条件：亲密度、友好度、华丽大赛属性，以及第六世代超级锻炼。\n\n" +
                "本次将直接按“插件设置”中的默认策略执行：\n" +
                DescribeRibbonBatchOptions(defaults) +
                "\n\n按住 Shift 再点此菜单，可临时弹出细项设置。";
        }
        else
        {
            confirmText =
                "是否为所有盒子中的宝可梦批量设置“完美状态”？\n\n" +
                "此操作会固定补齐缎带前置条件：亲密度、友好度、华丽大赛属性，以及第六世代超级锻炼。\n\n" +
                "如果当前是《剑 / 盾》存档，接下来还会继续询问是否处理 BattleVersion / 洗技能，以便尽量补齐大师级缎带。";
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo, confirmText);

        if (confirmResult != DialogResult.Yes)
            return;

        var prompted = PromptRibbonBatchOptions(sav, forcePrerequisites: true);
        if (prompted == null)
            return;

        var options = prompted.Value with { MaximizeRibbonPrerequisites = true };

        int count = 0;
        for (int i = 0; i < sav.BoxCount; i++)
        {
            var data = sav.GetBoxData(i);
            bool modified = false;
            for (int j = 0; j < data.Length; j++)
            {
                var pk = data[j];
                if (pk.Species == 0) continue;

                data[j] = ApplyCompletionistStatus(pk, sav, options);
                count++;
                modified = true;
            }
            if (modified)
                sav.SetBoxData(data, i);
        }

        if (count > 0)
        {
            SaveFileEditor.ReloadSlots();
            WinFormsUtil.Alert($"批量设置完成！已处理 {count} 只宝可梦。");
        }
    }

    /// <summary>
    /// Applies completionist status to a single PKM.
    /// 为单只宝可梦应用完美状态。
    /// </summary>
    internal static PKM ApplyCompletionistStatus(PKM source, SaveFile sav, RibbonBatchOptions options) =>
        ApplyRibbonBatchProfile(source, sav, options with { MaximizeRibbonPrerequisites = true });
}
