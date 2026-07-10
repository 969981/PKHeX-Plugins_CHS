using System;
using System.Collections.Concurrent;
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
    private const string BuildMarker = "SC-2026-07-09-R4";
    private const int UiIngestBatchSize = 32;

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
        var cancellationToken = t.CancellationToken;
        t.Show();

        List<PKM> extra = [];
        var pending = new ConcurrentQueue<PKM>();
        int slot = 0;
        int generated = 0;
        int latestProgress = 0;
        LivingDexGenerationSummary? summary = null;
        Exception? generationError = null;

        int DrainPending()
        {
            int drained = 0;
            while (drained < UiIngestBatchSize && pending.TryDequeue(out var pk))
            {
                generated++;
                IngestOneToBoxes(sav, extra, pk, overwrite, ref slot);
                drained++;
            }

            if (drained != 0)
                SaveFileEditor.ReloadSlots();
            if (!t.IsDisposed)
                t.Count = egg ? ModLogic.TrackingCount : Volatile.Read(ref latestProgress);
            return drained;
        }

        using var timer = new System.Windows.Forms.Timer { Interval = 100 };
        timer.Tick += (_, _) => DrainPending();
        timer.Start();

        try
        {
            await Task.Run(() =>
            {
                if (egg)
                {
                    int count = sav.GenerateLivingEggDex(sav.Personal, pending.Enqueue, cancellationToken);
                    summary = new LivingDexGenerationSummary(count, ModLogic.TrackingCount, [], cancellationToken.IsCancellationRequested);
                }
                else
                {
                    summary = sav.GenerateLivingDex(
                        sav.Personal,
                        cfg,
                        pending.Enqueue,
                        value => Volatile.Write(ref latestProgress, value),
                        cancellationToken);
                }
            });
        }
        catch (Exception ex)
        {
            generationError = ex;
        }
        finally
        {
            timer.Stop();
            while (!pending.IsEmpty)
            {
                DrainPending();
                await Task.Yield();
            }
            DrainPending();
            if (!t.IsDisposed)
                t.Complete();
        }

        System.Diagnostics.Debug.WriteLine($"Generated Living Dex with {generated} entries.");

        if (generationError is not null)
        {
            WinFormsUtil.Alert($"Living Dex generation stopped after {generated} entries.\n{generationError.Message}");
            return;
        }

        if (generated == 0)
        {
            var key = egg ? "LivingDex_Alert_FailEgg" : "LivingDex_Alert_Fail";
            var fallback = egg ? "Failed to generate Egg Living Dex, no eggs generated!" : "Failed to generate Living Dex, no Pokemon generated!";
            WinFormsUtil.Alert(WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText(key, fallback));
            return;
        }
        
        var alertMsg = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("LivingDex_Alert_Success", "Generation Complete! Generated {0} {1}.");
        alertMsg = string.Format(alertMsg, generated, egg ? "Eggs" : "Pokemon");

        // Include build marker so users can quickly verify which plugin binary is currently loaded.
        alertMsg += $"\n[Build: {BuildMarker}]";
        alertMsg += $"\n[Game: {sav.Version} / Gen {sav.Generation}]";
        if (summary is { Cancelled: true })
            alertMsg += "\nGeneration was cancelled; completed entries were kept.";
        if (summary is { FailedTargets.Length: > 0 } reportWithFailures)
        {
            alertMsg += $"\nFailed targets after retries: {summary.FailedTargets.Length}";
            var preview = string.Join(", ", reportWithFailures.FailedTargets
                .Take(12)
                .Select(target => $"{GameInfo.Strings.Species[target.Species]}:{target.Form}"));
            alertMsg += $"\nFailed preview: {preview}";
        }

        if (!egg && generated < sav.MaxSpeciesID * 9 / 10)
        {
            alertMsg += "\n[Diag] Generation count is unusually low. Ensure PKHeX is loading the latest AutoModPlugins.dll.";
            if (summary is not null)
                alertMsg += $"\n[Diag] ProcessedTargets={summary.ProcessedTargets}; Failed={summary.FailedTargets.Length}";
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
