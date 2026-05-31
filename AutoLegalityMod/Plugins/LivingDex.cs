using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using AutoModPlugins.Properties;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualBasic.Devices;
using System.Threading;
using System.Threading.Tasks;
using AutoModPlugins.GUI;

namespace AutoModPlugins;

/// <summary>
/// Plugin to generate a Living Dex.
/// 生成活体图鉴的插件。
/// </summary>
public class LivingDex : AutoModPlugin
{
    private const string BuildMarker = "SC-2026-05-31-R1";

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
        var cfg = ModLogic.Config;
        prompt = WinFormsUtil.Prompt(MessageBoxButtons.YesNo, "Overwrite any existing Pokémon in your boxes?");
        bool overwrite = prompt == DialogResult.Yes;

        var t = new ALMStatusBar("Living Dex", sav.MaxSpeciesID)
        {
            Count = ModLogic.TrackingCount
        };
        t.Show();

        // After showing the form, start a polling loop
        _ = Task.Run(() => PollingLoop(t));

        List<PKM> extra = [];
        List<PKM> generatedDex = [];
        int slot = 0;
        int generated = 0;
        int pendingReload = 0;
        var reloadWatch = Stopwatch.StartNew();

        IProgress<PKM> progress = new Progress<PKM>(pk =>
        {
            generatedDex.Add(pk);
            generated++;
            IngestOneToBoxes(sav, extra, pk, overwrite, ref slot);
            pendingReload++;

            bool forceReload = slot > 0 && slot % 30 == 0;
            if (forceReload || pendingReload >= 12 || reloadWatch.ElapsedMilliseconds >= 250)
            {
                SaveFileEditor.ReloadSlots();
                pendingReload = 0;
                reloadWatch.Restart();
            }
        });

        await Task.Run(() =>
        {
            if (egg)
                sav.GenerateLivingEggDex(sav.Personal, pk => progress.Report(pk));
            else
                sav.GenerateLivingDex(sav.Personal, cfg, pk => progress.Report(pk));
        });

        t.Close();
        SaveFileEditor.ReloadSlots();
        System.Diagnostics.Debug.WriteLine($"Generated Living Dex with {generated} entries.");
        
        var alertMsg = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("LivingDex_Alert_Success", "Generation Complete! Generated {0} {1}.");
        alertMsg = string.Format(alertMsg, generated, egg ? "Eggs" : "Pokemon");

        // Include build marker so users can quickly verify which plugin binary is currently loaded.
        alertMsg += $"\n[Build: {BuildMarker}]";
        alertMsg += $"\n[Game: {sav.Version} / Gen {sav.Generation}]";

        // If generation count is unexpectedly low, provide immediate hint for troubleshooting.
        if (!egg && generated < sav.MaxSpeciesID * 9 / 10)
        {
            alertMsg += "\n[Diag] Generation count is unusually low. Ensure PKHeX is loading the latest AutoModPlugins.dll.";
            alertMsg += BuildLowCountDiagnostics(sav, cfg, generatedDex);
        }
        
        if (extra.Count > 0)
            alertMsg += $"\n({extra.Count} extra)";
            
        WinFormsUtil.Alert(alertMsg);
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

    private static string BuildLowCountDiagnostics(SaveFile sav, LivingDexConfig cfg, IReadOnlyCollection<PKM> generated)
    {
        try
        {
            var expected = GetExpectedEntries(sav, cfg);
            var generatedSet = generated.Select(z => ((ushort)z.Species, z.Form)).ToHashSet();
            var missing = expected.Except(generatedSet).OrderBy(z => z.Item1).ThenBy(z => z.Item2).Take(12).ToList();
            var preview = missing.Count == 0
                ? "none"
                : string.Join(",", missing.Select(m => $"{m.Item1}:{m.Item2}"));

            return $"\n[Diag] Priority={APILegality.GameVersionPriority}; UseTrainerData={APILegality.UseTrainerData}" +
                   $"\n[Diag] Expected={expected.Count}; GeneratedDistinct={generatedSet.Count}" +
                   $"\n[Diag] MissingTop={preview}";
        }
        catch
        {
            return "\n[Diag] Unable to compute detailed diagnostics.";
        }
    }

    private static HashSet<(ushort Species, byte Form)> GetExpectedEntries(SaveFile sav, LivingDexConfig cfg)
    {
        var expected = new HashSet<(ushort, byte)>();
        var personal = sav.Personal;
        var context = sav.Context;
        var generation = sav.Generation;
        for (ushort s = 1; s <= personal.MaxSpeciesID; s++)
        {
            if (!personal.IsSpeciesInGame(s))
                continue;

            var formCount = personal[s].FormCount;
            var str = GameInfo.Strings;
            if (formCount == 1 && cfg.IncludeForms)
                formCount = (byte)FormConverter.GetFormList(s, str.types, str.forms, GameInfo.GenderSymbolUnicode, context).Length;
            if (s == (ushort)Species.Alcremie)
                formCount = (byte)(formCount * 6);

            uint formarg = 0;
            byte acform = 0;
            for (byte f = 0; f < formCount; f++)
            {
                byte form = cfg.IncludeForms ? f : ModLogic.GetBaseForm((Species)s, f, sav);
                if (s == (ushort)Species.Alcremie)
                {
                    form = acform;
                    if (f % 6 == 0)
                    {
                        acform++;
                        formarg = 0;
                    }
                    else
                    {
                        formarg++;
                    }
                }

                if (!personal.IsPresentInGame(s, form) ||
                    FormInfo.IsLordForm(s, form, context) ||
                    FormInfo.IsBattleOnlyForm(s, form, generation) ||
                    FormInfo.IsFusedForm(s, form, generation) ||
                    (FormInfo.IsTotemForm(s, form) && context is not EntityContext.Gen7))
                    continue;

                var valid = sav.GetRandomEncounter(s, form, cfg.SetShiny, cfg.SetAlpha, out var pk);
                if (!valid || pk is null || pk.Species != s || (cfg.IncludeForms && pk.Form != form))
                    continue;

                expected.Add((s, cfg.IncludeForms ? form : pk.Form));
                if (!cfg.IncludeForms)
                    break;
            }
        }

        return expected;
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

            Thread.Sleep(50);
        }
    }

    private static void IngestOneToBoxes(SaveFile sav, IList<PKM> extra, PKM pk, bool overwrite, ref int slot)
    {
        if (TryAdd(sav, extra, pk, overwrite, ref slot))
            return;

        do
        {
            slot++;
        }
        while (!TryAdd(sav, extra, pk, overwrite, ref slot));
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
