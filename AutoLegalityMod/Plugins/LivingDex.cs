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
using System.Security.Cryptography;
using System.Text;
using AutoModPlugins.GUI;

namespace AutoModPlugins;

/// <summary>
/// Plugin to generate a Living Dex.
/// 生成活体图鉴的插件。
/// </summary>
public class LivingDex : AutoModPlugin
{
    private const string BuildMarker = "CHS-2026-11-29-LD-TOTEM-PERF";
    private const int UiIngestBatchSize = 32;
    private const int UiRefreshBatchSize = 256;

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
            Count = 0
        };
        var cancellationToken = t.CancellationToken;
        t.Show();

        var pending = new ConcurrentQueue<PKM>();
        var boxWriter = new LivingDexBoxWriter(sav, overwrite);
        int generated = 0;
        int latestProgress = 0;
        int pendingSinceRefresh = 0;
        bool refreshNeeded = false;
        LivingDexGenerationSummary? summary = null;
        Exception? generationError = null;

        int DrainPending()
        {
            int drained = 0;
            while (drained < UiIngestBatchSize && pending.TryDequeue(out var pk))
            {
                generated++;
                boxWriter.Add(pk);
                drained++;
            }

            if (drained != 0)
            {
                pendingSinceRefresh += drained;
                refreshNeeded = true;
            }

            // ReloadSlots rebuilds every visible box and re-runs the slot display
            // pipeline. Doing that for every 32 entries makes a second generation
            // over an already populated save increasingly expensive. Keep streaming
            // writes small, but refresh the UI only at a coarser interval.
            if (pendingSinceRefresh >= UiRefreshBatchSize)
            {
                SaveFileEditor.ReloadSlots();
                pendingSinceRefresh = 0;
                refreshNeeded = false;
            }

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
            if (refreshNeeded)
                SaveFileEditor.ReloadSlots();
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

        if (summary is { Cancelled: true })
            alertMsg = $"Generation cancelled. Kept {generated} completed entries.";
        else if (summary is { FailedTargets.Length: > 0 })
            alertMsg = $"Generation finished with missing targets. Generated {generated} entries.";

        // Include build marker so users can quickly verify which plugin binary is currently loaded.
        alertMsg += $"\n[Build: {BuildMarker}]";
        alertMsg += $"\n[Game: {sav.Version} / Gen {sav.Generation}]";
        var coreAssembly = typeof(ModLogic).Assembly;
        var corePath = coreAssembly.Location;
        var coreStamp = File.Exists(corePath)
            ? File.GetLastWriteTime(corePath).ToString("yyyy-MM-dd HH:mm:ss")
            : "embedded";
        alertMsg += $"\n[Core: {coreAssembly.GetName().Version} / {coreStamp}]";
        alertMsg += $"\n[Core DLL: {corePath}]";
        if (!egg && summary?.Configuration is { } diagnostic)
        {
            alertMsg += $"\n[Config] Save={diagnostic.SaveVersion}; Context={diagnostic.Context}; Generation={diagnostic.Generation}";
            alertMsg += $"\n[Config] IncludeForms={diagnostic.LivingDex.IncludeForms}; SetShiny={diagnostic.LivingDex.SetShiny}; SetAlpha={diagnostic.LivingDex.SetAlpha}";
            alertMsg += $"\n[Config] GameVersionPriority={diagnostic.GameVersionPriority}; PriorityOrder={string.Join(',', diagnostic.PriorityOrder)}";
            alertMsg += $"\n[Trainer] ActualOT={diagnostic.TrainerOT}; TID16={diagnostic.TrainerTID16}; SID16={diagnostic.TrainerSID16}; Language={(LanguageID)diagnostic.TrainerLanguage}";
            alertMsg += $"\n[TrainerConfig] UseTrainerData={diagnostic.UseTrainerData}; DefaultOT={diagnostic.ConfiguredTrainerOT}; DefaultTID16={diagnostic.ConfiguredTrainerTID16}; DefaultSID16={diagnostic.ConfiguredTrainerSID16}";
            alertMsg += $"\n[Config] Ribbons={diagnostic.SetAllLegalRibbons}; BattleVersion={diagnostic.SetBattleVersion}; MatchingBalls={diagnostic.SetMatchingBalls}; ForceBall={diagnostic.ForceSpecifiedBall}";
            alertMsg += $"\n[Config] EncounterPriority={string.Join(',', diagnostic.EncounterPriority)}";
            alertMsg += $"\n[Config] RecommendedBuild={diagnostic.LivingDex.UseRecommendedBattleBuild}; Nature={diagnostic.LivingDex.UseRecommendedBattleNature}; IVs={diagnostic.LivingDex.UseRecommendedBattleIVs}; EVs={diagnostic.LivingDex.UseRecommendedBattleEVs}; Moves={diagnostic.LivingDex.UseRecommendedBattleMoves}";
            alertMsg += $"\n[Config] Transfer={diagnostic.LivingDex.TransferVersion}; Target={diagnostic.LivingDex.LivingDexTargetVersion}; TargetGeneration={diagnostic.LivingDex.LivingDexTargetGeneration}";
        }
        if (summary is { Cancelled: true })
            alertMsg += "\nGeneration was cancelled; completed entries were kept.";
        if (summary is { FailedTargets.Length: > 0 } reportWithFailures)
        {
            alertMsg += $"\nFailed targets after retries: {summary.FailedTargets.Length}";
            var preview = string.Join(", ", reportWithFailures.FailedTargets
                .Take(12)
                .Select(target => $"{GameInfo.Strings.Species[target.Species]}:{target.Form}"));
            alertMsg += $"\nFailed preview: {preview}";
            var categories = reportWithFailures.TargetResults
                .Where(z => !z.Succeeded)
                .GroupBy(z => z.FailureReason)
                .OrderByDescending(z => z.Count())
                .Select(z => $"{z.Key}={z.Count()}");
            alertMsg += $"\nFailure categories: {string.Join(", ", categories)}";
        }

        if (!egg && summary is not null)
            alertMsg += $"\nGenerated={summary.Generated}; ProcessedTargets={summary.ProcessedTargets}; FailedTargets={summary.FailedTargets.Length}";

        if (!egg && summary is not null)
        {
            try
            {
                var coreHash = File.Exists(corePath)
                    ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(corePath)))
                    : "embedded";
                var runtime = new LivingDexRuntimeDiagnostic(
                    BuildMarker,
                    corePath,
                    File.Exists(corePath) ? File.GetLastWriteTimeUtc(corePath).ToString("O") : "embedded",
                    coreHash);
                var logDirectory = Path.Combine(Path.GetDirectoryName(corePath) ?? AppContext.BaseDirectory, "logs");
                Directory.CreateDirectory(logDirectory);
                var logPath = Path.Combine(logDirectory, $"living-dex-{sav.Version}-{DateTime.Now:yyyyMMdd-HHmmss}.log");
                File.WriteAllText(logPath, LivingDexDiagnosticLog.CreateText(summary, runtime), new UTF8Encoding(false));
                alertMsg += $"\n[Diagnostic log: {logPath}]";
            }
            catch (Exception ex)
            {
                alertMsg += $"\n[Diagnostic log failed: {ex.Message}]";
            }
        }

        if (!egg && summary is { Cancelled: false } && generated < sav.MaxSpeciesID * 9 / 10)
        {
            alertMsg += "\n[Diag] Generation count is unusually low. Ensure PKHeX is loading the latest AutoModPlugins.dll.";
            if (summary is not null)
                alertMsg += $"\n[Diag] ProcessedTargets={summary.ProcessedTargets}; Failed={summary.FailedTargets.Length}";
            alertMsg += $"\n[Diag] Streamed={generated}; Written={boxWriter.WrittenCount}; Extra={boxWriter.Extra.Count}";
        }
        
        if (boxWriter.Extra.Count > 0)
            alertMsg += $"\n({boxWriter.Extra.Count} extra)";
            
        WinFormsUtil.Alert(alertMsg);
        if (boxWriter.Extra.Count == 0)
            return;

        var promptExtra = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("LivingDex_Prompt_SaveExtra", "This Living Dex does not fit in all boxes. Save the extra to a folder?\n({0} extra Pokemon)");
        promptExtra = string.Format(promptExtra, boxWriter.Extra.Count);
        
        prompt = WinFormsUtil.Prompt(MessageBoxButtons.YesNo, promptExtra);
        if (prompt != DialogResult.Yes)
            return;

        using var ofd = new FolderBrowserDialog();
        if (ofd.ShowDialog() != DialogResult.OK)
            return;
        Span<byte> PokeData = stackalloc byte[sav.SIZE_PARTY];
        foreach (var f in boxWriter.Extra)
        {
            f.WriteDecryptedDataParty(PokeData);
            File.WriteAllBytes($"{ofd.SelectedPath}/{f.FileName}", PokeData);
        }
    }

}
