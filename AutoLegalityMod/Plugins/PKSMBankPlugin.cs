using System.IO;
using System.Windows.Forms;
using AutoModPlugins.Properties;
using PKHeX.Core.Enhancements;

namespace AutoModPlugins;

/// <summary>
/// Plugin to facilitate interactions between PKHeX and PKSM Bank.
/// 促进 PKHeX 和 PKSM 银行之间交互的插件。
/// </summary>
public class PKSMBankPlugin : AutoModPlugin
{
    // public override string Name => "PKSM Bank Tools";
    public override string Name => "PKSM银行工具";
    public override int Priority => 2;

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        var ctrl = new ToolStripMenuItem(Name) { Name = "Menu_PKSMBank" };

        // var c1 = new ToolStripMenuItem("Merge PKM into PKSM Bank")
        var c1 = new ToolStripMenuItem("将PKM合并到PKSM银行")
        {
            Image = WinFormsUtil.GetIconForTheme(Resources.upload, Application.IsDarkModeEnabled),
        };
        c1.Click += (_, _) => Import();
        c1.Name = "Menu_CreatePKSMBank";
        // var c2 = new ToolStripMenuItem("Split PKSM Bank into PKM")
        var c2 = new ToolStripMenuItem("将PKSM银行拆分为PKM")
        {
            Image = WinFormsUtil.GetIconForTheme(Resources.mgdbdownload, Application.IsDarkModeEnabled),
        };
        c2.Click += (_, _) => Export();
        c2.Name = "Menu_ExportPKSMBank";

        ctrl.DropDownItems.Add(c1);
        ctrl.DropDownItems.Add(c2);
        modmenu.DropDownItems.Add(ctrl);

        ctrl.Image = WinFormsUtil.GetIconForTheme(Resources.flagbrew, Application.IsDarkModeEnabled);
    }

    /// <summary>
    /// Exports PKSM bank data to a folder.
    /// 将 PKSM 银行数据导出到文件夹。
    /// </summary>
    private static void Export()
    {
        if (!WinFormsUtil.OpenSAVPKMDialog([".bnk"], out var path))
            return;

        var bank = File.ReadAllBytes(path!);
        using var fbd = new FolderBrowserDialog();
        if (fbd.ShowDialog() != DialogResult.OK)
            return;

        var count = PKSMUtil.ExportBank(bank, fbd.SelectedPath, out var previews);
        PKMPreview.ExportCSV(previews, fbd.SelectedPath);
        // WinFormsUtil.Alert("Bank Exported!", $"Dumped {count} Pokémon!");
        WinFormsUtil.Alert("银行已导出！", $"转储了 {count} 只宝可梦！");
    }

    /// <summary>
    /// Imports data from a folder into a PKSM bank.
    /// 将文件夹中的数据导入到 PKSM 银行。
    /// </summary>
    private static void Import()
    {
        using var fbd = new FolderBrowserDialog();
        if (fbd.ShowDialog() != DialogResult.OK)
            return;

        var count = PKSMUtil.CreateBank(fbd.SelectedPath);
        // WinFormsUtil.Alert("Bank Created!", $"Added {count} Pokémon to the bank!");
        WinFormsUtil.Alert("银行已创建！", $"已向银行添加 {count} 只宝可梦！");
    }
}
