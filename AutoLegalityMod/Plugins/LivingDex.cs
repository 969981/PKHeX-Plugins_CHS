using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AutoModPlugins.Properties;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using System.Collections.Generic;
using Microsoft.VisualBasic.Devices;
using System.Threading.Tasks;
using AutoModPlugins.GUI;

namespace AutoModPlugins;

/// <summary>
/// Plugin to generate a Living Dex.
/// 生成活体图鉴的插件。
/// </summary>
public class LivingDex : AutoModPlugin
{
    // public override string Name => "Generate Living Dex";
    public override string Name => "生成活体图鉴";
    public override int Priority => 1;

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        var ctrl = new ToolStripMenuItem(Name)
        {
            Image = Resources.livingdex,
            ShortcutKeys = Keys.Alt | Keys.E,
        };
        ctrl.Click += GenLivingDex;
        ctrl.Name = "Menu_LivingDex";
        modmenu.DropDownItems.Add(ctrl);
    }

    /// <summary>
    /// Event handler to generate the Living Dex.
    /// 生成活体图鉴的事件处理程序。
    /// </summary>
    /// <param name="sender">Event sender. / 事件发送者。</param>
    /// <param name="e">Event arguments. / 事件参数。</param>
    private async void GenLivingDex(object? sender, EventArgs e)
    {
        // var prompt = WinFormsUtil.Prompt(MessageBoxButtons.YesNo, "Generate a Living Dex?");
        var prompt = WinFormsUtil.Prompt(MessageBoxButtons.YesNo, "生成活体图鉴？\n(按住Alt键以生成蛋图鉴)");
        if (prompt != DialogResult.Yes)
            return;
        bool egg = new Keyboard().AltKeyDown;
        var sav = SaveFileEditor.SAV;
        var t = new ALMStatusBar("Living Dex", sav.MaxSpeciesID)
        {
            Count = ModLogic.TrackingCount
        };
        t.Show();

        // After showing the form, start a polling loop
        _ = Task.Run(() => PollingLoop(t));

        var dex = await Task.Run(() => egg ? sav.GenerateLivingEggDex(sav.Personal) : sav.GenerateLivingDex(sav.Personal));
        var dexList = dex.ToList();
        List<PKM> extra = [];
        t.Close();
        
        // Check if no eggs were generated
        if (dexList.Count == 0)
        {
            WinFormsUtil.Alert(egg ? "蛋图鉴生成失败，没有生成任何蛋！" : "活体图鉴生成失败，没有生成任何宝可梦！",
                "请检查存档版本是否支持生成。");
            return;
        }
        
        int generated = IngestToBoxes(sav, dexList, extra);
        System.Diagnostics.Debug.WriteLine($"Generated Living Dex with {generated} entries.");
        WinFormsUtil.Alert($"生成完成！共生成 {generated} 只{(egg ? "蛋" : "宝可梦")}。",
            extra.Count > 0 ? $"多余: {extra.Count} 只无法放入盒子" : "");
        SaveFileEditor.ReloadSlots();
        if (extra.Count == 0)
            return;

        // prompt = WinFormsUtil.Prompt(MessageBoxButtons.YesNo, "This Living Dex does not fit in all boxes. Save the extra to a folder?");
        prompt = WinFormsUtil.Prompt(MessageBoxButtons.YesNo, $"此活体图鉴无法放入所有盒子。将多余的部分保存到文件夹？\n(共有{extra.Count}个宝可梦)");
        if (prompt != DialogResult.Yes)
            return;

        using var ofd = new FolderBrowserDialog();
        if (ofd.ShowDialog() != DialogResult.OK)
            return;

        foreach (var f in extra)
            await File.WriteAllBytesAsync($"{ofd.SelectedPath}/{f.FileName}", f.DecryptedPartyData);
    }

    private static void PollingLoop(ALMStatusBar t)
    {
        int lastCount = -1;
        while (!t.IsDisposed)
        {
            if (ModLogic.TrackingCount != lastCount)
            {
                lastCount = ModLogic.TrackingCount;
                t.Count = lastCount;
            }
        }
    }
    private static int IngestToBoxes(SaveFile sav, IEnumerable<PKM> list, IList<PKM> extra, int slot = 0)
    {
        int generated = 0;
        foreach (var pk in list)
        {
            generated++;
            if (TryAdd(sav, extra, pk, ref slot))
                continue;
            do
            {
                slot++;
            }
            while (!TryAdd(sav, extra, pk, ref slot));
        }
        return generated;
    }

    private static bool TryAdd(SaveFile sav, IList<PKM> extra, PKM pk, ref int slot)
    {
        if (slot >= sav.SlotCount)
        {
            extra.Add(pk);
            return true;
        }
        if (!sav.IsBoxSlotOverwriteProtected(slot))
        {
            sav.SetBoxSlotAtIndex(pk, slot++);
            return true;
        }
        return false;
    }
}
