using AutoModPlugins.Properties;
using PKHeX.Core.AutoMod;
using PKHeX.Core;
using System;
using System.Linq;
using System.Windows.Forms;

namespace AutoModPlugins;

public class TransferLivingDex : AutoModPlugin
{
    // public override string Name => "Transfer Living Dex";
    public override string Name => "传输活体图鉴";

    public override int Priority => 1;

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        var ctrl = new ToolStripMenuItem(Name) { Image = Resources.livingdex };
        ctrl.Click += GenTLivingDex;
        ctrl.Name = "Menu_TransferDex";
        modmenu.DropDownItems.Add(ctrl);
    }

    private void GenTLivingDex(object? sender, EventArgs e)
    {
        // var prompt = WinFormsUtil.Prompt(MessageBoxButtons.YesNo, $"Generate a Transfer Dex for {_settings.TransferVersion}?");
        var prompt = WinFormsUtil.Prompt(MessageBoxButtons.YesNo, $"为{_settings.TransferVersion}生成传输图鉴？");
        if (prompt != DialogResult.Yes)
        {
            return;
        }

        var sav = SaveFileEditor.SAV;
        Span<PKM> pkms = sav.GenerateTransferLivingDex().ToArray();
        Span<PKM> bd = sav.BoxData.ToArray();
        if (pkms.Length > bd.Length)
        {
            pkms = pkms[..bd.Length];
        }

        pkms.CopyTo(bd);
        sav.BoxData = bd.ToArray();
        SaveFileEditor.ReloadSlots();

        // System.Diagnostics.Debug.WriteLine($"Generated Living Dex with {pkms.Length} entries.");
        System.Diagnostics.Debug.WriteLine($"生成了包含{pkms.Length}个条目的活体图鉴。");
    }
}
