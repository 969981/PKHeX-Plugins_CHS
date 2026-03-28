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
    public override string Name => "Generate Living Dex";
    public override int Priority => 1;

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        var ctrl = new ToolStripMenuItem(Name)
        {
            Image = WinFormsUtil.GetIconForTheme(Resources.livingdex, Application.IsDarkModeEnabled),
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
        var promptMsg = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("LivingDex_Prompt_Gen", "Generate a Living Dex?\n(Hold Alt to generate an Egg Living Dex)");
        var prompt = WinFormsUtil.Prompt(MessageBoxButtons.YesNo, promptMsg);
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
        // if (dexList.Count == 0)
        // {
        //     if (egg)
        //         WinFormsUtil.Alert(WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("LivingDex_Alert_FailEgg", "Failed to generate Egg Living Dex, no eggs generated!"));
        //     else
        //         WinFormsUtil.Alert(WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("LivingDex_Alert_Fail", "Failed to generate Living Dex, no Pokemon generated!"));
        //     return;
        // }
        //
        
        prompt = WinFormsUtil.Prompt(MessageBoxButtons.YesNo, "Overwrite any existing Pokémon in your boxes?");
        int generated = IngestToBoxes(sav, dex, extra, prompt == DialogResult.Yes);
        System.Diagnostics.Debug.WriteLine($"Generated Living Dex with {generated} entries.");
        
        var alertMsg = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("LivingDex_Alert_Success", "Generation Complete! Generated {0} {1}.");
        alertMsg = string.Format(alertMsg, generated, egg ? "Eggs" : "Pokemon");
        
        if (extra.Count > 0)
            alertMsg += $"\n({extra.Count} extra)";
            
        WinFormsUtil.Alert(alertMsg);
        
        SaveFileEditor.ReloadSlots();
        if (extra.Count == 0)
            return;

        var promptExtra = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("LivingDex_Prompt_SaveExtra", "This Living Dex does not fit in all boxes. Save the extra to a folder?\n({0} extra Pokemon)");
        promptExtra = string.Format(promptExtra, extra.Count);
        
        prompt = WinFormsUtil.Prompt(MessageBoxButtons.YesNo, promptExtra);
        if (prompt != DialogResult.Yes)
            return;

        using var ofd = new FolderBrowserDialog();
        if (ofd.ShowDialog() != DialogResult.OK)
            return;
        Span<byte> PokeData = stackalloc byte[sav.SIZE_PARTY];
        foreach (var f in extra)
        {
            f.WriteDecryptedDataParty(PokeData);
            File.WriteAllBytes($"{ofd.SelectedPath}/{f.FileName}", PokeData);
        }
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
    private static int IngestToBoxes(SaveFile sav, IEnumerable<PKM> list, IList<PKM> extra, bool overwrite, int slot = 0)
    {
        int generated = 0;
        foreach (var pk in list)
        {
            generated++;
            if (TryAdd(sav, extra, pk, overwrite, ref slot))
                continue;
            do
            {
                slot++;
            }
            while (!TryAdd(sav, extra, pk,overwrite, ref slot));
        }
        return generated;
    }

    private static bool TryAdd(SaveFile sav, IList<PKM> extra, PKM pk, bool overwrite, ref int slot)
    {
        if (slot >= sav.SlotCount)
        {
            extra.Add(pk);
            return true;
        }
        if (!overwrite && sav.NextOpenBoxSlot(slot - 1) != slot)
            return false;
        if (!sav.IsBoxSlotOverwriteProtected(slot))
        {
            sav.SetBoxSlotAtIndex(pk, slot++);
            return true;
        }
        return false;
    }
}
