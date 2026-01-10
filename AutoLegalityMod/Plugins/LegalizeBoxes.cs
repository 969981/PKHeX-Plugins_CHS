using System;
using System.Diagnostics;
using System.Windows.Forms;
using AutoModPlugins.Properties;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

/// <summary>
/// Plugin to legalize Pokémon in boxes.
/// 合法化盒子中宝可梦的插件。
/// </summary>
public class LegalizeBoxes : AutoModPlugin
{
    // public override string Name => "Legalize Active Pokemon";
    public override string Name => "合法化当前宝可梦";
    public override int Priority => 1;

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        var ctrl = new ToolStripMenuItem(Name) { Image = Resources.legalizeboxes };
        ctrl.Click += Legalize;
        ctrl.Name = "Menu_LeaglizeBoxes";
        modmenu.DropDownItems.Add(ctrl);
    }

    /// <summary>
    /// Event handler to legalize Pokémon. Supports modifying current box or all boxes based on modifier keys.
    /// 合法化宝可梦的事件处理程序。支持根据修饰键修改当前盒子或所有盒子。
    /// </summary>
    /// <param name="sender">Event sender. / 事件发送者。</param>
    /// <param name="e">Event arguments. / 事件参数。</param>
    private void Legalize(object? sender, EventArgs e)
    {
        try
        {
            var box = (Control.ModifierKeys & Keys.Control) == Keys.Control;
            if (!box)
            {
                LegalizeActive();
                return;
            }

            var all = (Control.ModifierKeys & Keys.Shift) == Keys.Shift;
            if (!all)
            {
                LegalizeCurrent();
            }
            else
            {
                LegalizeAllBoxes();
            }
        }
        catch (MissingMethodException)
        {
            // var errorstr = "The PKHeX-Plugins version does not match the PKHeX version.\nRefer to the Wiki for how to fix this error.\n\n"
            //                + $"The current ALM Version is {ALMVersion.Versions.AlmVersionCurrent}\n"
            //                + $"The current PKHeX Version is {ALMVersion.Versions.CoreVersionCurrent}";
            var errorstr = "PKHeX版本与PKHeX-Plugins版本不匹配。\n请参考Wiki以了解如何解决此错误。\n\n"
                           + $"当前ALM版本为 {ALMVersion.Versions.AlmVersionCurrent}\n"
                           + $"当前PKHeX版本为 {ALMVersion.Versions.CoreVersionCurrent}";

            var error = WinFormsUtil.ALMErrorBasic(errorstr);
            error.ShowDialog();

            var res = error.DialogResult;
            if (res == DialogResult.Retry)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "https://github.com/santacrab2/PKHeX-Plugins/wiki/Installing-PKHeX-Plugins",
                    UseShellExecute = true,
                });
            }
        }
    }

    private void LegalizeCurrent()
    {
        var sav = SaveFileEditor.SAV;
        var count = sav.LegalizeBox(sav.CurrentBox);
        if (count <= 0) // failed to modify anything, let the user know.
        {
            // WinFormsUtil.Alert("Unable to legalize any of the Pokémon in the Current Box");
            WinFormsUtil.Alert("无法合法化当前盒子中的任何宝可梦");
            return;
        }

        SaveFileEditor.ReloadSlots();
        // WinFormsUtil.Alert($"Legalized {count} Pokémon in Current Box!");
        WinFormsUtil.Alert($"已合法化当前盒子中的 {count} 只宝可梦！");
    }

    private void LegalizeAllBoxes()
    {
        var sav = SaveFileEditor.SAV;
        var count = sav.LegalizeBoxes();
        if (count <= 0) // failed to modify anything, let the user know.
        {
            // WinFormsUtil.Alert("Unable to legalize any of the Pokémon in All Boxes");
            WinFormsUtil.Alert("无法合法化所有盒子中的任何宝可梦");
            return;
        }

        SaveFileEditor.ReloadSlots();
        // WinFormsUtil.Alert($"Legalized {count} Pokémon across all boxes!");
        WinFormsUtil.Alert($"已合法化所有盒子中的 {count} 只宝可梦！");
    }

    private void LegalizeActive()
    {
        var pk = PKMEditor.PreparePKM();
        var la = new LegalityAnalysis(pk);
        if (la.Valid)
        {
            return; // already valid, don't modify it
        }

        var sav = SaveFileEditor.SAV;
        var result = sav.Legalize(pk, la);

        // let's double check

        la = new LegalityAnalysis(result);
        if (!la.Valid)
        {
            // const string errorstr = "Unable to make the Active Pokemon legal!\n\n"
            //                         + "No legal Pokémon matches the provided traits.\n\n"
            //                         + "Visit the Wiki to learn how to import Showdown Sets.";
            const string errorstr = "无法使当前宝可梦合法！\n\n"
                                    + "没有合法的宝可梦与提供的特征相匹配。\n\n"
                                    + "访问Wiki以了解如何导入Showdown套装。";

            var error = WinFormsUtil.ALMErrorBasic(errorstr);
            error.ShowDialog();

            var res = error.DialogResult;
            if (res == DialogResult.Retry)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "https://github.com/santacrab2/PKHeX-Plugins/wiki/Getting-Started-with-Auto-Legality-Mod",
                    UseShellExecute = true,
                });
            }
            return;
        }

        PKMEditor.PopulateFields(result);
        // WinFormsUtil.Alert("Legalized Active Pokemon!");
        WinFormsUtil.Alert("已合法化当前宝可梦！");
    }
}
