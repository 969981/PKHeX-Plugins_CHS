using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using static PKHeX.Core.Species;
using static PKHeX.Core.LegalityCheckResultCode;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// Miscellaneous enhancement methods
/// 杂项增强方法工具类。
/// 提供活图鉴生成、随机队伍生成、盒子合法化、遭遇生成等多种增强功能。
/// 包含活图鉴配置、Showdown 导出、地区形态处理、形态道具映射等实用工具方法。
/// </summary>
public static class ModLogic
{
    private const int LivingDexGenerateAttempts = 5;
    private const int LivingDexCoreLegalizeAttempts = 3;
    private const int LivingDexTimeoutSeconds = 15;
    private const int LivingDexDefaultParallelism = 8;
    private const int AlcremieDecorationCount = (int)AlcremieDecoration.Ribbon + 1;
    private static readonly object LivingDexCallbackSync = new();
    private static readonly (byte ConsoleRegion, byte Region, byte Country)?[] VivillonSourceRegions = new (byte, byte, byte)?[Vivillon3DS.MaxWildFormID + 1];

    private enum LivingDexBuildFallbackStage
    {
        FullBuild,
        WithoutMoves,
        WithoutHeldItem,
        WithoutAbility,
        WithoutCompetitiveStats,
        WithoutVersionFilters,
    }

    /// <summary>
    /// Living Dex configuration settings.
    /// 活图鉴配置设置。
    /// 包含是否包含所有形态、是否设置闪光、是否设置头目（Alpha）以及传输目标版本等选项。
    /// </summary>
    public static LivingDexConfig Config { get; set; } = new()
    {
        IncludeForms = false,
        SetShiny = false,
        SetAlpha = false,
        UseRecommendedBattleBuild = true,
        UseRecommendedBattleNature = true,
        UseRecommendedBattleIVs = true,
        UseRecommendedBattleEVs = true,
        UseRecommendedBattleMoves = true,
        UseLivingDexMinimumLevel = false,
        LivingDexMinimumLevelPriority = LivingDexMinimumLevelPriority.PreferMoves,
        TransferVersion = GameVersion.SL,
    };

    /// <summary>
    /// Gets or sets whether to include all forms in living dex generation.
    /// 获取或设置是否在活图鉴生成中包含所有形态。
    /// </summary>
    public static bool IncludeForms { get; set; }
    
    /// <summary>
    /// Gets or sets whether to generate shiny Pokémon in living dex.
    /// 获取或设置是否在活图鉴中生成闪光宝可梦。
    /// </summary>
    public static bool SetShiny { get; set; }
    
    /// <summary>
    /// Gets or sets whether to generate Alpha Pokémon in living dex (PLA/ZA).
    /// 获取或设置是否在活图鉴中生成头目宝可梦（适用于 PLA/ZA）。
    /// </summary>
    public static bool SetAlpha { get; set; }
    
    /// <summary>
    /// Gets or sets the target game version for living dex transfer.
    /// 获取或设置活图鉴传输的目标游戏版本。
    /// </summary>
    public static GameVersion TransferVersion { get; set; }

    /// <summary>
    /// Exports the <see cref="SaveFile.CurrentBox"/> to <see cref="ShowdownSet"/> as a single string.
    /// 将当前盒子（<see cref="SaveFile.CurrentBox"/>）导出为单个 <see cref="ShowdownSet"/> 字符串。
    /// </summary>
    /// <param name="provider">Save File to export from. 要导出的存档文件提供者。</param>
    /// <returns>Concatenated string of all sets in the current box. 当前盒子中所有配置的连接字符串。</returns>
    public static string GetRegenSetsFromBoxCurrent(this ISaveFileProvider provider) => GetRegenSetsFromBox(provider.SAV, provider.CurrentBox);

    /// <summary>
    /// Exports the <see cref="box"/> to <see cref="ShowdownSet"/> as a single string.
    /// 将指定盒子（<see cref="box"/>）导出为单个 <see cref="ShowdownSet"/> 字符串。
    /// </summary>
    /// <param name="sav">Save File to export from. 要导出的存档文件。</param>
    /// <param name="box">Box to export from. 要导出的盒子索引。</param>
    /// <returns>Concatenated string of all sets in the specified box. 指定盒子中所有配置的连接字符串。</returns>
    public static string GetRegenSetsFromBox(this SaveFile sav, int box)
    {
        Span<PKM> data = sav.GetBoxData(box);
        var sep = Environment.NewLine + Environment.NewLine;
        return data.GetRegenSets(sep);
    }

    /// <summary>
    /// Gets a living dex (one per species, not every form)
    /// 生成活图鉴（每个物种一只，可选择是否包含所有形态）。
    /// </summary>
    /// <param name="sav">Save File to receive the generated <see cref="PKM"/>.</param>
    /// <param name="personal">Personal table containing species and form data.</param>
    /// <returns>Consumable list of newly generated <see cref="PKM"/> data.</returns>
    public static IEnumerable<PKM> GenerateLivingDex(this ITrainerInfo sav, IPersonalTable personal) => sav.GenerateLivingDex(personal, Config);

    /// <summary>
    /// Generates a living dex and reports each accepted result immediately.
    /// 生成活图鉴，并在每只宝可梦被接受后立即回调。
    /// </summary>
    /// <param name="sav">Save File to receive the generated <see cref="PKM"/>.</param>
    /// <param name="personal">Personal table containing species and form data.</param>
    /// <param name="onGenerated">Callback invoked for each accepted <see cref="PKM"/>.</param>
    /// <returns>Total count of generated <see cref="PKM"/> entries.</returns>
    public static int GenerateLivingDex(this ITrainerInfo sav, IPersonalTable personal, Action<PKM> onGenerated) =>
        sav.GenerateLivingDex(personal, Config, onGenerated);

    /// <summary>
    /// Gets a living dex (one per species, not every form)
    /// 生成活图鉴（每个物种一只，可选择是否包含所有形态）。
    /// </summary>
    /// <param name="sav">Save File to receive the generated <see cref="PKM"/>.</param>
    /// <param name="personal">Personal table containing species and form data.</param>
    /// <param name="cfg">Configuration specifying living dex options.</param>
    /// <returns>Consumable list of newly generated <see cref="PKM"/> data.</returns>
    public static IEnumerable<PKM> GenerateLivingDex(this ITrainerInfo sav, IPersonalTable personal, LivingDexConfig cfg)
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.Timeout = GetBoundedLivingDexTimeout(APILegality.Timeout);
        var pklist = new List<PKM>(personal.MaxSpeciesID);
        ApplyLivingDexGenerationContext(sav, cfg);
        GenerateLivingDexCore(sav, personal, cfg, pklist.Add, null, CancellationToken.None, collectDiagnostics: false);
        return pklist.OrderBy(z => z.Species).ThenBy(z => z.Form).ToArray();
    }

    /// <summary>
    /// Generates a living dex and reports each accepted result immediately.
    /// 生成活图鉴，并在每只宝可梦被接受后立即回调。
    /// </summary>
    /// <param name="sav">Save File to receive the generated <see cref="PKM"/>.</param>
    /// <param name="personal">Personal table containing species and form data.</param>
    /// <param name="cfg">Configuration specifying living dex options.</param>
    /// <param name="onGenerated">Callback invoked for each accepted <see cref="PKM"/>.</param>
    /// <returns>Total count of generated <see cref="PKM"/> entries.</returns>
    public static int GenerateLivingDex(this ITrainerInfo sav, IPersonalTable personal, LivingDexConfig cfg, Action<PKM> onGenerated) =>
        GenerateLivingDexWithCallbacks(sav, personal, cfg, onGenerated, null, CancellationToken.None, collectDiagnostics: false).Generated;

    /// <summary>
    /// Generates a living dex, streams accepted entries, and supports cooperative cancellation.
    /// </summary>
    public static LivingDexGenerationSummary GenerateLivingDex(
        this ITrainerInfo sav,
        IPersonalTable personal,
        LivingDexConfig cfg,
        Action<PKM> onGenerated,
        CancellationToken cancellationToken)
        => sav.GenerateLivingDex(personal, cfg, onGenerated, null, cancellationToken);

    /// <summary>
    /// Generates a living dex, streams accepted entries and progress, and supports cooperative cancellation.
    /// </summary>
    public static LivingDexGenerationSummary GenerateLivingDex(
        this ITrainerInfo sav,
        IPersonalTable personal,
        LivingDexConfig cfg,
        Action<PKM> onGenerated,
        Action<int>? onProgress,
        CancellationToken cancellationToken) =>
        GenerateLivingDexWithCallbacks(sav, personal, cfg, onGenerated, onProgress, cancellationToken, collectDiagnostics: true);

    private static LivingDexGenerationSummary GenerateLivingDexWithCallbacks(
        ITrainerInfo sav, IPersonalTable personal, LivingDexConfig cfg,
        Action<PKM> onGenerated, Action<int>? onProgress, CancellationToken cancellationToken,
        bool collectDiagnostics)
    {
        ArgumentNullException.ThrowIfNull(onGenerated);

        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.Timeout = GetBoundedLivingDexTimeout(APILegality.Timeout);
        ApplyLivingDexGenerationContext(sav, cfg);
        return GenerateLivingDexCore(sav, personal, cfg, onGenerated, onProgress, cancellationToken, collectDiagnostics);
    }

    /// <summary>
    /// Gets or sets the tracking count for living dex generation progress.
    /// 获取或设置活图鉴生成进度的跟踪计数。
    /// </summary>
    private static int trackingCount;

    public static int TrackingCount
    {
        get => Volatile.Read(ref trackingCount);
        set => Volatile.Write(ref trackingCount, value);
    }

    private static LivingDexGenerationSummary GenerateLivingDexCore(
        ITrainerInfo sav,
        IPersonalTable personal,
        LivingDexConfig cfg,
        Action<PKM> onGenerated,
        Action<int>? onProgress,
        CancellationToken cancellationToken,
        bool collectDiagnostics)
    {
        // Living Dex entries follow the same trainer-data selection as the regular
        // legalizer. When UseTrainerData is enabled this means the configured
        // trainer sample/default (DefaultOT/TID/SID), rather than silently falling
        // back to the currently loaded save's unrelated OT/TID/SID.
        var tr = GetLivingDexTrainer(sav);
        var context = sav.Context;
        var generation = sav.Generation;
        var failures = new List<LivingDexTarget>();
        var targetResults = new List<LivingDexTargetResult>();
        var customBuilds = LivingDexCustomShowdownBuild.Parse(cfg.CustomShowdownSets);
        var resultOrderSync = new object();
        var pendingResults = new SortedDictionary<int, LivingDexSpeciesResult>();
        int nextSpeciesToStream = 1;
        int generated = 0;
        int processedTargets = 0;

        TrackingCount = 0;

        bool MergeResult(LivingDexSpeciesResult result)
        {
            // MergeResult is only called under resultOrderSync.
            processedTargets += result.ProcessedTargets;
            failures.AddRange(result.Failures);
            if (collectDiagnostics)
                targetResults.AddRange(result.TargetResults);

            // The generated callback is serialized so callers can keep using a List<PKM>
            // while legalization itself runs in parallel.
            foreach (var pk in result.Generated)
            {
                // A callback is allowed to cancel the run. Do not drain the
                // already-buffered parallel results after that cancellation; callers
                // must observe exactly the entries they accepted before cancelling.
                if (cancellationToken.IsCancellationRequested)
                    return false;

                lock (LivingDexCallbackSync)
                {
                    onGenerated(pk);
                }
                generated++;

                if (cancellationToken.IsCancellationRequested)
                    return false;
            }

            return true;
        }

        void ReportProgress()
        {
            if (onProgress is null)
            {
                Interlocked.Increment(ref trackingCount);
                return;
            }

            lock (LivingDexCallbackSync)
            {
                var progress = Interlocked.Increment(ref trackingCount);
                onProgress(progress);
            }
        }

        void PublishResult(int species, LivingDexSpeciesResult result)
        {
            // Progress describes completed workers and can be reported immediately.
            // Generated callbacks are held until every lower National Dex number has
            // arrived, so parallel completion cannot reorder box slots.
            ReportProgress();
            lock (resultOrderSync)
            {
                pendingResults[species] = result;
                while (!cancellationToken.IsCancellationRequested &&
                       pendingResults.TryGetValue(nextSpeciesToStream, out var ready))
                {
                    pendingResults.Remove(nextSpeciesToStream);
                    if (!MergeResult(ready))
                        break;
                    nextSpeciesToStream++;
                }
            }
        }

        void ProcessSpecies(int id)
        {
            if (cancellationToken.IsCancellationRequested)
                return;

            var result = ProcessLivingDexSpecies(
                sav,
                personal,
                tr,
                cfg,
                customBuilds,
                (ushort)id,
                generation,
                context,
                cancellationToken,
                collectDiagnostics);
            PublishResult(id, result);
        }

        var options = new ParallelOptions
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = GetLivingDexParallelism(personal.MaxSpeciesID, context),
        };
        try
        {
            Parallel.For(1, personal.MaxSpeciesID + 1, options, ProcessSpecies);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Return the completed portion in the same way as the original sequential loop.
        }

        // A cancelled run may leave a gap at the next unstarted species. Flush the
        // already completed results in numeric order so partial output is ordered too.
        lock (resultOrderSync)
        {
            foreach (var result in pendingResults.Values)
            {
                if (!MergeResult(result))
                    break;
            }
            pendingResults.Clear();
        }

        return new LivingDexGenerationSummary(
            generated,
            processedTargets,
            [.. failures],
            cancellationToken.IsCancellationRequested)
        {
            Configuration = collectDiagnostics ? CaptureLivingDexConfiguration(sav, tr, cfg) : null,
            TargetResults = [.. targetResults],
        };
    }

    private static int GetLivingDexParallelism(int maxSpeciesId, EntityContext context)
    {
        if (maxSpeciesId <= 1)
            return 1;

        // Gen 7 legalization uses PID/IV correlation and legacy conversion paths
        // that share mutable state inside the legality engine. Running multiple
        // species at once can leave the first progress callbacks blocked for a
        // long time and can produce an incomplete second run (notably USUM).
        // Keep this generation deterministic and serialized; newer generations
        // retain the parallel path and its throughput improvement.
        if (context is EntityContext.Gen7)
            return 1;

        var processorCount = Math.Max(1, Environment.ProcessorCount);
        return Math.Min(maxSpeciesId, Math.Min(LivingDexDefaultParallelism, Math.Max(2, processorCount)));
    }

    private static int GetLivingDexFormCount(IPersonalTable personal, ushort species, byte generation,
        EntityContext context, bool includeForms)
    {
        int count = personal[species].FormCount;
        var str = GameInfo.Strings;
        if (count == 1 && includeForms && FormInfo.HasFormSelection(personal[species], species, generation))
            count = FormConverter.GetFormList(species, str.types, str.forms, GameInfo.GenderSymbolUnicode, context).Length;
        return species == (ushort)Alcremie ? count * AlcremieDecorationCount : count;
    }

    private static bool IsLivingDexStructuralForm(IPersonalTable personal, ushort species, byte form,
        byte generation, EntityContext context) =>
        personal.IsPresentInGame(species, form) &&
        !IsLivingDexFormInvalid(species, form, generation, context) &&
        !FormInfo.IsLordForm(species, form, context) &&
        !FormInfo.IsBattleOnlyForm(species, form, generation) &&
        !FormInfo.IsFusedForm(species, form, generation) &&
        (!FormInfo.IsTotemForm(species, form) || context == EntityContext.Gen7);

    // A structural inventory, NOT an encounter existence proof. The shiny
    // flag describes the existing generator policy, not global obtainability.
    public sealed record LivingDexStructuralTarget(ushort Species, byte Form, uint FormArgument, bool ShinyPolicyLocked);

    public static IReadOnlyList<LivingDexStructuralTarget> GetLivingDexStructuralTargets(SaveFile save,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(save);
        var personal = save.Personal;
        var result = new List<LivingDexStructuralTarget>();
        for (int s = 1; s <= personal.MaxSpeciesID; s++)
        {
            token.ThrowIfCancellationRequested();
            ushort species = (ushort)s;
            if (!personal.IsSpeciesInGame(species))
                continue;
            int count = GetLivingDexFormCount(personal, species, save.Generation, save.Context, true);
            for (int f = 0; f < count; f++)
            {
                token.ThrowIfCancellationRequested();
                bool alcremie = species == (ushort)Alcremie;
                byte form = checked((byte)(alcremie ? f / AlcremieDecorationCount : f));
                uint argument = alcremie ? (uint)(f % AlcremieDecorationCount) : 0;
                if (IsLivingDexStructuralForm(personal, species, form, save.Generation, save.Context))
                    result.Add(new(species, form, argument, IsLivingDexShinyLocked(save, species, form)));
            }
        }
        return result.AsReadOnly();
    }

    private static LivingDexSpeciesResult ProcessLivingDexSpecies(
        ITrainerInfo sav,
        IPersonalTable personal,
        ITrainerInfo tr,
        LivingDexConfig cfg,
        IReadOnlyDictionary<(ushort Species, byte Form), LivingDexCustomShowdownBuild> customBuilds,
        ushort species,
        byte generation,
        EntityContext context,
        CancellationToken cancellationToken,
        bool collectDiagnostics)
    {
        var result = new LivingDexSpeciesResult();
        if (!personal.IsSpeciesInGame(species))
            return result;

        var numForms = GetLivingDexFormCount(personal, species, generation, context, cfg.IncludeForms);

        var seen = new HashSet<(ushort Species, byte Form)>();
        uint formarg = 0;
        LivingDexTarget? firstFailure = null;
        bool generatedForSpecies = false;
        for (int f = 0; f < numForms; f++)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            var form = cfg.IncludeForms ? (byte)f : GetBaseForm((Species)species, (byte)f, sav);
            if (species == (ushort)Alcremie)
            {
                form = (byte)(f / AlcremieDecorationCount);
                formarg = (uint)(f % AlcremieDecorationCount);
            }

            if (!IsLivingDexStructuralForm(personal, species, form, generation, context))
                continue;

            result.ProcessedTargets++;
            var customBuild = FindCustomShowdownBuild(customBuilds, species, form);
            long started = collectDiagnostics ? Stopwatch.GetTimestamp() : 0;
            using var eggScope = collectDiagnostics ? APILegality.BeginClassicEggSearch() : null;
            var pk = TryGenerateRequestedPKM(sav, tr, species, form, cfg, customBuild, out var failureReason, out var failureReport, out var rngSearch);
            double elapsed = collectDiagnostics ? Stopwatch.GetElapsedTime(started).TotalMilliseconds : 0;
            if (pk is null)
            {
                var failure = new LivingDexTarget(species, form, formarg);
                if (collectDiagnostics)
                    result.TargetResults.Add(CreateFailedTargetResult(failure, tr.Version, failureReason, failureReport) with { ElapsedMilliseconds = elapsed, UnownSearch = rngSearch, EggSearch = eggScope?.Snapshot ?? default });
                if (cfg.IncludeForms)
                    result.Failures.Add(failure);
                else
                    firstFailure ??= failure;
                continue;
            }

            var accepted = pk;
            if (collectDiagnostics)
                result.TargetResults.Add(CreateSucceededTargetResult(new LivingDexTarget(species, form, formarg), accepted) with { ElapsedMilliseconds = elapsed, UnownSearch = rngSearch, EggSearch = eggScope?.Snapshot ?? default, ActualShiny = accepted.IsShiny, ShinyLockPolicyApplied = cfg.SetShiny == true && !accepted.IsShiny && IsLivingDexShinyLocked(sav, species, form) });
            if (species != (ushort)Alcremie && !seen.Add((accepted.Species, accepted.Form)))
                continue;

            if (species == (ushort)Alcremie)
                accepted.ChangeFormArgument(formarg);

            result.Generated.Add(accepted);
            generatedForSpecies = true;
            if (!cfg.IncludeForms)
                break;
        }

        if (!cfg.IncludeForms && !generatedForSpecies && firstFailure is { } unresolved &&
            !cancellationToken.IsCancellationRequested)
            result.Failures.Add(unresolved);

        return result;
    }

    private sealed class LivingDexSpeciesResult
    {
        public int ProcessedTargets { get; set; }
        public List<PKM> Generated { get; } = [];
        public List<LivingDexTarget> Failures { get; } = [];
        public List<LivingDexTargetResult> TargetResults { get; } = [];
    }

    private static LivingDexConfigurationDiagnostic CaptureLivingDexConfiguration(ITrainerInfo sav, ITrainerInfo tr, LivingDexConfig cfg) => new()
    {
        SaveVersion = sav.Version,
        Context = sav.Context,
        Generation = sav.Generation,
        LivingDex = cfg,
        GameVersionPriority = APILegality.GameVersionPriority,
        PriorityOrder = [.. APILegality.PriorityOrder],
        UseTrainerData = APILegality.UseTrainerData,
        SetAllLegalRibbons = APILegality.SetAllLegalRibbons,
        SetBattleVersion = APILegality.SetBattleVersion,
        SetMatchingBalls = APILegality.SetMatchingBalls,
        ForceSpecifiedBall = APILegality.ForceSpecifiedBall,
        EncounterPriority = [.. EncounterMovesetGenerator.PriorityList],
        // These are the values actually passed to Living Dex generation.
        TrainerOT = tr.OT,
        TrainerTID16 = tr.TID16,
        TrainerSID16 = tr.SID16,
        TrainerLanguage = tr.Language,
        ConfiguredTrainerOT = TrainerSettings.DefaultOT,
        ConfiguredTrainerTID16 = TrainerSettings.DefaultTID16,
        ConfiguredTrainerSID16 = TrainerSettings.DefaultSID16,
    };

    private static LivingDexTargetResult CreateSucceededTargetResult(LivingDexTarget target, PKM pk)
    {
        var analysis = new LegalityAnalysis(pk);
        var report = analysis.Report();
        var attempt = new LivingDexGenerationAttempt(
            pk.Version,
            analysis.EncounterOriginal.GetType().Name,
            "Accepted",
            true,
            LivingDexFailureReason.None,
            report);
        return new LivingDexTargetResult(target, true, LivingDexFailureReason.None, [attempt], report);
    }

    private static LivingDexTargetResult CreateFailedTargetResult(LivingDexTarget target, GameVersion sourceVersion, LivingDexFailureReason reason, string report)
    {
        var attempt = new LivingDexGenerationAttempt(
            sourceVersion,
            "None",
            "AllFallbacksExhausted",
            false,
            reason,
            report);
        return new LivingDexTargetResult(target, false, reason, [attempt], report);
    }

    private static void ApplyLivingDexGenerationContext(ITrainerInfo sav, LivingDexConfig cfg)
    {
        if (cfg.LivingDexTargetVersion != GameVersion.Any)
        {
            if (!cfg.LivingDexTargetVersion.IsValidSavedVersion())
            {
                Debug.WriteLine($"Living Dex target version {cfg.LivingDexTargetVersion} is not a saved game version; keeping caller save version and global priority.");
                return;
            }

            if (cfg.LivingDexTargetGeneration != 0 && cfg.LivingDexTargetVersion.Generation != cfg.LivingDexTargetGeneration)
                Debug.WriteLine($"Living Dex target conflict: version {cfg.LivingDexTargetVersion} (generation {cfg.LivingDexTargetVersion.Generation}) overrides requested generation {cfg.LivingDexTargetGeneration}.");

            var priorityVersions = SettingsUtil.SanitizePriorityOrder([.. APILegality.PriorityOrder]);
            Debug.WriteLine($"Living Dex target version override active: {cfg.LivingDexTargetVersion}; prepending it to the version priority order for this run.");
            APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
            APILegality.PriorityOrder = [cfg.LivingDexTargetVersion, .. priorityVersions.Where(z => z != cfg.LivingDexTargetVersion)];
            return;
        }

        if (cfg.LivingDexTargetGeneration == 0)
        {
            var callerVersion = sav.Version.IsValidSavedVersion() ? sav.Version : sav.Version.GetSingleVersion();
            if (!callerVersion.IsValidSavedVersion())
            {
                Debug.WriteLine("Living Dex target version and generation: using global game version priority because caller save version is not a saved game version.");
                return;
            }

            var priorityVersions = SettingsUtil.SanitizePriorityOrder([.. APILegality.PriorityOrder]);
            Debug.WriteLine($"Living Dex target version and generation: prioritizing caller save version {callerVersion}, then compatible versions from the global priority order.");
            APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
            APILegality.PriorityOrder = [callerVersion, .. priorityVersions.Where(z => z != callerVersion)];
            return;
        }

        var allVersions = SettingsUtil.SanitizePriorityOrder([.. APILegality.PriorityOrder]);
        var preferredVersions = allVersions.Where(z => z.Generation == cfg.LivingDexTargetGeneration).ToArray();
        if (preferredVersions.Length == 0)
        {
            Debug.WriteLine($"Living Dex target generation {cfg.LivingDexTargetGeneration} has no valid saved game versions; keeping caller save version and global priority.");
            return;
        }

        Debug.WriteLine($"Living Dex target generation override active: generation {cfg.LivingDexTargetGeneration}; prioritizing {preferredVersions.Length} compatible saved game version(s) for this run.");
        APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
        APILegality.PriorityOrder = [.. preferredVersions, .. allVersions.Where(z => z.Generation != cfg.LivingDexTargetGeneration)];
    }

    /// <summary>
    /// Generates a living dex for transfer between games, considering both source and destination game restrictions.
    /// 生成用于游戏间传输的活图鉴，同时考虑源游戏和目标游戏的限制。
    /// 使用默认的 <see cref="Config"/> 配置。
    /// </summary>
    /// <param name="src">The source trainer information.</param>
    /// <returns>An enumerable of generated <see cref="PKM"/> objects valid for transfer.</returns>
    public static IEnumerable<PKM> GenerateTransferLivingDex(this ITrainerInfo src) => src.GenerateTransferLivingDex(Config);

    /// <summary>
    /// Generates a living dex for transfer between games, considering both source and destination game restrictions.
    /// 生成用于游戏间传输的活图鉴，同时考虑源游戏和目标游戏的限制。
    /// </summary>
    /// <param name="src">The source trainer information.</param>
    /// <param name="cfg">The living dex configuration specifying transfer options.</param>
    /// <returns>An enumerable of generated <see cref="PKM"/> objects valid for transfer.</returns>
    public static IEnumerable<PKM> GenerateTransferLivingDex(this ITrainerInfo src, LivingDexConfig cfg)
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.Timeout = GetBoundedLivingDexTimeout(APILegality.Timeout);
        var srcPersonal = GameData.GetPersonal(src.Version);
        var sourceContext = src.Context;
        var sourceGeneration = src.Generation;

        // Destination restrictions
        var destPersonal = GameData.GetPersonal(cfg.TransferVersion);

        var pklist = new List<PKM>(srcPersonal.MaxSpeciesID);
        var seen = new HashSet<(ushort Species, byte Form)>();
        var tr = GetLivingDexTrainer(src);
        var customBuilds = LivingDexCustomShowdownBuild.Parse(cfg.CustomShowdownSets);

        for (int id = 1; id <= srcPersonal.MaxSpeciesID; id++)
        {
            var s = (ushort)id;
            if (!srcPersonal.IsSpeciesInGame(s))
                continue;
            if (!destPersonal.IsSpeciesInGame(s))
                continue;
            var num_forms = srcPersonal[s].FormCount;
            var str = GameInfo.Strings;
            if (num_forms == 1 && cfg.IncludeForms) // Validate through form lists
                num_forms = (byte)FormConverter.GetFormList(s, str.types, str.forms, GameInfo.GenderSymbolUnicode, sourceContext).Length;

            for (byte f = 0; f < num_forms; f++)
            {
                if (FormInfo.IsLordForm(s, f, sourceContext) || FormInfo.IsBattleOnlyForm(s, f, sourceGeneration) || FormInfo.IsFusedForm(s, f, sourceGeneration) || (FormInfo.IsTotemForm(s, f) && sourceContext is not EntityContext.Gen7))
                    continue;

                byte form;
                if (cfg.IncludeForms)
                {
                    if (!destPersonal.IsPresentInGame(s, f))
                        continue;
                    form = f;
                }
                else
                {
                    // Prefer the source game's regional form when the destination supports it.
                    // Otherwise use the current form if it is shared by both games; this preserves
                    // the Kantonian entry when transferring from Sun/Moon to BDSP, for example.
                    var preferred = GetBaseForm((Species)s, f, src);
                    if (srcPersonal.IsPresentInGame(s, preferred) && destPersonal.IsPresentInGame(s, preferred))
                        form = preferred;
                    else if (srcPersonal.IsPresentInGame(s, f) && destPersonal.IsPresentInGame(s, f))
                        form = f;
                    else
                        continue;
                }
                var customBuild = FindCustomShowdownBuild(customBuilds, s, form);
                var pk = TryGenerateRequestedPKM(src, tr, s, form, cfg, customBuild, out _, out _, out _);
                if (pk is null)
                    continue;
                var accepted = pk!;
                if (!seen.Add((accepted.Species, accepted.Form)))
                    continue;

                pklist.Add(accepted);
                if (!cfg.IncludeForms)
                    break;
            }
        }
        return pklist;
    }

    /// <summary>
    /// Checks if a species has a regional form in Scarlet/Violet.
    /// 检查物种是否在朱/紫中有地区形态。
    /// </summary>
    /// <param name="s">Species to check. 要检查的物种。</param>
    /// <returns>True if the species has a regional form in SV. 若物种在 SV 中有地区形态则返回 true。</returns>
    private static bool IsRegionalSV(Species s) => s is Tauros or Wooper;
    
    /// <summary>
    /// Checks if a species has a regional form in Legends: Arceus.
    /// 检查物种是否在传说阿尔宙斯中有地区形态（洗翠形态）。
    /// </summary>
    /// <param name="s">Species to check. 要检查的物种。</param>
    /// <returns>True if the species has a Hisuian form. 若物种有洗翠形态则返回 true。</returns>
    private static bool IsRegionalLA(Species s) => s is Growlithe or Arcanine or Voltorb or Electrode or Typhlosion or Qwilfish or Sneasel or Samurott or Lilligant or Zorua or Zoroark or Braviary or Sliggoo or Goodra or Avalugg or Decidueye;
    
    /// <summary>
    /// Checks if a species has a regional form in Sword/Shield.
    /// 检查物种是否在剑/盾中有地区形态（伽勒尔形态）。
    /// </summary>
    /// <param name="s">Species to check. 要检查的物种。</param>
    /// <returns>True if the species has a Galarian form. 若物种有伽勒尔形态则返回 true。</returns>
    private static bool IsRegionalSH(Species s) => s is Meowth or Slowpoke or Ponyta or Rapidash or Slowbro or Slowking or Farfetchd or Weezing or MrMime or Articuno or Moltres or Zapdos or Corsola or Zigzagoon or Linoone or Darumaka or Darmanitan or Yamask or Stunfisk;
    
    /// <summary>
    /// Checks if a species has a regional form in Sun/Moon.
    /// 检查物种是否在日/月中有地区形态（阿罗拉形态）。
    /// </summary>
    /// <param name="s">Species to check. 要检查的物种。</param>
    /// <returns>True if the species has an Alolan form. 若物种有阿罗拉形态则返回 true。</returns>
    private static bool IsRegionalSM(Species s) => s is Rattata or Raticate or Raichu or Sandshrew or Sandslash or Vulpix or Ninetales or Diglett or Dugtrio or Meowth or Persian or Geodude or Graveler or Golem or Grimer or Muk or Marowak;

    /// <summary>
    /// Gets the base form for a species based on regional form availability in the save file's game version.
    /// 根据存档游戏版本中的地区形态可用性获取物种的基础形态。
    /// 对于有地区形态的物种，返回对应的地区形态索引；否则返回原始形态。
    /// </summary>
    /// <param name="s">Species to get base form for. 要获取基础形态的物种。</param>
    /// <param name="f">Current form index. 当前形态索引。</param>
    /// <param name="sav">Trainer information containing game version. 包含游戏版本的训练家信息。</param>
    /// <returns>The base form index for the species. 物种的基础形态索引。</returns>
    public static byte GetBaseForm(Species s, byte f, ITrainerInfo sav)
    {
        var HasRegionalForm = sav.Version switch
        {
            GameVersion.VL or GameVersion.SL => IsRegionalSV(s),
            GameVersion.PLA => IsRegionalLA(s),
            GameVersion.SH or GameVersion.SW => IsRegionalSH(s),
            GameVersion.SN or GameVersion.MN or GameVersion.UM or GameVersion.US => IsRegionalSM(s),
            _ => false,
        };
        if (HasRegionalForm)
        {
            if (sav.Version is GameVersion.SW or GameVersion.SH && s is Slowbro or Meowth or Darmanitan)
                return 2;
            return 1;
        }

        return f;
    }

    /// <summary>
    /// Adds a PKM to the living dex by generating a random encounter.
    /// 通过生成随机遭遇将 PKM 添加到活图鉴。
    /// 支持第1世代到第2世代的转换（用于 VC 传输场景）。
    /// </summary>
    /// <param name="sav">Save file context. 存档文件上下文。</param>
    /// <param name="tr">Trainer information. 训练家信息。</param>
    /// <param name="species">Species ID to generate. 要生成的物种ID。</param>
    /// <param name="form">Form to generate. 要生成的形态。</param>
    /// <param name="shiny">Whether to generate as shiny. 是否生成为闪光。</param>
    /// <param name="alpha">Whether to generate as Alpha (PLA/ZA). 是否生成为头目（PLA/ZA）。</param>
    /// <returns>Generated PKM, or null if generation failed. 生成的 PKM，若生成失败则返回 null。</returns>
    private static PKM? AddPKM(ITrainerInfo sav, ITrainerInfo tr, ushort species, byte form, LivingDexConfig cfg, LivingDexCustomShowdownBuild? customBuild, ITrainerInfo? trainerOverride = null, bool allowFixedTrainer = false)
    {
        // Normal Living Dex generation should create the encounter with the selected
        // Living Dex trainer. Explicit transfer/source overrides remain authoritative.
        var encounterTrainer = trainerOverride ?? tr;
        // Fixed NPC trades/gifts have their own origin/history by design. Do not let
        // the normal self-ID path select one merely because it has a higher encounter
        // priority than a wild encounter. Egg encounters remain valid sources when
        // their origin trainer is the current self-ID.
        var rejectFixedTrainer = APILegality.UseTrainerData && trainerOverride is null && !allowFixedTrainer;
        if (sav.GetRandomEncounter(species, form, cfg, customBuild, encounterTrainer, tr, rejectFixedTrainer, out var pk) && pk is { Species: not 0 })
        {
            pk.Heal();
            return pk;
        }

        // If we didn't get an encounter, we still need to consider a Gen1->Gen2 trade.
        // 如果未获得遭遇，仍需考虑第1世代到第2世代的交易场景
        if (sav is not { Generation: 2 })
            return null;

        var languageTrainer = tr;
        tr = new SimpleTrainerInfo(GameVersion.YW) { Language = tr.Language, OT = tr.OT, TID16 = tr.TID16 };
        var enc = tr.GetRandomEncounter(species, form, cfg, customBuild, trainerOverride, languageTrainer, rejectFixedTrainer, out var pkm);
        if (enc && pkm is PK1 pk1)
            return pk1.ConvertToPK2();
        return null;
    }

    public static bool GetRandomEncounter(this ITrainerInfo tr, ushort species, byte form, bool shiny, bool alpha, out PKM? pk)
        => tr.GetRandomEncounter(species, form, shiny, alpha, false, out pk);

    public static bool GetRandomEncounter(this ITrainerInfo tr, ushort species, byte form, bool shiny, bool alpha, bool useRecommendedBattleBuild, out PKM? pk)
        => tr.GetRandomEncounter(species, form, new LivingDexConfig
        {
            SetShiny = shiny,
            SetAlpha = alpha,
            UseRecommendedBattleBuild = useRecommendedBattleBuild,
        }, null, out pk);

    private static bool GetRandomEncounter(this ITrainerInfo tr, ushort species, byte form, LivingDexConfig cfg, LivingDexCustomShowdownBuild? customBuild, out PKM? pk)
        => tr.GetRandomEncounter(species, form, cfg, customBuild, null, null, false, out pk);

    private static bool GetRandomEncounter(this ITrainerInfo tr, ushort species, byte form, LivingDexConfig cfg, LivingDexCustomShowdownBuild? customBuild, ITrainerInfo? trainerOverride, ITrainerInfo? languageTrainer, bool rejectFixedTrainer, out PKM? pk)
    {
        var blank = GetLivingDexBlank(tr);
        pk = GetRandomEncounter(blank, tr, species, form, cfg, customBuild, trainerOverride, languageTrainer, rejectFixedTrainer);
        if (pk is null)
            return false;

        pk = EntityConverter.ConvertToType(pk, blank.GetType(), out _);
        return pk is not null;
    }

    /// <summary>
    /// Gets a legal <see cref="PKM"/> from a random in-game encounter's data.
    /// 从随机的游戏内遭遇数据获取合法的 <see cref="PKM"/>。
    /// 处理特殊物种（如 Meowstic、Indeedee、Keldeo、Zygarde 等）的特殊逻辑。
    /// </summary>
    /// <param name="blank">Template data that will have its properties modified. 将被修改属性的模板数据。</param>
    /// <param name="tr">Trainer Data to use in generating the encounter. 用于生成遭遇的训练家数据。</param>
    /// <param name="species">Species ID to generate. 要生成的物种ID。</param>
    /// <param name="form">Form to generate; if left null, picks first encounter. 要生成的形态；若为 null 则选择第一个遭遇。</param>
    /// <param name="shiny">Whether to generate as shiny. 是否生成为闪光。</param>
    /// <param name="alpha">Whether to generate as Alpha. 是否生成为头目。</param>
    /// <returns>Result legal pkm, null if data should be ignored. 合法的 PKM 结果，若应忽略数据则返回 null。</returns>
    private static PKM? GetRandomEncounter(PKM blank, ITrainerInfo tr, ushort species, byte form, LivingDexConfig cfg, LivingDexCustomShowdownBuild? customBuild, ITrainerInfo? trainerOverride = null, ITrainerInfo? languageTrainer = null, bool rejectFixedTrainer = false)
    {
        if (IsImpossibleGBUnownForm(blank, species, form))
            return null;

        blank.Species = species;
        blank.Gender = blank.GetSaneGender();
        if (species is ((ushort)Meowstic) or ((ushort)Indeedee))
        {
            blank.Gender = form;
            blank.Form = blank.Gender;
        }
        else
        {
            blank.Form = form;
        }

        var item = GetFormSpecificItem(tr.Version, tr.Generation, blank.Species, blank.Form);
        if (item is not null)
            blank.HeldItem = (int)item;

        if (blank is { Species: (ushort)Keldeo, Form: 1 })
            blank.Move1 = (ushort)Move.SecretSword;

        if (blank.GetIsFormInvalid(tr.Generation,tr.Context, blank.Form))
            return null;

        var baseSetText = GetShowdownFirstLine(blank);
        var stages = GetLivingDexFallbackStages(cfg, customBuild, tr.Context);
        if (cfg.UseLivingDexMinimumLevel && cfg.LivingDexMinimumLevelPriority == LivingDexMinimumLevelPriority.PreferMinimumLevel)
        {
            foreach (var requestedLevel in GetLivingDexLevelCandidates(cfg))
            {
                foreach (var stage in stages)
                {
                    var pk = TryGenerateLivingDexCandidate(baseSetText, blank, tr, cfg, customBuild, stage, requestedLevel, trainerOverride, languageTrainer, rejectFixedTrainer);
                    if (pk is not null)
                        return pk;
                }
            }

            return null;
        }

        foreach (var stage in stages)
        {
            foreach (var requestedLevel in GetLivingDexLevelCandidates(cfg))
            {
                var pk = TryGenerateLivingDexCandidate(baseSetText, blank, tr, cfg, customBuild, stage, requestedLevel, trainerOverride, languageTrainer, rejectFixedTrainer);
                if (pk is not null)
                    return pk;
            }
        }

        return null;
    }

    private static ReadOnlySpan<LivingDexBuildFallbackStage> GetLivingDexFallbackStages(LivingDexConfig cfg, LivingDexCustomShowdownBuild? customBuild, EntityContext context)
    {
        if (!cfg.UseRecommendedBattleBuild && customBuild is null)
            return [LivingDexBuildFallbackStage.FullBuild];

        // Every fallback stage invokes the legacy legalization engine again. On
        // Gen 7, a requested battle build can make an impossible encounter spend
        // the full legalization timeout at each stage. Keep the useful stages,
        // but do not multiply a USUM target into six full searches.
        if (context is EntityContext.Gen7)
        {
            return
            [
                LivingDexBuildFallbackStage.FullBuild,
                LivingDexBuildFallbackStage.WithoutMoves,
                LivingDexBuildFallbackStage.WithoutCompetitiveStats,
            ];
        }

        return
        [
            LivingDexBuildFallbackStage.FullBuild,
            LivingDexBuildFallbackStage.WithoutMoves,
            LivingDexBuildFallbackStage.WithoutHeldItem,
            LivingDexBuildFallbackStage.WithoutAbility,
            LivingDexBuildFallbackStage.WithoutCompetitiveStats,
            LivingDexBuildFallbackStage.WithoutVersionFilters,
        ];
    }

    private static IEnumerable<byte?> GetLivingDexLevelCandidates(LivingDexConfig cfg)
    {
        if (!cfg.UseLivingDexMinimumLevel)
        {
            yield return null;
            yield break;
        }

        for (byte level = 1; level <= 100; level++)
            yield return level;
    }

    private static PKM? TryGenerateLivingDexCandidate(
        string baseSetText,
        PKM blank,
        ITrainerInfo tr,
        LivingDexConfig cfg,
        LivingDexCustomShowdownBuild? customBuild,
        LivingDexBuildFallbackStage stage,
        byte? requestedLevel,
        ITrainerInfo? trainerOverride = null,
        ITrainerInfo? languageTrainer = null,
        bool rejectFixedTrainer = false)
    {
        var template = GetLivingDexBlank(tr);
        var setText = CreateLivingDexSetText(baseSetText, blank, template, tr, cfg, customBuild, stage, requestedLevel);
        var stageCfg = stage >= LivingDexBuildFallbackStage.WithoutMoves
            ? cfg with { UseRecommendedBattleMoves = false }
            : cfg;
        if (stage >= LivingDexBuildFallbackStage.WithoutCompetitiveStats)
        {
            stageCfg = stageCfg with
            {
                UseRecommendedBattleNature = false,
                UseRecommendedBattleIVs = false,
                UseRecommendedBattleEVs = false,
            };
        }
        var stageBuild = stage >= LivingDexBuildFallbackStage.WithoutMoves && customBuild is not null
            ? customBuild with { HasMoves = false }
            : customBuild;
        var set = CreateLivingDexTemplate(setText, stageCfg, stageBuild);
        // RegenSet.Default is shared by templates without explicit instructions. Never
        // mutate it to carry the self-ID language; keep explicit Showdown language authoritative.
        bool hasExplicitLanguage = !ReferenceEquals(set.Regen, RegenSet.Default) && set.Regen.Extra.Language is not null;
        template.ApplySetDetails(set);
        var t = template.Clone();
        var almres = TryAPIConvertLivingDex(tr, set, t, trainerOverride, rejectFixedTrainer);
        if (almres.Status != LegalizationResult.Regenerated)
        {
            if (stage != LivingDexBuildFallbackStage.FullBuild)
                Debug.WriteLine($"Living Dex fallback {stage} failed for {GameInfo.Strings.Species[blank.Species]}:{blank.Form} at level {requestedLevel?.ToString() ?? "default"}.");
            return null;
        }

        var pk = almres.Created;
        if (!hasExplicitLanguage)
            pk = ApplyLivingDexLanguageFallback(pk, languageTrainer ?? tr);

        if (stage != LivingDexBuildFallbackStage.FullBuild)
            Debug.WriteLine($"Living Dex fallback {stage} succeeded for {GameInfo.Strings.Species[blank.Species]}:{blank.Form} at level {requestedLevel?.ToString() ?? "default"}.");
        return pk;
    }

    private static PKM ApplyLivingDexLanguageFallback(PKM pk, ITrainerInfo trainer)
    {
        // Language is a source-trainer attribute here, not a replacement for the
        // current handler. Apply it only when the resulting entity remains legal.
        var language = (LanguageID)trainer.Language;
        if (language is LanguageID.None or LanguageID.UNUSED_6 || pk.Language == (int)language)
            return pk;

        var clone = pk.Clone();
        bool isNicknamed = clone.IsNicknamed;
        clone.Language = (int)language;
        if (!isNicknamed)
            clone.ClearNickname();
        clone.RefreshChecksum();
        return new LegalityAnalysis(clone).Valid ? clone : pk;
    }

    private static bool IsImpossibleGBUnownForm(PKM blank, ushort species, byte form) =>
        blank is GBPKM && species == (ushort)Unown && form >= 26;

    private static int GetBoundedLivingDexTimeout(int timeout) =>
        timeout <= 0 ? LivingDexTimeoutSeconds : Math.Min(timeout, LivingDexTimeoutSeconds);

    private static PKM GetLivingDexBlank(ITrainerInfo tr)
    {
        var blank = EntityBlank.GetBlank(tr);
        if (blank.Version == GameVersion.Any)
            blank.Version = tr.Version.IsValidSavedVersion() ? tr.Version : tr.Version.GetSingleVersion();
        return blank;
    }

    private static APILegality.AsyncLegalizationResult TryAPIConvertLivingDex(ITrainerInfo tr, IBattleTemplate set, PKM template, ITrainerInfo? trainerOverride = null, bool rejectFixedTrainer = false)
    {
        LegalizationResult status;
        bool isEggRequest = set is RegenTemplate rs &&
            (rs.Regen.Extra.Egg || (rs.Regen.Batch?.Instructions?.Any(i => i.PropertyName == "IsEgg" && i.PropertyValue.Equals("True", StringComparison.OrdinalIgnoreCase)) == true));

        try
        {
            var res = isEggRequest
                ? tr.GenerateEgg((RegenTemplate)set, out status)
                : tr.GetLegalFromTemplate(template, set, out status, trainerOverride: trainerOverride, rejectFixedTrainer: rejectFixedTrainer);

            var result = new APILegality.AsyncLegalizationResult(res ?? template, status);
            if (result.Status == LegalizationResult.Regenerated)
                result.Created.SetAllTrainerData(tr);
            return result;
        }
        catch (MissingMethodException)
        {
            return new APILegality.AsyncLegalizationResult(template, LegalizationResult.VersionMismatch);
        }
    }

    private static string CreateLivingDexSetText(
        string baseSetText,
        PKM blank,
        PKM template,
        ITrainerInfo tr,
        LivingDexConfig cfg,
        LivingDexCustomShowdownBuild? customBuild,
        LivingDexBuildFallbackStage stage,
        byte? requestedLevel)
    {
        var stageBaseText = stage >= LivingDexBuildFallbackStage.WithoutHeldItem
            ? RemoveHeldItemFromFirstLine(baseSetText)
            : baseSetText;
        var setText = customBuild is null ? stageBaseText : GetCustomShowdownText(customBuild, stageBaseText, cfg, blank.Species, blank.Form);

        if (blank.Species == (ushort)Zygarde && blank.Form == 2)
            setText += "-C";
        if (blank.Species == (ushort)Zygarde && blank.Form == 3)
            setText += "-50%-C";

        if (requestedLevel is not null)
            setText = ApplyLivingDexLevelOverride(setText, requestedLevel.Value);

        setText = ApplyLivingDexFallbackStage(setText, stage);
        bool requireShiny = cfg.SetShiny == true && !IsLivingDexShinyLocked(tr, blank.Species, blank.Form);
        if (requireShiny && !(tr.Generation == 6 && blank.Species == (ushort)Vivillon && blank.Form == 18))
            setText += Environment.NewLine + "Shiny: Yes";

        var stageCfg = stage >= LivingDexBuildFallbackStage.WithoutMoves
            ? cfg with { UseRecommendedBattleMoves = false }
            : cfg;
        if (stage >= LivingDexBuildFallbackStage.WithoutCompetitiveStats)
        {
            stageCfg = stageCfg with
            {
                UseRecommendedBattleNature = false,
                UseRecommendedBattleIVs = false,
                UseRecommendedBattleEVs = false,
            };
        }
        var stageBuild = stage >= LivingDexBuildFallbackStage.WithoutMoves && customBuild is not null
            ? customBuild with { HasMoves = false }
            : customBuild;
        if (stageCfg.UseRecommendedBattleBuild)
            setText = AddRecommendedBattleBuild(setText, blank, stageCfg, stageBuild);

        setText = ApplyRequiredLivingDexFormDetails(setText, blank);

        if (template is IAlphaReadOnly && cfg.SetAlpha && tr.Version >= GameVersion.PLA)
            setText += Environment.NewLine + "Alpha: Yes";
        return setText;
    }

    private static string ApplyRequiredLivingDexFormDetails(string setText, PKM blank)
    {
        // Showdown represents Rockruff's Dusk form through Own Tempo, not a
        // species-form suffix. GetShowdownFirstLine intentionally keeps only
        // the species line, so restore this form-defining ability after build
        // fallbacks (which may otherwise remove all Ability lines).
        if (blank.Species != (ushort)Rockruff || blank.Form != 1)
            return setText;

        var lines = setText
            .Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => !IsShowdownAbilityLine(line))
            .ToList();
        var abilityName = GameInfo.Strings.Ability[(int)Ability.OwnTempo];
        lines.Add($"Ability: {abilityName}");
        return string.Join(Environment.NewLine, lines);
    }

    private static bool IsShowdownAbilityLine(ReadOnlySpan<char> line)
    {
        var trimmed = line.TrimStart();
        return trimmed.StartsWith("Ability:", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith(".Ability=", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith(".AbilityNumber=", StringComparison.OrdinalIgnoreCase);
    }

    private static string ApplyLivingDexFallbackStage(string setText, LivingDexBuildFallbackStage stage)
    {
        if (stage == LivingDexBuildFallbackStage.FullBuild)
            return setText;

        var lines = setText
            .Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToArray();
        for (int i = 0; i < lines.Length; i++)
        {
            if (i == 0 && stage >= LivingDexBuildFallbackStage.WithoutHeldItem)
                lines[i] = RemoveHeldItemFromFirstLine(lines[i]);
        }

        return string.Join(Environment.NewLine, lines.Where(line => ShouldKeepLivingDexFallbackLine(line, stage)));
    }

    private static string ApplyLivingDexLevelOverride(string setText, byte level)
    {
        var lines = setText
            .Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToArray();
        if (lines.Length == 0)
            return $"Level: {level}";

        var filtered = lines
            .Skip(1)
            .Where(line => !IsShowdownLevelLine(line))
            .ToArray();

        return string.Join(Environment.NewLine, [lines[0], $"Level: {level}", .. filtered]);
    }

    private static bool ShouldKeepLivingDexFallbackLine(string line, LivingDexBuildFallbackStage stage)
    {
        var trimmed = line.TrimStart();
        if (stage >= LivingDexBuildFallbackStage.WithoutMoves &&
            (trimmed.StartsWith("-", StringComparison.Ordinal) || trimmed.StartsWith("–", StringComparison.Ordinal)))
            return false;
        if (stage >= LivingDexBuildFallbackStage.WithoutAbility &&
            (trimmed.StartsWith("Ability:", StringComparison.OrdinalIgnoreCase) ||
             trimmed.StartsWith(".Ability=", StringComparison.OrdinalIgnoreCase) ||
             trimmed.StartsWith(".AbilityNumber=", StringComparison.OrdinalIgnoreCase)))
            return false;
        if (stage >= LivingDexBuildFallbackStage.WithoutCompetitiveStats &&
            (trimmed.StartsWith("IVs:", StringComparison.OrdinalIgnoreCase) ||
             trimmed.StartsWith("EVs:", StringComparison.OrdinalIgnoreCase) ||
             trimmed.EndsWith(" Nature", StringComparison.OrdinalIgnoreCase)))
            return false;
        if (stage >= LivingDexBuildFallbackStage.WithoutVersionFilters &&
            (trimmed.StartsWith(".Version=", StringComparison.OrdinalIgnoreCase) ||
             trimmed.StartsWith("~ Version=", StringComparison.OrdinalIgnoreCase) ||
             trimmed.StartsWith("~Version=", StringComparison.OrdinalIgnoreCase)))
            return false;
        return true;
    }

    private static string RemoveHeldItemFromFirstLine(string line)
    {
        var itemIndex = line.IndexOf(" @ ", StringComparison.Ordinal);
        return itemIndex < 0 ? line : line[..itemIndex];
    }

    private static RegenTemplate CreateLivingDexTemplate(string setText, LivingDexConfig cfg, LivingDexCustomShowdownBuild? customBuild)
    {
        var set = new RegenTemplate(new ShowdownSet(setText)) { Nickname = string.Empty };
        if (cfg.UseRecommendedBattleBuild && !cfg.UseRecommendedBattleIVs && customBuild is not { HasIVs: true })
            Array.Fill(set.IVs, -1);
        return set;
    }

    private static LivingDexCustomShowdownBuild? FindCustomShowdownBuild(
        IReadOnlyDictionary<(ushort Species, byte Form), LivingDexCustomShowdownBuild> builds,
        ushort species, byte form) =>
        builds.TryGetValue((species, form), out var build) ? build : null;

    private static string GetCustomShowdownText(LivingDexCustomShowdownBuild customBuild, string fallbackFirstLine, LivingDexConfig cfg, ushort species, byte form)
    {
        var lines = customBuild.Set.Text
            .Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line =>
            {
                if (cfg.SetShiny is null)
                    return true;

                if (!IsShowdownShinyLine(line))
                    return true;

                Debug.WriteLine($"Living Dex custom build for {GameInfo.Strings.Species[species]}:{form} ignored custom Shiny line because the global shiny preference is explicitly set to {cfg.SetShiny}.");
                return false;
            })
            .ToArray();
        return lines.Length == 0 ? fallbackFirstLine : string.Join(Environment.NewLine, lines);
    }

    private static bool IsShowdownShinyLine(ReadOnlySpan<char> line) =>
        line.TrimStart().StartsWith("Shiny:", StringComparison.OrdinalIgnoreCase);

    private static bool IsShowdownLevelLine(ReadOnlySpan<char> line) =>
        line.TrimStart().StartsWith("Level:", StringComparison.OrdinalIgnoreCase);

    private static bool IsLivingDexShinyLocked(ITrainerInfo tr, ushort species, byte form) =>
        SimpleEdits.IsShinyLockedSpeciesForm(species, form) ||
        (tr.Context is EntityContext.Gen1 or EntityContext.Gen2) && species == (ushort)Mew ||
        tr.Context == EntityContext.Gen1 && species == (ushort)Jynx ||
        tr.Context == EntityContext.Gen2 && species == (ushort)Unown && form is not (8 or 21) ||
        tr.Context == EntityContext.Gen3 && species == (ushort)Celebi ||
        (tr.Context is EntityContext.Gen4 or EntityContext.Gen5 or EntityContext.Gen6) && species == (ushort)Celebi ||
        tr.Context == EntityContext.Gen5 && (species == (ushort)Reshiram || species == (ushort)Zekrom) ||
        tr.Context == EntityContext.Gen6 && species == (ushort)Zygarde ||
        // The embedded shiny Gen 7 Zygarde gift is 50% form; 10% has only locked encounters.
        tr.Context == EntityContext.Gen7 && species == (ushort)Zygarde && form == 1 ||
        (tr.Context is EntityContext.Gen4 or EntityContext.Gen5) && species == (ushort)Arceus ||
        (tr.Context is EntityContext.Gen5 or EntityContext.Gen6 or EntityContext.Gen7) && species == (ushort)Meloetta ||
        FormInfo.IsTotemForm(species, form, tr.Context) ||
        tr.Context == EntityContext.Gen7 && species == (ushort)Zeraora ||
        tr.Context == EntityContext.Gen7b && species == (ushort)Pikachu && form == 8 ||
        tr.Context == EntityContext.Gen7b && species == (ushort)Eevee && form == 1 ||
        tr.Context == EntityContext.Gen7b && species == (ushort)Mew ||
        tr.Context == EntityContext.Gen9a && (species == (ushort)Meloetta || species == (ushort)Floette && form == 5) ||
        species == (ushort)Vivillon && form is 18 or 19;

    private static string GetShowdownFirstLine(PKM pk)
    {
        var text = new ShowdownSet(pk).Text;
        int index = text.IndexOf('\r');
        if (index < 0)
            index = text.IndexOf('\n');
        return index >= 0 ? text[..index] : text;
    }

    private static string AddRecommendedBattleBuild(string setText, PKM pk, LivingDexConfig cfg, LivingDexCustomShowdownBuild? customBuild)
    {
        var profile = LivingDexRecommendedBuild.GetProfile(pk);
        var builder = new System.Text.StringBuilder(setText);
        if (cfg.UseRecommendedBattleEVs && customBuild is not { HasEVs: true })
            builder.AppendLine().Append("EVs: ").Append(profile.GetEVLine());
        if (cfg.UseRecommendedBattleIVs && customBuild is not { HasIVs: true })
            builder.AppendLine().Append("IVs: ").Append(profile.GetIVLine());
        if (cfg.UseRecommendedBattleNature && customBuild is not { HasNature: true })
            builder.AppendLine().Append(profile.Nature).Append(" Nature");

        if (cfg.UseRecommendedBattleMoves && customBuild is not { HasMoves: true })
        {
            Span<ushort> moves = stackalloc ushort[4];
            pk.GetMoveSet(moves);
            var moveNames = GameInfo.GetStrings("en").Move;
            foreach (var move in moves)
            {
                if (move == 0)
                    continue;

                builder.AppendLine().Append("- ").Append(moveNames[move]);
            }
        }

        return builder.ToString();
    }

    private sealed record LivingDexCustomShowdownBuild(
        ShowdownSet Set,
        bool HasNature,
        bool HasIVs,
        bool HasEVs,
        bool HasMoves)
    {
        public static IReadOnlyDictionary<(ushort Species, byte Form), LivingDexCustomShowdownBuild> Parse(string? text)
        {
            var result = new Dictionary<(ushort Species, byte Form), LivingDexCustomShowdownBuild>();
            if (string.IsNullOrWhiteSpace(text))
                return result;
            var memory = text.AsMemory();
            var start = 0;
            while (start < memory.Length)
            {
                var slice = memory[start..];
                var set = ShowdownParsing.GetShowdownSet(slice.Span, out var length);
                if (length <= 0)
                    break;

                var block = slice[..Math.Min(length, slice.Length)].ToString();
                start += length;
                if (set.Species == 0)
                    continue;

                if (set.InvalidLines.Count != 0)
                {
                    Debug.WriteLine($"Skipping custom Living Dex Showdown set for species {set.Species}: {set.InvalidLines.Count} invalid line(s).");
                    continue;
                }

                // Preserve the former linear lookup's first valid set precedence.
                var key = (set.Species, set.Form);
                if (result.ContainsKey(key))
                    continue;
                var lines = GetLines(block);
                result.Add(key, new LivingDexCustomShowdownBuild(
                    set,
                    lines.Any(line => line.EndsWith(" Nature", StringComparison.OrdinalIgnoreCase)),
                    lines.Any(line => line.StartsWith("IVs:", StringComparison.OrdinalIgnoreCase)),
                    lines.Any(line => line.StartsWith("EVs:", StringComparison.OrdinalIgnoreCase)),
                    lines.Any(line => line.StartsWith("-", StringComparison.Ordinal) || line.StartsWith("–", StringComparison.Ordinal))));
            }

            return result;
        }

        private static string[] GetLines(string block) =>
            block.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static bool IsRequestedDexResult(PKM? pk, ushort species, byte form, bool requireExactForm) =>
        pk is not null &&
        pk.Species == species &&
        (!requireExactForm || pk.Form == form);

    private static PKM? TryGenerateRequestedPKM(ITrainerInfo sav, ITrainerInfo tr, ushort species, byte form, LivingDexConfig cfg, LivingDexCustomShowdownBuild? customBuild, out LivingDexFailureReason failureReason, out string failureReport, out LivingDexUnownSearch rngSearch)
    {
        rngSearch = default;
        string historicalFailure = string.Empty;
        if (sav.Context == EntityContext.Gen7 && cfg.SetShiny == true &&
            customBuild is null && !cfg.UseLivingDexMinimumLevel &&
            cfg.LivingDexTargetVersion == GameVersion.Any && cfg.LivingDexTargetGeneration == 0 &&
            TryGenerateGen7ShinyMythical(sav, tr, species, form, cfg, out historicalFailure) is { } historical)
        {
            failureReason = LivingDexFailureReason.None;
            failureReport = string.Empty;
            return historical;
        }

        var pk = TryGenerateRequestedPKMCore(sav, tr, species, form, cfg, customBuild, out failureReason, out failureReport, out rngSearch);
        // Start with the reported Gen7 workload. A legal non-shiny encounter
        // is not evidence that the entire species/form cannot be shiny.
        if (sav.Context != EntityContext.Gen7 || cfg.SetShiny != true ||
            pk is null || pk.IsShiny || IsLivingDexShinyLocked(sav, species, form))
        {
            if (pk is null && historicalFailure.Length != 0)
                failureReport += Environment.NewLine + historicalFailure;
            return pk;
        }

        failureReason = LivingDexFailureReason.ShinyRequirementFailed;
        failureReport = $"Legal non-shiny fallback rejected for shiny target {species}:{form}; source={pk.Version}.";
        if (historicalFailure.Length != 0)
            failureReport += Environment.NewLine + historicalFailure;
        return null;
    }

    private static PKM? TryGenerateRequestedPKMCore(ITrainerInfo sav, ITrainerInfo tr, ushort species, byte form, LivingDexConfig cfg, LivingDexCustomShowdownBuild? customBuild, out LivingDexFailureReason failureReason, out string failureReport, out LivingDexUnownSearch rngSearch)
    {
        rngSearch = default;
        failureReason = LivingDexFailureReason.None;
        failureReport = string.Empty;
        // Alpha is not a field in PK7. Avoid repeating an identical search
        // through the non-Alpha fallback when the destination cannot store it.
        if (sav.Context == EntityContext.Gen7 && cfg.SetAlpha)
            cfg = cfg with { SetAlpha = false };

        int generateAttempts = GetLivingDexGenerateAttempts(sav);
        bool requireShiny = cfg.SetShiny == true && !IsLivingDexShinyLocked(tr, species, form);
        if (cfg.SetShiny == true && !requireShiny)
            Debug.WriteLine($"Living Dex shiny request for {GameInfo.Strings.Species[species]}:{form} relaxed because the target is shiny locked.");

        // Native Unown has different RNG form rules in Gen3 and Gen4.
        // Only native, unconstrained shiny requests use the fast path.
        if (requireShiny && species == (ushort)Unown &&
            sav.Context is EntityContext.Gen3 or EntityContext.Gen4 &&
            customBuild is null && !cfg.UseLivingDexMinimumLevel &&
            cfg.LivingDexTargetVersion == GameVersion.Any && cfg.LivingDexTargetGeneration == 0 &&
            TryGenerateNativeClassicShinyUnown(sav, tr, form, cfg, out rngSearch) is { } nativeUnown)
            return nativeUnown;

        // Classic static Method 1 encounters can be solved from shiny PID
        // candidates instead of scanning random PID/IV frames. Restrict the
        // native shortcut to known legendary/mythical targets and native
        // origins; explicit origin overrides and custom builds keep old paths.
        if (requireShiny && sav.Context is EntityContext.Gen3 or EntityContext.Gen4 &&
            customBuild is null && !cfg.UseLivingDexMinimumLevel &&
            cfg.LivingDexTargetVersion == GameVersion.Any && cfg.LivingDexTargetGeneration == 0 &&
            TryGenerateNativeClassicShinyStatic(sav, tr, species, form, cfg) is { } native)
            return native;

        // Totem gifts are exact, shiny-locked Gen7 static encounters. Resolve
        // their actual version before generic egg/transfer/build search.
        if (sav.Context == EntityContext.Gen7 && customBuild is null &&
            !cfg.UseLivingDexMinimumLevel && cfg.LivingDexTargetVersion == GameVersion.Any &&
            cfg.LivingDexTargetGeneration is 0 or 7 &&
            FormInfo.IsTotemForm(species, form, sav.Context))
        {
            var totem = TryGenerateGen7TotemGift(sav, tr, species, form, cfg);
            if (totem is not null)
                return totem;
        }

        // ZA's shiny/Alpha encounters are seed-correlated. Keep the fast legal
        // encounter path for the full-dex workload, but apply and validate every
        // requested recommended battle field before accepting its result. The old
        // path returned this relaxed entity directly, which is why Nature/EVs/IVs
        // were missing even though the settings and diagnostic log said enabled.
        if (ShouldPreferFastZAAlphaBuild(sav, cfg, customBuild))
        {
            var relaxed = cfg with
            {
                UseRecommendedBattleBuild = false,
                UseRecommendedBattleNature = false,
                UseRecommendedBattleIVs = false,
                UseRecommendedBattleEVs = false,
                UseRecommendedBattleMoves = false,
            };
            for (int attempt = 0; attempt < generateAttempts; attempt++)
            {
                var pk = AddPKM(sav, tr, species, form, relaxed, customBuild);
                if (!IsAcceptedLivingDexResult(pk, species, form, cfg.IncludeForms, requireShiny))
                    continue;

                var built = ApplyFastRecommendedBattleBuild(pk!, cfg);
                if (built is not null)
                    return built;
            }
        }

        if (species != (ushort)Unown && ShouldPreferFastGen7RecommendedBuild(sav, cfg, customBuild))
        {
            var relaxed = cfg with
            {
                UseRecommendedBattleBuild = false,
                UseRecommendedBattleNature = false,
                UseRecommendedBattleIVs = false,
                UseRecommendedBattleEVs = false,
                UseRecommendedBattleMoves = false,
            };
            for (int attempt = 0; attempt < generateAttempts; attempt++)
            {
                var pk = AddPKM(sav, tr, species, form, relaxed, customBuild);
                if (!IsAcceptedLivingDexResult(pk, species, form, cfg.IncludeForms, requireShiny))
                    continue;

                var built = ApplyFastRecommendedBattleBuild(pk!, cfg);
                if (built is not null && IsAcceptedLivingDexResult(built, species, form, cfg.IncludeForms, requireShiny))
                    return built;
            }
        }

        // Unown has no native Gen 7 encounter data. Generate its requested form
        // from a Gen 4 source first; otherwise every form falls through the full
        // Gen 7 legalization/fallback matrix and the Living Dex appears stuck at
        // species 200 while the 28 Unown forms time out one by one.
        if (ShouldPreferFastGen7UnownTransfer(sav, species, form, customBuild))
        {
            var transfer = TryGenerateGen7UnownTransferPKM(sav, tr, species, form, cfg, requireShiny, out rngSearch);
            if (transfer is not null)
            {
                transfer = ApplyLivingDexLanguageFallback(transfer, tr);
                return transfer;
            }

            // Gen 7 has no native Unown encounter. Do not continue into the
            // generic legalization matrix here: every form would repeat the
            // full timeout and make progress appear frozen at species 200.
            failureReason = LivingDexFailureReason.NoEncounter;
            failureReport = "No compatible Gen 4 Unown encounter could be converted to a legal PK7.";
            return null;
        }

        if (ShouldPreferNativeRecommendedNature(cfg, customBuild))
        {
            using (APILegality.EnterRequestedNatureMatchPolicy(RequestedNatureMatchPolicy.NativeOnly))
            {
                for (int attempt = 0; attempt < generateAttempts; attempt++)
                {
                    var pk = AddPKM(sav, tr, species, form, cfg, customBuild);
                    if (IsAcceptedLivingDexResult(pk, species, form, cfg.IncludeForms, requireShiny) && IsNativeRecommendedNature(pk!))
                        return pk;
                }

                if (CanTryCompatibleTransferSource(sav, species, form))
                {
                    var compatibleTransfer = TryGenerateCompatibleTransferPKM(sav, tr, species, form, cfg, customBuild, requireShiny, true);
                    if (compatibleTransfer is not null)
                        return compatibleTransfer;
                }
            }
        }

        for (int attempt = 0; attempt < generateAttempts; attempt++)
        {
            var pk = AddPKM(sav, tr, species, form, cfg, customBuild);
            if (IsAcceptedLivingDexResult(pk, species, form, cfg.IncludeForms, requireShiny))
                return pk;
        }

        if (requireShiny)
        {
            var shinyBuildFallback = TryGenerateShinyBuildFallbackPKM(sav, tr, species, form, cfg, customBuild);
            if (shinyBuildFallback is not null)
            {
                Debug.WriteLine($"Living Dex shiny request for {GameInfo.Strings.Species[species]}:{form} kept shiny after relaxing the requested battle build.");
                return shinyBuildFallback;
            }

            // Legends: Arceus locks its native Arceus encounter to non-shiny, but
            // shiny Arceus from BDSP can be transferred in and changed to any plate
            // form. Prefer that legal shiny source before accepting the locked PLA
            // encounter as a non-shiny completeness fallback.
            if (sav.Context == EntityContext.Gen8a && species == (ushort)Arceus && cfg.SetAlpha != true)
            {
                var compatibleTransfer = TryGenerateCompatibleTransferPKM(sav, tr, species, form, cfg, customBuild, true);
                if (compatibleTransfer is not null)
                    return compatibleTransfer;
            }

            var nonShinyFallback = TryGenerateNonShinyFallbackPKM(sav, tr, species, form, cfg, customBuild);
            if (nonShinyFallback is not null)
            {
                if (customBuild is null && TryRecoverGBShiny(nonShinyFallback, species, form, out var gbShiny))
                    return gbShiny;

                if (sav.Context == EntityContext.Gen9a && cfg.SetAlpha != true &&
                    CanTryCompatibleTransferSource(sav, species, form) &&
                    IsGeneratedFromShinyLockedEncounter(nonShinyFallback))
                {
                    var compatibleTransfer = TryGenerateCompatibleTransferPKM(sav, tr, species, form, cfg, customBuild, true);
                    if (compatibleTransfer is not null)
                        return compatibleTransfer;
                }

                Debug.WriteLine($"Living Dex shiny request for {GameInfo.Strings.Species[species]}:{form} relaxed because no legal shiny result was produced.");
                return nonShinyFallback;
            }
        }

        if (cfg.SetAlpha)
        {
            var nonAlphaFallback = TryGenerateNonAlphaPKM(sav, tr, species, form, cfg, customBuild, requireShiny);
            if (nonAlphaFallback is not null)
            {
                Debug.WriteLine($"Living Dex alpha request for {GameInfo.Strings.Species[species]}:{form} relaxed because no legal alpha result was produced.");
                return nonAlphaFallback;
            }
        }

        if (CanTryCompatibleTransferSource(sav, species, form) &&
            !(sav.Context == EntityContext.Gen8a && species == (ushort)Arceus && cfg.SetAlpha == true))
        {
            var compatibleTransfer = TryGenerateCompatibleTransferPKM(sav, tr, species, form, cfg, customBuild, requireShiny);
            if (compatibleTransfer is not null)
                return compatibleTransfer;
        }

        var coreFallback = TryGenerateCoreLivingEntry(tr, species, form, cfg.IncludeForms);
        if (coreFallback is not null && customBuild is null)
            coreFallback = ApplyLivingDexLanguageFallback(coreFallback, tr);
        if (IsAcceptedLivingDexResult(coreFallback, species, form, cfg.IncludeForms, requireShiny))
            return coreFallback;
        if (requireShiny && customBuild is null && coreFallback is not null &&
            TryRecoverGBShiny(coreFallback, species, form, out var gbCoreShiny))
            return gbCoreShiny;
        if (requireShiny && IsAcceptedLivingDexResult(coreFallback, species, form, cfg.IncludeForms, false) &&
            IsGeneratedFromShinyLockedEncounter(coreFallback!))
        {
            Debug.WriteLine($"Living Dex core fallback for {GameInfo.Strings.Species[species]}:{form} accepted as non-shiny because the resolved encounter is shiny locked.");
            return coreFallback;
        }
        if (requireShiny && IsAcceptedLivingDexResult(coreFallback, species, form, cfg.IncludeForms, false))
        {
            Debug.WriteLine($"Living Dex core fallback for {GameInfo.Strings.Species[species]}:{form} accepted as legal non-shiny after shiny generation attempts failed.");
            return coreFallback;
        }

        if (coreFallback is not null)
            Debug.WriteLine($"Living Dex core fallback rejected for {GameInfo.Strings.Species[species]}:{form} because it did not satisfy requested shiny/legal constraints.");
        (failureReason, failureReport) = ClassifyRejectedLivingDexResult(coreFallback, species, form, cfg.IncludeForms, requireShiny);
        return null;
    }

    private static int GetLivingDexGenerateAttempts(ITrainerInfo sav) =>
        sav.Context is EntityContext.Gen7 or EntityContext.Gen9a ? 1 : LivingDexGenerateAttempts;

    private static (LivingDexFailureReason Reason, string Report) ClassifyRejectedLivingDexResult(PKM? pk, ushort species, byte form, bool requireExactForm, bool requireShiny)
    {
        if (pk is null)
            return (LivingDexFailureReason.NoEncounter, "No encounter candidate was produced by legalization or the core fallback.");
        if (pk.Species != species || (requireExactForm && pk.Form != form))
            return (LivingDexFailureReason.FormMismatch, $"Fallback returned Species={pk.Species}, Form={pk.Form}; requested Species={species}, Form={form}.");
        var analysis = new LegalityAnalysis(pk);
        var report = analysis.Report();
        if (!analysis.Valid)
            return (LivingDexFailureReason.LegalityAnalysisInvalid, report);
        if (requireShiny && !pk.IsShiny)
            return (LivingDexFailureReason.ShinyRequirementFailed, report);
        return (LivingDexFailureReason.FallbackRejected, report);
    }

    private static PKM? TryGenerateShinyBuildFallbackPKM(ITrainerInfo sav, ITrainerInfo tr, ushort species, byte form, LivingDexConfig cfg, LivingDexCustomShowdownBuild? customBuild)
    {
        var relaxed = cfg with
        {
            UseRecommendedBattleBuild = false,
            UseRecommendedBattleNature = false,
            UseRecommendedBattleIVs = false,
            UseRecommendedBattleEVs = false,
            UseRecommendedBattleMoves = false,
        };
        for (int attempt = 0; attempt < GetLivingDexGenerateAttempts(sav); attempt++)
        {
            // If self-ID-compatible encounters cannot satisfy a shiny request,
            // retry the relaxed build with fixed-trainer gifts enabled. Some
            // shiny-capable events (such as Gen 3 WISHMKR Jirachi) have an
            // immutable event OT and would otherwise be silently downgraded by
            // the later non-shiny completeness fallback.
            var pk = AddPKM(sav, tr, species, form, relaxed, customBuild, allowFixedTrainer: true);
            if (IsAcceptedLivingDexResult(pk, species, form, cfg.IncludeForms, true))
                return pk;
        }

        return null;
    }

    private static PKM? TryGenerateNonShinyFallbackPKM(ITrainerInfo sav, ITrainerInfo tr, ushort species, byte form, LivingDexConfig cfg, LivingDexCustomShowdownBuild? customBuild)
    {
        var relaxed = cfg with { SetShiny = false };
        for (int attempt = 0; attempt < GetLivingDexGenerateAttempts(sav); attempt++)
        {
            var pk = AddPKM(sav, tr, species, form, relaxed, customBuild);
            if (IsAcceptedLivingDexResult(pk, species, form, cfg.IncludeForms, false))
                return pk;
        }

        return null;
    }

    private static PKM? TryGenerateNonAlphaPKM(ITrainerInfo sav, ITrainerInfo tr, ushort species, byte form, LivingDexConfig cfg, LivingDexCustomShowdownBuild? customBuild, bool requireShiny)
    {
        var relaxed = cfg with { SetAlpha = false };
        for (int attempt = 0; attempt < GetLivingDexGenerateAttempts(sav); attempt++)
        {
            var pk = AddPKM(sav, tr, species, form, relaxed, customBuild);
            if (IsAcceptedLivingDexResult(pk, species, form, cfg.IncludeForms, requireShiny))
                return pk;
        }

        if (!requireShiny)
            return null;

        return TryGenerateNonShinyFallbackPKM(sav, tr, species, form, relaxed, customBuild);
    }

    private static bool CanTryCompatibleTransferSource(ITrainerInfo sav, ushort species, byte form)
    {
        if (sav.Context == EntityContext.Gen9a && PersonalTable.ZA.IsPresentInGame(species, form))
            return true;

        if (sav.Context == EntityContext.Gen8a && species == (ushort)Arceus && PersonalTable.LA.IsPresentInGame(species, form))
            return true;

        // Vivillon patterns are determined by the 3DS trainer's geographic data.
        // Generate a legal source in a matching region before transferring it.
        if (species is (ushort)Scatterbug or (ushort)Spewpa or (ushort)Vivillon)
            return form <= (species == (ushort)Vivillon ? Vivillon3DS.FancyFormID + 1 : Vivillon3DS.MaxWildFormID);

        // Unown is absent from Gen 7 encounter tables, but its Gen 4 forms can
        // legally be transferred into a PK7/USUM save through Bank.
        if (sav.Context is EntityContext.Gen7 && species == (ushort)Unown)
            return form < 28;

        // Sword/Shield stores these forms, but its native encounter data does not
        // expose them; Gen7 is the compatible source for the transfer.
        return species == (ushort)Zygarde && (form is 0 or 1);
    }

    // Historical shiny sources for the exact missing targets found by the
    // full USUM runtime audit. Do not reinterpret them as shiny locked.
    // Scope deliberately excludes fixed gifts, eggs, roaming encounters,
    // special chain-shiny/Pokewalker methods and non-Method-1 correlations.
    private static PKM? TryGenerateClassicStaticFromReversedSeed(IEncounterable encounter, ITrainerInfo source, Nature nature)
    {
        if (encounter.Shiny != Shiny.Random || encounter.IsEgg ||
            encounter is not (EncounterStatic3 { IsRoaming: false } or EncounterStatic4 { IsRoaming: false }) ||
            encounter.Species == (ushort)Pichu)
            return null;

        var template = encounter.ConvertToPKM(source, EncounterCriteria.Unrestricted with { Shiny = Shiny.Never });
        if (template is not (PK3 or PK4) || template.Gender != 2)
            return null;

        Span<uint> seeds = stackalloc uint[LCRNG.MaxCountSeedsPID];
        uint start = (uint)Random.Shared.Next(65536);
        uint trainerXor = (uint)template.TID16 ^ template.SID16;
        for (int i = 0; i < 8192; i++)
        {
            uint low = (start + (uint)i) & 0xFFFF;
            uint high = low ^ trainerXor ^ (uint)(i & 7);
            uint pid = (high << 16) | low;
            if (nature.IsFixed && pid % 25 != (uint)nature)
                continue;
            int count = LCRNGReversal.GetSeeds(seeds, low << 16, high << 16);
            for (int j = 0; j < count; j++)
            {
                uint seed = seeds[j];
                var candidate = template.Clone();
                candidate.PID = pid;
                uint iv1 = (LCRNG.Next3(seed) >> 16) & 0x7FFF;
                uint iv2 = (LCRNG.Next4(seed) >> 16) & 0x7FFF;
                uint iv32 = iv1 | (iv2 << 15);
                // IV32 is format-specific (PK3/PK4), not a PKM base property.
                if (candidate is PK3 pk3)
                    pk3.IV32 = (pk3.IV32 & 0xC0000000u) | iv32;
                else if (candidate is PK4 pk4)
                    pk4.IV32 = (pk4.IV32 & 0xC0000000u) | iv32;
                candidate.RefreshAbility((int)(pid & 1));
                candidate.ResetPartyStats();
                candidate.RefreshChecksum();
                if (candidate.IsShiny && (!nature.IsFixed || candidate.Nature == nature) &&
                    new LegalityAnalysis(candidate).Valid)
                    return candidate;
            }
        }
        return null;
    }

    private static PKM? TryGenerateNativeClassicShinyStatic(ITrainerInfo sav, ITrainerInfo tr, ushort species, byte form, LivingDexConfig cfg)
    {
        if (form != 0 || (Species)species is not
            (Articuno or Zapdos or Moltres or Mewtwo or Mew or Raikou or Entei or Suicune or Lugia or HoOh or
             Regirock or Regice or Registeel or Kyogre or Groudon or Rayquaza or Deoxys or
             Uxie or Mesprit or Azelf or Dialga or Palkia or Heatran or Regigigas or Giratina or Cresselia or Darkrai or Shaymin))
            return null;

        var blank = GetLivingDexBlank(sav);
        blank.Species = species;
        blank.Form = form;
        blank.Gender = blank.GetSaneGender();
        if (blank.Gender != 2)
            return null;
        var profile = LivingDexRecommendedBuild.GetProfile(blank);
        var nature = cfg.UseRecommendedBattleBuild && cfg.UseRecommendedBattleNature ? profile.Nature : Nature.Random;
        foreach (var enc in EncounterMovesetGenerator.GenerateEncounters(blank, ReadOnlyMemory<ushort>.Empty, sav.Version))
        {
            if (enc.Species != species || enc.Form != form)
                continue;
            var pk = TryGenerateClassicStaticFromReversedSeed(enc, tr, nature);
            if (pk is null || pk.Version != sav.Version)
                continue;
            pk.CurrentLevel = 100;
            if (cfg.UseRecommendedBattleBuild && cfg.UseRecommendedBattleMoves)
                pk.SetSuggestedMoves();
            if (APILegality.SetAllLegalRibbons)
                pk.SetSuggestedRibbons(new RegenTemplate(pk, pk.Format), enc, true);
            pk.Heal();
            pk.RefreshChecksum();
            if (!IsAcceptedLivingDexResult(pk, species, form, true, true))
                continue;
            if (!cfg.UseRecommendedBattleBuild)
                return pk;
            var built = ApplyFastRecommendedBattleBuild(pk, cfg);
            if (built is not null && IsAcceptedLivingDexResult(built, species, form, true, true))
                return built;
            // Historical IVs must stay tied to the Method 1 PID. Apply safe EVs
            // only; this matches the existing legal-build relaxation policy.
            var relaxed = ApplyFastGen7UnownTransferBuild(pk, cfg, profile);
            if (IsAcceptedLivingDexResult(relaxed, species, form, true, true))
                return relaxed;
        }
        return null;
    }

    private static PKM? TryGenerateGen7ShinyMythical(ITrainerInfo sav, ITrainerInfo tr, ushort species, byte form, LivingDexConfig cfg, out string failure)
    {
        failure = string.Empty;
        // Static entries copied from Core Encounters2.CelebiVC,
        // Encounters3FRLG and Encounters4DPPt. Gifts remain database-driven.
        IEncounterable? known = (Species)species switch
        {
            Celebi => new EncounterStatic2(species, 30, GameVersion.C) { Location = 14 },
            Deoxys => new EncounterStatic3(species, 30, GameVersion.FR) { Location = 187, Form = 1, FatefulEncounter = true },
            Darkrai => new EncounterStatic4(GameVersion.Pt) { Species = species, Level = 50, Location = 79, GroundTile = GroundTileAllowed.Grass },
            Shaymin => new EncounterStatic4(GameVersion.Pt) { Species = species, Level = 30, Location = 63, FatefulEncounter = true },
            _ => null,
        };
        if (known is null && species != (ushort)Genesect)
            return null;

        var destination = GetLivingDexBlank(sav);
        destination.Species = species;
        destination.Form = 0;
        destination.Gender = destination.GetSaneGender();
        destination.FatefulEncounter = true;
        var version = known?.Version ?? GameVersion.B2;
        // Gen2–5 cannot represent all modern trainer languages or long names.
        // Preserve compatible IDs and OT where representable; use a valid
        // English source trainer otherwise. Fixed gifts retain their own OT.
        var sourceOT = tr.OT.Length is > 0 and <= 7 && tr.OT.All(c => c >= 'A' && c <= 'z')
            ? tr.OT : "ALM";
        var source = new SimpleTrainerInfo(version)
        {
            OT = sourceOT, TID16 = tr.TID16, SID16 = tr.SID16,
            Language = (int)(species == (ushort)Genesect ? LanguageID.Japanese : LanguageID.English),
            Gender = tr.Gender,
        };
        IEnumerable<IEncounterable> candidates = known is not null
            ? new[] { known }
            : EncounterMovesetGenerator.GenerateEncounters(destination, source, ReadOnlyMemory<ushort>.Empty,
                GameVersion.B2, GameVersion.W2, GameVersion.B, GameVersion.W)
                .Where(enc => enc is MysteryGift && enc.Species == species && enc.Shiny.IsShiny());
        var criteria = EncounterCriteria.Unrestricted with { Shiny = Shiny.Always };
        if (known is EncounterStatic2)
        {
            // Core GetRandomDVs passes HiddenPowerType=-1 into SetTypeGB,
            // overwriting the shiny DV bits and falling back to random DVs.
            // Supply one of the eight naturally possible shiny Gen2 DV tuples
            // as encounter criteria instead. HP DV is derived from parity.
            int index = Random.Shared.Next(8);
            sbyte attack = (sbyte)(2 + (index & 1) + ((index >> 1) << 2));
            criteria = criteria with
            {
                IV_HP = (sbyte)((attack & 1) << 3),
                IV_ATK = attack,
                IV_DEF = 10,
                IV_SPE = 10,
                IV_SPA = 10,
                IV_SPD = 10,
                HiddenPowerType = (sbyte)(((attack & 3) << 2) | 2),
            };
        }
        foreach (var encounter in candidates)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                PKM raw;
                try
                {
                    raw = TryGenerateClassicStaticFromReversedSeed(encounter, source, Nature.Random)
                        ?? encounter.ConvertToPKM(source, criteria);
                }
                catch (ArgumentException)
                {
                    break;
                }
                if (!raw.IsShiny)
                {
                    failure = $"Historical {encounter.Version}: source was not shiny.";
                    continue;
                }
                var pk = EntityConverter.ConvertToType(raw, destination.GetType(), out var conversion);
                if (pk is null || pk.Species != species || !pk.IsShiny)
                {
                    failure = $"Historical {encounter.Version}: transfer failed or lost shiny ({conversion}).";
                    continue;
                }

                // These stored forms can be changed in the receiving Gen7 game.
                // No PID/IV or event OT modification is performed.
                pk.Form = form;
                if (GetFormSpecificItem(sav.Version, sav.Generation, species, form) is { } item)
                    pk.HeldItem = item;
                if (pk is IHandlerUpdate handler)
                    handler.UpdateHandler(sav);
                if (species == (ushort)Shaymin && form == 1)
                {
                    // Land and Sky forms have different first abilities.
                    // A form assignment alone leaves Natural Cure on Sky.
                    pk.RefreshAbility(0);
                    pk.CurrentLevel = 100;
                }
                if (species == (ushort)Celebi && pk is PK7 vc &&
                    !Locale3DS.IsRegionLockedLanguageValidVC(vc.ConsoleRegion, vc.Language))
                {
                    // PK2 conversion uses RecentTrainerCache locale. The English
                    // Crystal VC source cannot originate from a Chinese-region
                    // console. Use a matching English VC transfer locale without
                    // changing the global trainer cache or the source PID/IV.
                    vc.ConsoleRegion = 1;
                    vc.Country = 49;
                    vc.Region = 7;
                    vc.Geo1_Country = vc.Country;
                    vc.Geo1_Region = vc.Region;
                }
                pk.SetSuggestedMoves();
                pk.Heal();
                pk.RefreshChecksum();
                var analysis = new LegalityAnalysis(pk);
                if (!analysis.Valid || !IsRequestedDexResult(pk, species, form, true) || !pk.IsShiny)
                {
                    failure = $"Historical {encounter.Version} / {encounter.GetType().Name}: {analysis.Report()}";
                    continue;
                }

                if (cfg.UseRecommendedBattleBuild)
                {
                    var built = ApplyFastRecommendedBattleBuild(pk, cfg);
                    if (built is not null && IsAcceptedLivingDexResult(built, species, form, true, true))
                        return built;

                    // EVs are independent of historical PID/IV and fixed gifts.
                    // Retain legal correlated nature/IV if the full build conflicts.
                    pk = ApplyFastGen7UnownTransferBuild(pk, cfg, LivingDexRecommendedBuild.GetProfile(pk));
                }
                return pk;
            }
        }
        return null;
    }

    private static PKM? TryGenerateGen7UnownTransferPKM(ITrainerInfo sav, ITrainerInfo tr, ushort species, byte form, LivingDexConfig cfg, bool requireShiny, out LivingDexUnownSearch rngSearch)
    {
        rngSearch = default;
        var destinationBlank = GetLivingDexBlank(sav);
        destinationBlank.Species = species;
        destinationBlank.Form = form;
        destinationBlank.Gender = destinationBlank.GetSaneGender();
        var recommended = LivingDexRecommendedBuild.GetProfile(destinationBlank);
        var criteria = EncounterCriteria.Unrestricted with
        {
            Form = (sbyte)form,
            Nature = cfg.UseRecommendedBattleBuild && cfg.UseRecommendedBattleNature ? recommended.Nature : Nature.Random,
            Shiny = requireShiny ? Shiny.Always : Shiny.Random,
        };

        // Living Dex targets are generated in parallel. Do not temporarily mutate
        // APILegality.PriorityOrder here: another target could observe the Gen 4
        // order while it is trying to resolve its own native encounter.
        foreach (var source in GetGen4UnownTransferSources(tr))
        {
            if (source.Generation != 4)
                continue;

            // Generate directly from the Gen 4 encounter tables. Calling
            // AddPKM(source, ...) here would re-enter the generic legalizer and
            // spend the configured timeout for every one of Unown's forms.
            foreach (var encounter in EncounterMovesetGenerator.GenerateEncounters(
                         destinationBlank,
                         ReadOnlyMemory<ushort>.Empty,
                         source.Version))
            {
                if (encounter.Generation != 4 || encounter.Species != species || encounter is not IEncounterConvertible convertible)
                    continue;

                PKM sourcePKM;
                bool reversed = false;
                try
                {
                    PK4? fast = null;
                    if (requireShiny && encounter is EncounterSlot4 slot)
                    {
                        fast = TryGenerateShinyUnownFromReversedSeed(slot, source, form, criteria, out int searched);
                        rngSearch = rngSearch with
                        {
                            ReverseSlots = rngSearch.ReverseSlots + (searched > 0 ? 1 : 0),
                            CandidatePids = rngSearch.CandidatePids + searched,
                        };
                    }
                    reversed = fast is not null;
                    if (!reversed)
                        rngSearch = rngSearch with { RandomFallbackCalls = rngSearch.RandomFallbackCalls + 1 };
                    sourcePKM = fast is not null ? fast : convertible.ConvertToPKM(source, criteria);
                }
                catch (ArgumentException)
                {
                    continue;
                }

                var converted = EntityConverter.ConvertToType(sourcePKM, destinationBlank.GetType(), out _);
                if (!IsRequestedDexResult(converted, species, form, true))
                    continue;
                var validConverted = converted!;
                if (validConverted is IHandlerUpdate handler)
                    handler.UpdateHandler(sav);
                validConverted.Heal();
                if (IsAcceptedLivingDexResult(validConverted, species, form, true, requireShiny))
                {
                    validConverted = ApplyFastGen7UnownTransferBuild(validConverted, cfg, recommended);
                    rngSearch = rngSearch with { AcceptedReverse = reversed };
                    Debug.WriteLine($"Living Dex direct Gen 4 transfer succeeded for {GameInfo.Strings.Species[species]}:{form} from {source.Version}.");
                    return validConverted;
                }
            }
        }

        return null;
    }

    // FR/LG Unown consumes the PID high half first; its form is PID-derived,
    // unlike the separate Gen4 form roll. Verify the native Method H slot.
    private static PK3? TryGenerateGen3ShinyUnownFromReversedSeed(
        EncounterSlot3 slot, ITrainerInfo source, byte form, EncounterCriteria criteria, out int searched)
    {
        searched = 0;
        if (slot.Species != (ushort)Unown || slot.Form != form ||
            slot.LevelMin != slot.LevelMax || slot.Version is not (GameVersion.FR or GameVersion.LG))
            return null;

        var template = slot.ConvertToPKM(source, EncounterCriteria.Unrestricted);
        Span<uint> seeds = stackalloc uint[LCRNG.MaxCountSeedsPID];
        // Enumerate eight shiny XOR variants per low half in a randomized
        // window. A Gen3 PID must satisfy both the form and shiny conditions.
        uint start = (uint)Random.Shared.Next(1 << 19);
        uint trainerXor = (uint)template.TID16 ^ template.SID16;
        const int maxPids = 32768;
        for (int i = 0; i < maxPids; i++)
        {
            searched++;
            uint key = (start + (uint)i) & 0x7FFFF;
            uint low = key >> 3;
            uint high = low ^ trainerXor ^ (key & 7);
            uint pid = (high << 16) | low;
            if (EntityPID.GetUnownForm3(pid) != form ||
                (criteria.Nature.IsFixed && pid % 25 != (uint)criteria.Nature))
                continue;
            // Unown Method H reverses the order of the two PID RNG calls.
            int count = LCRNGReversal.GetSeeds(seeds, high << 16, low << 16);
            for (int j = 0; j < count; j++)
            {
                uint seed = seeds[j];
                if (!MethodH.GetSeed(slot, seed, false, 2).IsValid)
                    continue;
                var candidate = (PK3)template.Clone();
                candidate.PID = pid;
                uint iv1 = (LCRNG.Next3(seed) >> 16) & 0x7FFF;
                uint iv2 = (LCRNG.Next4(seed) >> 16) & 0x7FFF;
                candidate.IV32 = (candidate.IV32 & 0xC0000000u) | iv1 | (iv2 << 15);
                candidate.RefreshAbility((int)(pid & 1));
                candidate.ResetPartyStats();
                candidate.RefreshChecksum();
                if (candidate.IsShiny && candidate.Form == form &&
                    (!criteria.Nature.IsFixed || candidate.Nature == criteria.Nature) &&
                    new LegalityAnalysis(candidate).Valid)
                    return candidate;
            }
        }
        return null;
    }

    private static PKM? TryGenerateNativeClassicShinyUnown(
        ITrainerInfo sav, ITrainerInfo tr, byte form, LivingDexConfig cfg, out LivingDexUnownSearch search)
    {
        search = default;
        if (sav.Context == EntityContext.Gen3 && sav.Version is not (GameVersion.FR or GameVersion.LG))
            return null;
        var blank = GetLivingDexBlank(sav);
        blank.Species = (ushort)Unown;
        blank.Form = form;
        blank.Gender = blank.GetSaneGender();
        var profile = LivingDexRecommendedBuild.GetProfile(blank);
        var criteria = EncounterCriteria.Unrestricted with
        {
            Form = (sbyte)form,
            Shiny = Shiny.Always,
            Nature = cfg.UseRecommendedBattleBuild && cfg.UseRecommendedBattleNature ? profile.Nature : Nature.Random,
        };
        // Bound the whole fast path as well as each slot; the ordinary
        // generation pipeline remains available for unusual trainers/forms.
        const int maxSlots = 4;
        foreach (var encounter in EncounterMovesetGenerator.GenerateEncounters(blank, ReadOnlyMemory<ushort>.Empty, sav.Version))
        {
            if (encounter.Species != (ushort)Unown)
                continue;
            int searched = 0;
            PKM? candidate = encounter switch
            {
                EncounterSlot3 slot => TryGenerateGen3ShinyUnownFromReversedSeed(slot, tr, form, criteria, out searched),
                EncounterSlot4 slot => TryGenerateShinyUnownFromReversedSeed(slot, tr, form, criteria, out searched),
                _ => null,
            };
            search = search with
            {
                ReverseSlots = search.ReverseSlots + (searched > 0 ? 1 : 0),
                CandidatePids = search.CandidatePids + searched,
            };
            if (candidate is not null && candidate.Version == sav.Version)
            {
                candidate.CurrentLevel = 100;
                if (cfg.UseRecommendedBattleBuild && cfg.UseRecommendedBattleMoves)
                    candidate.SetSuggestedMoves();
                if (APILegality.SetAllLegalRibbons)
                    candidate.SetSuggestedRibbons(new RegenTemplate(candidate, candidate.Format), encounter, true);
                candidate.Heal();
                candidate.RefreshChecksum();
                candidate = ApplyFastGen7UnownTransferBuild(candidate, cfg, profile);
                if (IsAcceptedLivingDexResult(candidate, (ushort)Unown, form, true, true))
                {
                    search = search with { AcceptedReverse = true };
                    return candidate;
                }
            }
            if (search.ReverseSlots >= maxSlots)
                break;
        }
        // Count entry into the ordinary generation path, not individual
        // random draws inside Core. No fallback count for ineligible targets.
        if (search.ReverseSlots > 0)
            search = search with { RandomFallbackCalls = 1 };
        return null;
    }

    // Reverse a candidate shiny PID to its original Method 1 RNG seed rather
    // than walking millions of random wild encounter frames. Limit this path to
    // fixed-level Unown slots; retain the original Core generator on failure.
    private static PK4? TryGenerateShinyUnownFromReversedSeed(
        EncounterSlot4 slot, ITrainerInfo source, byte form, EncounterCriteria criteria, out int searched)
    {
        searched = 0;
        if (slot.Species != (ushort)Unown || slot.LevelMin != slot.LevelMax ||
            slot.Location is not (RuinsOfAlph4.Location or SolaceonRuins4.Location))
            return null;

        bool hgss = slot.Version is GameVersion.HG or GameVersion.SS;
        var template = slot.ConvertToPKM(source, EncounterCriteria.Unrestricted with { Shiny = Shiny.Never });
        Span<uint> seeds = stackalloc uint[LCRNG.MaxCountSeedsPID];
        uint start = (uint)Random.Shared.Next(65536);
        uint shinyXor = (uint)source.TID16 ^ source.SID16;
        const int maxPids = 8192;
        for (int i = 0; i < maxPids; i++)
        {
            searched++;
            uint low = (start + (uint)i) & 0xFFFF;
            uint high = low ^ shinyXor ^ (uint)(i & 7);
            uint pid = (high << 16) | low;
            if (criteria.Nature.IsFixed && pid % 25 != (uint)criteria.Nature)
                continue;

            int count = LCRNGReversal.GetSeeds(seeds, low << 16, high << 16);
            for (int j = 0; j < count; j++)
            {
                uint seed = seeds[j];
                if (!(hgss ? RuinsOfAlph4.IsFormValid(seed, form) : SolaceonRuins4.IsFormValid(seed, form)))
                    continue;
                // Verify the wild slot, lead and nature against Core's actual
                // Method J/K frame rules before applying a correlated spread.
                var lead = hgss ? MethodK.GetSeed(slot, seed) : MethodJ.GetSeed(slot, seed);
                if (!lead.IsValid)
                    continue;

                var candidate = (PK4)template.Clone();
                candidate.PID = pid;
                candidate.Form = form;
                uint iv1 = (LCRNG.Next3(seed) >> 16) & 0x7FFF;
                uint iv2 = (LCRNG.Next4(seed) >> 16) & 0x7FFF;
                candidate.IV32 = (candidate.IV32 & 0xC0000000u) | iv1 | (iv2 << 15);
                candidate.RefreshAbility((int)(pid & 1));
                candidate.ResetPartyStats();
                candidate.RefreshChecksum();
                if (!candidate.IsShiny || candidate.Form != form ||
                    (criteria.Nature.IsFixed && candidate.Nature != criteria.Nature))
                    continue;
                if (new LegalityAnalysis(candidate).Valid)
                    return candidate;
            }
        }
        return null;
    }

    private static PKM ApplyFastGen7UnownTransferBuild(PKM pk, LivingDexConfig cfg, LivingDexRecommendedBuild.Profile profile)
    {
        if (!cfg.UseRecommendedBattleBuild || !cfg.UseRecommendedBattleEVs)
            return pk;

        // Gen 7 has no mint/stat-alignment field. The original nature and IVs
        // are coupled to the Gen 4 PID, so changing either would invalidate the
        // transferred encounter. EVs remain freely editable and are safe to
        // apply without invoking the expensive generic moveset legalizer.
        var result = pk.Clone();
        result.SetEVs([profile.HP, profile.Atk, profile.Def, profile.Spe, profile.SpA, profile.SpD]);
        result.ResetPartyStats();
        result.RefreshChecksum();
        return new LegalityAnalysis(result).Valid ? result : pk;
    }

    private static PKM? TryGenerateCompatibleTransferPKM(ITrainerInfo sav, ITrainerInfo tr, ushort species, byte form, LivingDexConfig cfg, LivingDexCustomShowdownBuild? customBuild, bool requireShiny, bool requireNativeNature = false)
    {
        // PLA's Legend Plate form is created after transfer; BDSP has no source
        // form 18, so generate the Normal Arceus there and reapply the PLA form.
        var sourceForm = sav.Context == EntityContext.Gen8a && species == (ushort)Arceus && form == 18 ? (byte)0 : form;
        IEnumerable<ITrainerInfo> sources = species == (ushort)Unown
            ? GetGen4UnownTransferSources(tr)
            : GetCompatibleTransferSources(tr, species, form);

        foreach (var source in sources)
        {
            var pk = AddPKM(source, source, species, sourceForm, cfg, customBuild, source);
            NormalizeCompatibleSourceForm(pk, species, sourceForm);
            var converted = ConvertCompatibleTransferResult(pk, sav, species, form, cfg.IncludeForms, sourceForm);
            if (IsAcceptedLivingDexResult(converted, species, form, cfg.IncludeForms, requireShiny) &&
                (!requireNativeNature || IsNativeRecommendedNature(converted!)))
            {
                Debug.WriteLine($"Living Dex compatible transfer fallback succeeded for {GameInfo.Strings.Species[species]}:{form} from {source.Version}.");
                return converted;
            }
        }

        // Some shiny sources (for example the limited Scarlet/Violet Gimmighoul
        // raid) cannot satisfy the requested recommended set during encounter
        // search. Retry source generation without the optional battle build,
        // then apply it to the converted target entity where the destination
        // format can validate the moves and stats.
        if (requireShiny && cfg.UseRecommendedBattleBuild)
        {
            var relaxedBuild = cfg with
            {
                UseRecommendedBattleBuild = false,
                UseRecommendedBattleNature = false,
                UseRecommendedBattleIVs = false,
                UseRecommendedBattleEVs = false,
                UseRecommendedBattleMoves = false,
            };
            foreach (var source in sources)
            {
                var pk = AddPKM(source, source, species, sourceForm, relaxedBuild, customBuild, source);
                NormalizeCompatibleSourceForm(pk, species, sourceForm);
                var converted = ConvertCompatibleTransferResult(pk, sav, species, form, cfg.IncludeForms, sourceForm);
                if (!IsAcceptedLivingDexResult(converted, species, form, cfg.IncludeForms, true))
                    continue;

                var built = ApplyFastRecommendedBattleBuild(converted!, cfg);
                if (built is not null && IsAcceptedLivingDexResult(built, species, form, cfg.IncludeForms, true))
                    converted = built;

                Debug.WriteLine($"Living Dex compatible shiny transfer fallback succeeded for {GameInfo.Strings.Species[species]}:{form} from {source.Version} after relaxing the source battle build.");
                return converted;
            }
        }

        if (!requireShiny)
            return null;

        var relaxed = cfg with { SetShiny = false };
        foreach (var source in sources)
        {
            var pk = AddPKM(source, source, species, sourceForm, relaxed, customBuild, source);
            NormalizeCompatibleSourceForm(pk, species, sourceForm);
            var converted = ConvertCompatibleTransferResult(pk, sav, species, form, cfg.IncludeForms, sourceForm);
            if (IsAcceptedLivingDexResult(converted, species, form, cfg.IncludeForms, false) &&
                IsGeneratedFromShinyLockedEncounter(converted!))
            {
                Debug.WriteLine($"Living Dex compatible transfer fallback accepted non-shiny {GameInfo.Strings.Species[species]}:{form} from shiny-locked {source.Version} encounter.");
                return converted;
            }
        }

        return null;
    }

    // Query the Core's own encounter table first. Raticate's exact UM gift
    // is also an explicit fallback for Core versions whose moveset generator
    // does not enumerate the requested Totem form. Final legality must pass.
    private static PKM? TryGenerateGen7TotemGift(ITrainerInfo sav, ITrainerInfo tr, ushort species, byte form, LivingDexConfig cfg)
    {
        var blank = GetLivingDexBlank(sav);
        blank.Species = species;
        blank.Form = form;
        blank.Gender = blank.GetSaneGender();

        var versions = sav.Version == GameVersion.UM
            ? new[] { GameVersion.UM, GameVersion.US }
            : new[] { GameVersion.US, GameVersion.UM };
        var candidates = EncounterMovesetGenerator.GenerateEncounters(
                blank, ReadOnlyMemory<ushort>.Empty, versions)
            .OfType<EncounterStatic7>()
            .Where(enc => enc.Species == species && enc.Form == form && enc.Shiny == Shiny.Never)
            .ToList();

        // PKHeX 26.10.18 Encounters7USUM.StaticUM: Totem Raticate.
        if (species == (ushort)Raticate && form == 2 && candidates.Count == 0)
        {
            candidates.Add(new EncounterStatic7(GameVersion.UM)
            {
                Species = species, Form = form, Level = 20, Location = 202,
                FixedBall = Ball.Poke, Ability = AbilityPermission.OnlyHidden,
                Shiny = Shiny.Never, FlawlessIVCount = 3,
            });
        }

        foreach (var enc in candidates)
        {
            var version = enc.Version == GameVersion.USUM
                ? versions[0] : enc.Version;
            var source = new SimpleTrainerInfo(version)
            {
                OT = tr.OT, TID16 = tr.TID16, SID16 = tr.SID16,
                Language = tr.Language, Gender = tr.Gender,
            };
            var profile = LivingDexRecommendedBuild.GetProfile(blank);
            var criteria = EncounterCriteria.Unrestricted with
            {
                Shiny = Shiny.Never,
                Nature = cfg.UseRecommendedBattleBuild && cfg.UseRecommendedBattleNature
                    ? profile.Nature : Nature.Random,
            };
            var pk = enc.ConvertToPKM(source, criteria);
            if (pk is IHandlerUpdate handler)
                handler.UpdateHandler(sav);
            pk.Heal();
            if (APILegality.SetAllLegalRibbons)
                pk.SetSuggestedRibbons(new RegenTemplate(pk, pk.Format), enc, true);
            pk.RefreshChecksum();
            if (!IsAcceptedLivingDexResult(pk, species, form, true, false) || pk.IsShiny)
                continue;

            if (cfg.UseRecommendedBattleBuild)
            {
                var built = ApplyFastRecommendedBattleBuild(pk, cfg);
                if (built is not null && IsAcceptedLivingDexResult(built, species, form, true, false) && !built.IsShiny)
                    return built;
                // Preserve the legitimate gift when optional battle fields
                // conflict with fixed encounter attributes.
            }
            return pk;
        }

        return null;
    }

    private static readonly GameVersion[] Gen4UnownTransferVersions =
        [GameVersion.Pt, GameVersion.P, GameVersion.D, GameVersion.HG, GameVersion.SS];

    private static IEnumerable<ITrainerInfo> GetGen4UnownTransferSources(ITrainerInfo tr)
    {
        var sourceOT = APILegality.UseTrainerData ? tr.OT : GetCompatibleTransferOT(tr.OT);
        var sourceLanguage = Language.GetSafeLanguage456((LanguageID)tr.Language);
        foreach (var version in Gen4UnownTransferVersions)
        {
            yield return new SimpleTrainerInfo(version)
            {
                Language = (byte)sourceLanguage,
                OT = sourceOT,
                TID16 = tr.TID16,
                SID16 = tr.SID16,
            };
        }
    }

    private static IEnumerable<ITrainerInfo> GetCompatibleTransferSources(ITrainerInfo tr, ushort species, byte form)
    {
        foreach (var version in SettingsUtil.SanitizePriorityOrder([.. APILegality.PriorityOrder]))
        {
            if (version.GetContextFromSaved() == EntityContext.Gen9a || version.GetMaxSpeciesID() < species)
                continue;

            if (species == (ushort)Unown && version.Generation != 4)
                continue;

            if ((species is (ushort)Scatterbug or (ushort)Spewpa or (ushort)Vivillon) && version.Generation is not (6 or 7))
                continue;
            if (species == (ushort)Zygarde && form is (0 or 1) && version.Generation != 7)
                continue;

            var sourceOT = APILegality.UseTrainerData ? tr.OT : GetCompatibleTransferOT(tr.OT);
            var sourceLanguage = version.Generation is >= 4 and <= 6
                ? Language.GetSafeLanguage456((LanguageID)tr.Language)
                : (LanguageID)tr.Language;
            var source = new SimpleTrainerInfo(version)
            {
                Language = (byte)sourceLanguage,
                OT = sourceOT,
                TID16 = tr.TID16,
                SID16 = tr.SID16,
            };
            if (source.Context is (EntityContext.Gen6 or EntityContext.Gen7) &&
                (species is (ushort)Scatterbug or (ushort)Spewpa or (ushort)Vivillon) &&
                form <= Vivillon3DS.MaxWildFormID)
            {
                var (consoleRegion, region, country) = GetVivillonSourceRegion(form);
                source = source with { ConsoleRegion = consoleRegion, Region = region, Country = country };
            }

            yield return source;
        }
    }

    private static (byte ConsoleRegion, byte Region, byte Country) GetVivillonSourceRegion(byte form)
    {
        if (form < VivillonSourceRegions.Length && VivillonSourceRegions[form] is { } cached)
            return cached;

        for (byte consoleRegion = 0; consoleRegion < 7; consoleRegion++)
        {
            if (consoleRegion == 3 || !Vivillon3DS.IsPatternValid(form, consoleRegion))
                continue;
            for (var countryValue = 1; countryValue < 187; countryValue++)
            {
                var country = (byte)countryValue;
                if (!Locale3DS.IsConsoleRegionCountryValid(consoleRegion, country))
                    continue;
                for (var regionValue = 0; regionValue < 256; regionValue++)
                {
                    var region = (byte)regionValue;
                    if (!Vivillon3DS.IsPatternNative(form, country, region))
                        continue;

                    var result = (consoleRegion, region, country);
                    if (form < VivillonSourceRegions.Length)
                        VivillonSourceRegions[form] = result;
                    return result;
                }
            }
        }

        return (1, 7, 49);
    }

    private static string GetCompatibleTransferOT(string targetOT)
    {
        if (string.IsNullOrEmpty(targetOT))
            return "SRC";
        return targetOT.Length < 12 ? targetOT + "S" : targetOT[..11] + "S";
    }

    private static void NormalizeCompatibleSourceForm(PKM? pk, ushort species, byte form)
    {
        if (pk is null || species is not ((ushort)Scatterbug or (ushort)Spewpa or (ushort)Vivillon) || form > Vivillon3DS.MaxWildFormID)
            return;

        pk.Form = form;
        if (pk is not IRegionOrigin geo)
            return;

        var source = GetVivillonSourceRegion(form);
        geo.ConsoleRegion = source.ConsoleRegion;
        geo.Country = source.Country;
        geo.Region = source.Region;
    }

    private static PKM? ConvertCompatibleTransferResult(PKM? pk, ITrainerInfo sav, ushort species, byte form, bool requireExactForm, byte? sourceForm = null)
    {
        if (!IsRequestedDexResult(pk, species, sourceForm ?? form, requireExactForm))
            return null;

        var blank = EntityBlank.GetBlank(sav);
        var converted = EntityConverter.ConvertToType(pk!, blank.GetType(), out _);
        // HOME resets Arceus to its Normal form when moving between BDSP and PLA;
        // the PLA player can legally reapply a plate after transfer.
        if (converted is not null && sav.Context == EntityContext.Gen8a && species == (ushort)Arceus)
            converted.Form = form;
        if (!IsRequestedDexResult(converted, species, form, requireExactForm))
            return null;

        if (converted is IHandlerUpdate handler)
            handler.UpdateHandler(sav);
        converted!.Heal();
        return converted;
    }

    private static bool IsAcceptedLivingDexResult(PKM? pk, ushort species, byte form, bool requireExactForm, bool requireShiny) =>
        IsRequestedDexResult(pk, species, form, requireExactForm) &&
        (!requireShiny || pk!.IsShiny) &&
        new LegalityAnalysis(pk!).Valid;

    // Gen 1/2 shininess is encoded by DVs rather than a correlated PID.
    // Only repair a legal, non-locked candidate. Never mutate the original
    // or change its trainer, species, or form; validate each shiny DV tuple.
    private static bool TryRecoverGBShiny(PKM original, ushort species, byte form, out PKM? recovered)
    {
        recovered = null;
        if (original is not GBPKM gb || original.IsShiny || original.Species != species || original.Form != form)
            return false;
        var encounter = new LegalityAnalysis(original);
        if (!encounter.Valid || encounter.EncounterOriginal.Shiny != Shiny.Random)
            return false;

        // Try all eight legal shiny attack DVs; prefer minimal change from the original.
        foreach (int attack in new[] { 2, 3, 6, 7, 10, 11, 14, 15 }.OrderBy(a => Math.Abs(a - gb.IV_ATK)))
        {
            var candidate = (GBPKM)gb.Clone();
            candidate.DV16 = (ushort)((attack << 12) | 0xAAA);
            candidate.ResetPartyStats();
            candidate.RefreshChecksum();
            if (!IsAcceptedLivingDexResult(candidate, species, form, true, true))
                continue;
            recovered = candidate;
            return true;
        }
        return false;
    }

    private static bool IsGeneratedFromShinyLockedEncounter(PKM pk)
    {
        var analysis = new LegalityAnalysis(pk);
        return analysis.Valid && analysis.EncounterOriginal.Shiny == Shiny.Never;
    }

    private static bool ShouldPreferNativeRecommendedNature(LivingDexConfig cfg, LivingDexCustomShowdownBuild? customBuild) =>
        cfg.UseRecommendedBattleBuild && cfg.UseRecommendedBattleNature && customBuild is not { HasNature: true };

    private static bool ShouldPreferFastZAAlphaBuild(ITrainerInfo sav, LivingDexConfig cfg, LivingDexCustomShowdownBuild? customBuild) =>
        sav.Context == EntityContext.Gen9a &&
        cfg.IncludeForms &&
        cfg.SetShiny == true &&
        cfg.SetAlpha &&
        cfg.UseRecommendedBattleBuild &&
        customBuild is null;

    private static bool ShouldPreferFastGen7RecommendedBuild(ITrainerInfo sav, LivingDexConfig cfg, LivingDexCustomShowdownBuild? customBuild) =>
        sav.Context == EntityContext.Gen7 &&
        cfg.UseRecommendedBattleBuild &&
        customBuild is null;

    private static bool ShouldPreferFastGen7UnownTransfer(ITrainerInfo sav, ushort species, byte form, LivingDexCustomShowdownBuild? customBuild) =>
        sav.Context == EntityContext.Gen7 &&
        species == (ushort)Unown &&
        form < 28 &&
        customBuild is null;

    private static PKM? ApplyFastRecommendedBattleBuild(PKM pk, LivingDexConfig cfg)
    {
        var result = pk.Clone();
        var profile = LivingDexRecommendedBuild.GetProfile(result);

        if (cfg.UseRecommendedBattleMoves)
            result.SetSuggestedMoves();

        if (cfg.UseRecommendedBattleNature)
            result.Nature = result.StatAlignment = profile.Nature;
        if (cfg.UseRecommendedBattleIVs)
        {
            var attack = profile.Nature is Nature.Timid or Nature.Quiet ? 0 : 31;
            var speed = profile.Nature is Nature.Brave or Nature.Quiet ? 0 : 31;
            result.SetIVs([31, attack, 31, speed, 31, 31]);
        }
        if (cfg.UseRecommendedBattleEVs)
            result.SetEVs([profile.HP, profile.Atk, profile.Def, profile.Spe, profile.SpA, profile.SpD]);
        if (cfg.UseRecommendedBattleMoves)
        {
            Span<ushort> moves = stackalloc ushort[4];
            result.GetMoveSet(moves);
            result.SetMoves(moves);
        }

        result.ResetPartyStats();
        result.RefreshChecksum();
        if (!new LegalityAnalysis(result).Valid)
            return null;
        if (cfg.UseRecommendedBattleNature && result.Nature != profile.Nature)
            return null;
        if (cfg.UseRecommendedBattleEVs &&
            (result.EV_HP != profile.HP || result.EV_ATK != profile.Atk || result.EV_DEF != profile.Def ||
             result.EV_SPE != profile.Spe || result.EV_SPA != profile.SpA || result.EV_SPD != profile.SpD))
            return null;
        return result;
    }

    private static bool IsNativeRecommendedNature(PKM pk) =>
        pk.Nature == LivingDexRecommendedBuild.GetProfile(pk).Nature;

    private static PKM? GetSupportedLivingEntry(ITrainerInfo trainer, PKM template, ushort species, byte form)
    {
        template.Species = species;
        template.Form = form;
        template.Gender = template.GetSaneGender();
        // BulkGenerator.GetLivingEntry uses the core's unfiltered default range.
        // Keep its fallback behavior while excluding origins without an implemented context.
        var versions = GameUtil.GetVersionsWithinRange(template, template.Context)
            .Where(SettingsUtil.IsSupportedEncounterVersion).ToArray();
        if (versions.Length == 0)
            return null;

        var encounter = EncounterMovesetGenerator.GenerateEncounters(template, trainer, template.Moves, versions).FirstOrDefault();
        if (encounter is null)
            return null;

        var result = EntityConverter.ConvertToType(encounter.ConvertToPKM(trainer), template.GetType(), out _);
        if (result is null)
            return null;

        result.Species = species;
        result.Form = form;
        result.CurrentLevel = 100;
        result.Heal();
        return result;
    }

    private static PKM? TryGenerateCoreLivingEntry(ITrainerInfo sav, ushort species, byte form, bool requireExactForm)
    {
        var blank = EntityBlank.GetBlank(sav);
        var pk = GetSupportedLivingEntry(sav, blank, species, form);
        bool canChangeFromBase = form != 0 &&
            ((sav.Context == EntityContext.Gen8a && species == (ushort)Arceus) ||
             species == (ushort)Ogerpon);
        if (!IsRequestedDexResult(pk, species, form, requireExactForm) && canChangeFromBase)
        {
            pk = GetSupportedLivingEntry(sav, blank, species, 0);
            if (pk is not null)
                pk.Form = form;
        }
        if (!IsRequestedDexResult(pk, species, form, requireExactForm))
            return null;

        if (pk is null)
            return null;

        if (pk is IHandlerUpdate handler)
            handler.UpdateHandler(sav);
        var item = GetFormSpecificItem(sav.Version, sav.Generation, species, form);
        if (item is not null)
            pk.HeldItem = item.Value;
        if (species == (ushort)Ogerpon && pk is PK9 ogerpon)
        {
            ogerpon.TeraTypeOverride = ShowdownEdits.GetValidOpergonTeraType(form);
            ogerpon.RefreshAbility(0);
        }

        var initialAnalysis = new LegalityAnalysis(pk);
        pk.SetSuggestedFormArgument(
            species,
            form,
            pk.Context,
            initialAnalysis.Info.EvoChainsAllGens,
            initialAnalysis.EncounterOriginal.Species);
        if (species == (ushort)Gholdengo &&
            initialAnalysis.EncounterOriginal.Species == (ushort)Gimmighoul)
        {
            pk.ClearNickname();
            pk.RefreshAbility(0);
            pk.SetMoves([
                (ushort)Move.MakeItRain,
                (ushort)Move.ShadowBall,
                (ushort)Move.Recover,
                (ushort)Move.NastyPlot,
            ]);
        }
        else
        {
            pk.SetSuggestedMoves();
        }
        pk.Heal();
        var analysis = new LegalityAnalysis(pk);
        if (analysis.Valid)
            return pk;

        for (int attempt = 0; attempt < LivingDexCoreLegalizeAttempts; attempt++)
        {
            var candidate = pk.Clone();
            var legalized = sav.Legalize(candidate, new LegalityAnalysis(candidate));
            if (IsRequestedDexResult(legalized, species, form, requireExactForm) &&
                new LegalityAnalysis(legalized).Valid)
                return legalized;
        }

        return null;
    }

    /// <summary>
    /// Checks if a form is invalid for the given generation and context.
    /// 检查给定世代和上下文中某个形态是否无效。
    /// 处理战斗专属形态、阿罗拉形态跨世代限制等特殊情况。
    /// </summary>
    /// <param name="pk">PKM to check. 要检查的 PKM。</param>
    /// <param name="generation">Generation context. 世代上下文。</param>
    /// <param name="ctx">Entity context. 实体上下文。</param>
    /// <param name="form">Form to check. 要检查的形态。</param>
    /// <returns>True if the form is invalid. 若形态无效则返回 true。</returns>
    private static bool GetIsFormInvalid(this PKM pk, byte generation, EntityContext ctx, byte form)
    {
        var species = pk.Species;
        if (IsLivingDexFormInvalid(species, form, generation, ctx))
            return true;
        if (FormInfo.IsBattleOnlyForm(species, form, generation))
            return true;

        if (form == 0)
            return false;

        if (species == 25 || SimpleEdits.AlolanOriginForms.Contains(species))
        {
            if (generation >= 7 && pk.Generation is < 7 and not 0)
                return true;
        }

        return false;
    }

    private static bool IsLivingDexFormInvalid(ushort species, byte form, byte generation, EntityContext context) =>
        (Species)species switch
        {
            Floette when form == 5 && context < EntityContext.Gen9a => true,
            Shaymin or Furfrou or Hoopa when form != 0 && generation <= 6 => true,
            Arceus when generation == 4 && form == 9 => true,
            Greninja when context == EntityContext.Gen9a && form == 1 => true,
            Scatterbug when context == EntityContext.Gen9a && form != 4 => true,
            Spewpa or Vivillon when context == EntityContext.Gen9a && form is not (4 or 8) => true,
            Scatterbug or Spewpa when form == 19 => true,
            Zygarde when context == EntityContext.Gen9a && form is 0 or 1 => true,
            // Original Color Magearna is a HOME-era form; Gen7 only has the base
            // Magearna encounter and cannot store a legal form-1 entry.
            Magearna when context == EntityContext.Gen7 && form == 1 => true,
            Magearna when context == EntityContext.Gen9a && form == 1 => true,
            Gimmighoul when context == EntityContext.Gen9a && form == 1 => true,
            Koraidon or Miraidon when form != 0 => true,
            _ => false,
        };

    /// <summary>
    /// Gets the form-specific held item for certain species (Arceus, Silvally, Genesect, Giratina, Zacian, Zamazenta).
    /// 获取特定物种（阿尔宙斯、银伴战兽、盖诺赛克特、骑拉帝纳、苍响、藏玛然特）的形态专属持有物品。
    /// 返回对应形态所需的持有物品ID，如石板、存储碟、卡带、白金玉珠、锈剑、锈盾等。
    /// </summary>
    /// <param name="game">Game version. 游戏版本。</param>
    /// <param name="generation">Generation. 世代。</param>
    /// <param name="species">Species ID. 物种ID。</param>
    /// <param name="form">Form index. 形态索引。</param>
    /// <returns>Item ID for the form, or null if no specific item. 形态对应的物品ID，若无特定物品则返回 null。</returns>
    private static int? GetFormSpecificItem(GameVersion game, byte generation, ushort species, byte form)
    {
        if (game == GameVersion.PLA)
            return null;

        return species switch
        {
            (ushort)Arceus => generation != 4 || form < 9 ? SimpleEdits.GetArceusHeldItemFromForm(form) : SimpleEdits.GetArceusHeldItemFromForm(form - 1),
            (ushort)Silvally => SimpleEdits.GetSilvallyHeldItemFromForm(form),
            (ushort)Genesect => SimpleEdits.GetGenesectHeldItemFromForm(form),
            (ushort)Ogerpon => FormItem.GetItemOgerpon(form),
            (ushort)Giratina => form == 1 && generation < 9 ? 112 : form == 1 ? 1779 : null, // Griseous Orb
            (ushort)Zacian => form == 1 ? 1103 : null, // Rusted Sword
            (ushort)Zamazenta => form == 1 ? 1104 : null, // Rusted Shield
            _ => null,
        };
    }

    /// <summary>
    /// Legalizes all <see cref="PKM"/> in the specified <see cref="box"/>.
    /// 合法化指定盒子（<see cref="box"/>）中的所有 <see cref="PKM"/>。
    /// </summary>
    /// <param name="sav">Save File to legalize. 要合法化的存档文件。</param>
    /// <param name="box">Box to legalize. 要合法化的盒子索引。</param>
    /// <returns>Count of Pokémon that are now legal. 现在合法的宝可梦数量。</returns>
    public static int LegalizeBox(this SaveFile sav, int box) =>
        LegalizeBox(sav, box, RepairRegenerationPolicy.ExistingFallback);

    public static int LegalizeBox(this SaveFile sav, int box, RepairRegenerationPolicy policy) =>
        LegalizeBoxCore(sav, box, policy, null);

    public static RepairBatchReport LegalizeBoxWithReport(this SaveFile sav, int box, RepairRegenerationPolicy policy) =>
        sav.LegalizeBoxWithReport(box, policy, CancellationToken.None);

    /// <summary>Runs synchronously on the owning save thread. Completed writes are retained on cancellation.</summary>
    public static RepairBatchReport LegalizeBoxWithReport(this SaveFile sav, int box, RepairRegenerationPolicy policy,
        CancellationToken cancellationToken, Action<RepairBatchProgress>? progress = null)
    {
        var valid = sav.HasBox && (uint)box < sav.BoxCount;
        var collector = new RepairBatchCollector(policy, valid ? sav.BoxSlotCount : 0);
        if (!valid)
            return collector.Finish(-1);
        int count = sav.LegalizeBoxCore(box, policy, collector, cancellationToken, progress);
        return collector.Finish(count, cancellationToken.IsCancellationRequested) with { SourceSave = sav };
    }

    public static RepairBatchReport LegalizeBoxesWithReport(this SaveFile sav, RepairRegenerationPolicy policy) =>
        sav.LegalizeBoxesWithReport(policy, CancellationToken.None);

    /// <summary>Progress callbacks run inline after recorded slots; they must not edit the save or throw.</summary>
    public static RepairBatchReport LegalizeBoxesWithReport(this SaveFile sav, RepairRegenerationPolicy policy,
        CancellationToken cancellationToken, Action<RepairBatchProgress>? progress = null)
    {
        var collector = new RepairBatchCollector(policy, sav.HasBox ? sav.BoxCount * sav.BoxSlotCount : 0);
        if (!sav.HasBox)
            return collector.Finish(-1);
        int count = 0;
        for (int box = 0; box < sav.BoxCount && !cancellationToken.IsCancellationRequested; box++)
        {
            int repaired = sav.LegalizeBoxCore(box, policy, collector, cancellationToken, progress);
            if (repaired < 0)
                return collector.Finish(-1);
            count += repaired;
        }
        return collector.Finish(count, cancellationToken.IsCancellationRequested) with { SourceSave = sav };
    }

    /// <summary>
    /// Async batch repair for an owning UI synchronization context. Only detached
    /// entities and a private save clone are used for worker computation. All
    /// live slot reads and writes occur on the captured owning context.
    /// </summary>
    public static Task<RepairBatchReport> LegalizeBoxesWithReportAsync(this SaveFile sav, int? box,
        RepairRegenerationPolicy policy, CancellationToken cancellationToken,
        Func<bool> isCurrentSave, Action<RepairBatchProgress>? progress = null) =>
        APILegality.RunWithCapturedSettingsScopeAsync(async () =>
        {
            using var trainers = TrainerSettings.EnterReadSnapshot();
            return await LegalizeBoxesWithReportAsyncCore(sav, box, policy, cancellationToken, isCurrentSave, progress);
        });

    private static async Task<RepairBatchReport> LegalizeBoxesWithReportAsyncCore(SaveFile sav, int? box,
        RepairRegenerationPolicy policy, CancellationToken cancellationToken,
        Func<bool> isCurrentSave, Action<RepairBatchProgress>? progress)
    {
        ArgumentNullException.ThrowIfNull(isCurrentSave);
        if (SynchronizationContext.Current is null)
            throw new InvalidOperationException("An owning synchronization context is required.");
        bool valid = sav.HasBox && (box is null || (uint)box.Value < sav.BoxCount);
        int total = valid ? (box is null ? sav.BoxCount : 1) * sav.BoxSlotCount : 0;
        var collector = new RepairBatchCollector(policy, total);
        int written = 0;
        string? interruption = null;
        int? uncertainBox = null, uncertainSlot = null;
        RepairBatchReport Finish(int count) => collector.Finish(count, cancellationToken.IsCancellationRequested) with
        {
            SourceSave = sav, Interruption = interruption,
            UncertainWriteBox = uncertainBox, UncertainWriteSlot = uncertainSlot,
        };
        if (!valid) return Finish(-1);
        if (cancellationToken.IsCancellationRequested) return Finish(0);
        if (!isCurrentSave()) { interruption = "Active save changed."; return Finish(0); }

        // Clone on the owner thread. Worker never reads or writes the live SaveFile.
        var context = sav.Clone();
        int first = box ?? 0;
        int last = box ?? (sav.BoxCount - 1);
        for (int b = first; b <= last; b++)
        {
            for (int slot = 0; slot < sav.BoxSlotCount; slot++)
            {
                if (cancellationToken.IsCancellationRequested) return Finish(written);
                if (!isCurrentSave()) { interruption = "Active save changed."; return Finish(written); }
                int index = b * sav.BoxSlotCount + slot;
                var source = RepairEntityClone.CopyDecoded(sav.GetBoxSlotAtIndex(b, slot));
                if (sav.IsBoxSlotOverwriteProtected(index))
                    collector.Add(b, slot, source, RepairBatchOutcome.Protected);
                else if (source.Species == 0)
                    collector.Add(b, slot, source, RepairBatchOutcome.Empty);
                else
                {
                    PKM? candidate;
                    RepairPath path;
                    RepairBatchOutcome outcome;
                    try
                    {
                        // Captures invocation settings on the caller before scheduling.
                        var result = await APILegality.RunWithCapturedSettingsAsync(() =>
                        {
                            var repaired = TryLegalizeBoxEntry(context, source, policy, out var actualPath, out var actualOutcome, cancellationToken);
                            cancellationToken.ThrowIfCancellationRequested();
                            if (repaired is null)
                                collector.Add(b, slot, source, actualOutcome, actualPath, cancellationToken: cancellationToken);
                            return (repaired, actualPath, actualOutcome);
                        }, CancellationToken.None);
                        (candidate, path, outcome) = result;
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    { return Finish(written); }
                    catch (Exception ex)
                    { interruption = $"Repair failed at Box {b + 1}, Slot {slot + 1}: {ex.Message}"; return Finish(written); }

                    if (candidate is not null)
                    {
                        if (cancellationToken.IsCancellationRequested) return Finish(written);
                        if (!isCurrentSave()) { interruption = "Active save changed."; return Finish(written); }
                        var current = sav.GetBoxSlotAtIndex(b, slot);
                        if (!RepairBatchSelectionSession.SameBytes(source, current) || sav.IsBoxSlotOverwriteProtected(index))
                        {
                            interruption = $"Box {b + 1}, Slot {slot + 1} changed or is protected.";
                            return Finish(written);
                        }
                        var delta = RepairChangeReport.Compare(source, candidate);
                        if (cancellationToken.IsCancellationRequested) return Finish(written);
                        try
                        {
                            // Preserve legacy automatic repair import settings.
                            sav.SetBoxSlotAtIndex(candidate, b, slot);
                        }
                        catch (Exception ex)
                        {
                            uncertainBox = b; uncertainSlot = slot;
                            interruption = $"Write failed at Box {b + 1}, Slot {slot + 1}; inspect slot: {ex.Message}";
                            return Finish(written);
                        }
                        written++;
                        collector.Add(b, slot, source, outcome, path, delta);
                    }
                }
                progress?.Invoke(collector.GetProgress());
                // Empty/protected slots do not schedule a worker; yield periodically.
                if ((slot & 15) == 15) await Task.Yield();
            }
        }
        return Finish(written);
    }

    private static int LegalizeBoxCore(this SaveFile sav, int box, RepairRegenerationPolicy policy, RepairBatchCollector? report,
        CancellationToken cancellationToken = default, Action<RepairBatchProgress>? progress = null)
    {
        if ((uint)box >= sav.BoxCount)
            return -1;

        var ctr = 0;
        for (int slot = 0; slot < sav.BoxSlotCount; slot++)
        {
            if (cancellationToken.IsCancellationRequested)
                break;
            try
            {
                var index = box * sav.BoxSlotCount + slot;
                var source = sav.GetBoxSlotAtIndex(box, slot);
                cancellationToken.ThrowIfCancellationRequested();
                if (sav.IsBoxSlotOverwriteProtected(index))
                {
                    report?.Add(box, slot, source, RepairBatchOutcome.Protected, cancellationToken: cancellationToken);
                }
                else
                {
                    var result = TryLegalizeBoxEntry(sav, source, policy, out var path, out var outcome, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (result is null)
                        report?.Add(box, slot, source, outcome, path, cancellationToken: cancellationToken);
                    else if (sav.IsBoxSlotOverwriteProtected(index))
                        report?.Add(box, slot, source, RepairBatchOutcome.Protected, cancellationToken: cancellationToken);
                    else
                    {
                        var delta = report is null ? null : RepairChangeReport.Compare(source, result);
                        // Last cancellation checkpoint before the synchronous write.
                        cancellationToken.ThrowIfCancellationRequested();
                        sav.SetBoxSlotAtIndex(result, box, slot);
                        ctr++;
                        // Record every completed write even if cancellation arrived during it.
                        report?.Add(box, slot, source, RepairBatchOutcome.Repaired, path, delta, cancellationToken);
                    }
                }
                if (progress is not null && report is not null)
                    progress(report.GetProgress());
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
        }
        return ctr;
    }

    /// <summary>
    /// Legalizes all <see cref="PKM"/> in all boxes.
    /// 合法化所有盒子中的所有 <see cref="PKM"/>。
    /// </summary>
    /// <param name="sav">Save File to legalize. 要合法化的存档文件。</param>
    /// <returns>Count of Pokémon that are now legal. 现在合法的宝可梦数量。</returns>
    public static int LegalizeBoxes(this SaveFile sav) =>
        LegalizeBoxes(sav, RepairRegenerationPolicy.ExistingFallback);

    public static int LegalizeBoxes(this SaveFile sav, RepairRegenerationPolicy policy)
    {
        if (!sav.HasBox)
            return -1;

        var ctr = 0;
        for (int i = 0; i < sav.BoxCount; i++)
        {
            var result = sav.LegalizeBox(i, policy);
            if (result < 0)
                return result;

            ctr += result;
        }
        return ctr;
    }

    /// <summary>
    /// Legalizes all <see cref="PKM"/> in the provided <see cref="data"/>.
    /// 合法化提供的 <see cref="data"/> 中的所有 <see cref="PKM"/>。
    /// 对每个非法宝可梦尝试合法化，并治疗生命值。
    /// </summary>
    /// <param name="sav">Save File context to legalize with. 用于合法化的存档文件上下文。</param>
    /// <param name="data">Data to legalize. 要合法化的数据。</param>
    /// <returns>Count of Pokémon that are now legal. 现在合法的宝可梦数量。</returns>
    public static int LegalizeAll(this SaveFile sav, IList<PKM> data) =>
        LegalizeAll(sav, data, RepairRegenerationPolicy.ExistingFallback);

    public static int LegalizeAll(this SaveFile sav, IList<PKM> data, RepairRegenerationPolicy policy)
    {
        var ctr = 0;
        for (int i = 0; i < data.Count; i++)
        {
            var result = TryLegalizeBoxEntry(sav, data[i], policy, out _, out _);
            if (result is null)
                continue;
            data[i] = result;
            ctr++;
        }

        return ctr;
    }

    private static PKM? TryLegalizeBoxEntry(SaveFile sav, PKM source, RepairRegenerationPolicy policy,
        out RepairPath path, out RepairBatchOutcome outcome, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        path = RepairPath.Unrepaired;
        outcome = RepairBatchOutcome.Empty;
        if (source.Species == 0)
            return null;
        var analysis = new LegalityAnalysis(source);
        if (analysis.Valid)
        {
            path = RepairPath.AlreadyLegal;
            outcome = RepairBatchOutcome.AlreadyLegal;
            return null;
        }
        outcome = RepairBatchOutcome.Unrepaired;
        var candidate = sav.LegalizeWithTrashAndTerminator(source, policy, cancellationToken, out path, analysis);
        cancellationToken.ThrowIfCancellationRequested();
        if (ReferenceEquals(candidate, source))
            return null;
        candidate.Heal();
        cancellationToken.ThrowIfCancellationRequested();
        if (!FinalLegalityValidator.IsAccepted(candidate))
        {
            outcome = RepairBatchOutcome.RejectedCandidate;
            return null;
        }
        outcome = RepairBatchOutcome.Repaired;
        return candidate;
    }

    /// <summary>
    /// Legalizes a Pokémon by attempting trash/final-terminator repair first, then falling back to regeneration.
    /// 优先尝试修复垃圾字节/最终结束符；若仍不合法则回退到重生成合法化。
    /// </summary>
    /// <param name="sav">Save file trainer context. 存档训练家上下文。</param>
    /// <param name="pk">Pokémon to legalize. 要合法化的宝可梦。</param>
    /// <param name="la">Existing legality analysis if already available. 可选的已计算合法性分析。</param>
    /// <returns>A legalized (or best effort) Pokémon instance. 合法化后的（或尽力处理后的）宝可梦实例。</returns>
    public static PKM LegalizeWithTrashAndTerminator(this SaveFile sav, PKM pk, LegalityAnalysis? la = null) =>
        LegalizeWithTrashAndTerminator(sav, pk, out _, la);

    /// <summary>Repairs with an explicit per-invocation regeneration policy.</summary>
    public static PKM LegalizeWithTrashAndTerminator(this SaveFile sav, PKM pk, RepairRegenerationPolicy policy,
        LegalityAnalysis? la = null) =>
        LegalizeWithTrashAndTerminator(sav, pk, out _, la, policy: policy);

    /// <summary>Repairs and reports the actual terminal path, without inferring it from data changes.</summary>
    public static PKM LegalizeWithTrashAndTerminator(this SaveFile sav, PKM pk, RepairRegenerationPolicy policy,
        out RepairPath path, LegalityAnalysis? la = null) =>
        LegalizeWithTrashAndTerminator(sav, pk, out path, la, policy: policy);

    /// <summary>Cooperatively cancellable, detached single-entity repair. Cancellation throws; no save slot is written.</summary>
    public static PKM LegalizeWithTrashAndTerminator(this SaveFile sav, PKM pk, RepairRegenerationPolicy policy,
        CancellationToken cancellationToken, out RepairPath path, LegalityAnalysis? la = null) =>
        LegalizeWithTrashAndTerminator(sav, pk, out path, la, policy: policy, cancellationToken: cancellationToken);

    internal static PKM LegalizeWithTrashAndTerminator(this SaveFile sav, PKM pk, out RepairPath path, LegalityAnalysis? la = null,
        Action<RepairTrainerTransition>? trainerAudit = null, RepairRegenerationPolicy policy = RepairRegenerationPolicy.ExistingFallback,
        CancellationToken cancellationToken = default)
    {
        // A positive timeout covers the entire repair, including nested generation.
        // Zero/negative preserves the legacy local-only timing behavior; the
        // generator still observes its existing zero/negative search timeout.
        using var budget = APILegality.EnterSearchBudget(APILegality.Timeout > 0 ? APILegality.Timeout : int.MaxValue, cancellationToken);
        try
        {
            APILegality.CheckSearchBudget();
            using var gate = RepairCoreGate.Enter(cancellationToken);
            var result = LegalizeWithTrashAndTerminatorCore(sav, pk, out path, la, trainerAudit, policy, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            APILegality.CheckSearchBudget();
            return result;
        }
        catch (APILegality.LegalizationDeadlineException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            path = RepairPath.RepairDeadlineExceeded;
            return pk;
        }
    }

    private static PKM LegalizeWithTrashAndTerminatorCore(SaveFile sav, PKM pk, out RepairPath path, LegalityAnalysis? la,
        Action<RepairTrainerTransition>? trainerAudit, RepairRegenerationPolicy policy, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        path = RepairPath.Unrepaired;
        la ??= new LegalityAnalysis(pk);
        if (la.Valid)
        {
            path = RepairPath.AlreadyLegal;
            return pk;
        }

        // Prefer a fully validated, minimal string-buffer repair before the legacy broad cleanup.
        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var stringRepair = NativeStringMetadataRepair.TryRepair(pk, la);
        if (stringRepair is not null)
        {
            path = RepairPath.NativeString;
            return stringRepair;
        }

        // Preserve the exact already-decoded bytes even if malformed terminators
        // would make a Core clone constructor misclassify them as encrypted.
        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var candidate = RepairEntityClone.CopyDecoded(pk);
        if (candidate.TryRepairTrashAndTerminatorInPlace(la))
        {
            la = new LegalityAnalysis(candidate);
            if (la.Valid)
            {
                path = RepairPath.LegacyString;
                return candidate;
            }
        }

        // Independent EV/PP corrections must not regenerate the encounter identity.
        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var independent = IndependentStatRepair.TryRepair(candidate);
        if (independent is not null)
        {
            path = RepairPath.IndependentStats;
            return independent;
        }

        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var giftAbilityRepair = MatchedGiftAbilityRepair.TryRepair(candidate, la);
        if (giftAbilityRepair is not null)
        {
            path = RepairPath.MatchedGiftAbility;
            return giftAbilityRepair;
        }

        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var correlatedAbility = NativeCorrelatedAbilityRepair.TryRepair(candidate, la);
        if (correlatedAbility is not null)
        {
            path = RepairPath.CorrelatedAbility;
            return correlatedAbility;
        }

        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var abilityRepair = AbilityMetadataRepair.TryRepair(candidate, la);
        if (abilityRepair is not null)
        {
            path = RepairPath.NativeAbility;
            return abilityRepair;
        }

        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var combined = CombinedLocalRepair.TryRepair(candidate);
        if (combined is not null)
        {
            path = RepairPath.CombinedLocal;
            return combined;
        }

        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var zaGap = NativeZaMoveGapRepair.TryRepair(candidate, la);
        if (zaGap is not null)
        {
            path = RepairPath.ZaMoveGap;
            return zaGap;
        }

        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var local = TryRepairMoveSlots(candidate, la);
        if (local is not null)
        {
            path = RepairPath.MoveSlots;
            return local;
        }

        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var fixedBall = NativeFixedBallRepair.TryRepair(candidate, la)
            ?? NativeFixedBallRepair.TryRepairMissingGiftBall(pk, la);
        if (fixedBall is not null)
        {
            path = RepairPath.FixedBall;
            return fixedBall;
        }

        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var giftLocationRepair = NativeGiftMetLocationRepair.TryRepair(pk, new LegalityAnalysis(pk));
        if (giftLocationRepair is not null)
        {
            path = RepairPath.GiftMetLocation;
            return giftLocationRepair;
        }

        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var giftLevelRepair = NativeGiftMetLevelRepair.TryRepair(pk, new LegalityAnalysis(pk));
        if (giftLevelRepair is not null)
        {
            path = RepairPath.GiftMetLevel;
            return giftLevelRepair;
        }

        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var hatchLevelRepair = HatchedMetLevelRepair.TryRepair(candidate, la);
        if (hatchLevelRepair is not null)
        {
            path = RepairPath.HatchedMetLevel;
            return hatchLevelRepair;
        }

        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var metRepair = EncounterMetadataRepair.TryRepair(sav, candidate, la);
        if (metRepair is not null)
        {
            path = RepairPath.EncounterMetadata;
            return metRepair;
        }

        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var originVersion = NativeOriginVersionRepair.TryRepair(pk, la);
        if (originVersion is not null)
        {
            path = RepairPath.OriginVersion;
            return originVersion;
        }

        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var fixedGiftIvs = MatchedGiftFixedIvRepair.TryRepair(pk, new LegalityAnalysis(pk));
        if (fixedGiftIvs is not null)
        {
            path = RepairPath.MatchedGiftFixedIVs;
            return fixedGiftIvs;
        }

        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var giftIv = MatchedGiftIvRepair.TryRepair(pk, new LegalityAnalysis(pk));
        if (giftIv is not null)
        {
            path = RepairPath.MatchedGiftIV;
            return giftIv;
        }

        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var giftCombined = NativeGiftCombinedRepair.TryRepair(pk, new LegalityAnalysis(pk), out bool combinedReview);
        if (giftCombined is not null)
        {
            path = RepairPath.GiftCombined;
            return giftCombined;
        }
        if (combinedReview && policy == RepairRegenerationPolicy.PreferIdentity)
        {
            // The multi-field tuple search cannot authorize a single-field
            // selection or establish historical origin. Preserve input.
            path = RepairPath.CandidateSearchIncomplete;
            return pk;
        }

        // PreferIdentity permits fallback only when supported searches found no candidates.
        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        if (policy == RepairRegenerationPolicy.PreferIdentity)
        {
            bool incomplete = false;
            foreach (var field in Enum.GetValues<RepairDiagnosticField>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                APILegality.CheckSearchBudget();
                var report = RepairAmbiguityDiagnostic.Inspect(pk, field, cancellationToken);
                if (!report.Eligible) continue;
                if (report.Complete && report.Candidates.Length != 0)
                {
                    path = RepairPath.CandidateSelectionRequired;
                    return pk;
                }
                incomplete |= !report.Complete;
            }
            if (incomplete)
            {
                path = RepairPath.CandidateSearchIncomplete;
                return pk;
            }
        }
        else if (policy != RepairRegenerationPolicy.ExistingFallback)
            return pk;

        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var result = sav.TryRegenerateForRepair(candidate, la, trainerAudit, cancellationToken);
        if (result is null || result.Species != pk.Species || result.Form != pk.Form ||
            result.IsEgg != pk.IsEgg || result.IsShiny != pk.IsShiny)
            return pk;

        if (!FinalLegalityValidator.IsAccepted(result))
            return pk;
        path = RepairPath.Regeneration;
        return result;
    }

    // A move-only correction should not invoke the encounter RNG generator or
    // replace the original identity. Only commit an independently valid clone.
    private static PKM? TryRepairMoveSlots(PKM source, LegalityAnalysis analysis)
    {
        if (!analysis.Parsed || analysis.EncounterMatch is EncounterInvalid || source.IsEgg)
            return null;
        bool badMoves = !MoveResult.AllValid(analysis.Info.Moves);
        bool badRelearn = !MoveResult.AllValid(analysis.Info.Relearn);
        if (!badMoves && !badRelearn)
            return null;

        var candidate = source.Clone();
        Span<ushort> suggested = stackalloc ushort[4];
        if (badRelearn && candidate.Format >= 6)
        {
            suggested.Clear();
            analysis.GetSuggestedRelearnMoves(suggested, analysis.EncounterMatch);
            candidate.SetRelearnMoves(suggested);
            candidate.RefreshChecksum();
            var afterRelearn = new LegalityAnalysis(candidate);
            if (afterRelearn.Valid)
                return candidate;
            badMoves = !MoveResult.AllValid(afterRelearn.Info.Moves);
        }

        if (!badMoves)
            return null;

        suggested.Clear();
        candidate.GetMoveSet(suggested);
        bool hasMove = false;
        foreach (var move in suggested)
            hasMove |= move != 0;
        if (!hasMove)
            return null;

        candidate.SetMoves(suggested);
        candidate.RefreshChecksum();
        return FinalLegalityValidator.IsAccepted(candidate) ? candidate : null;
    }

    /// <summary>
    /// Returns whether the legality analysis contains trash-byte/final-terminator related issues.
    /// 判断合法性结果中是否包含垃圾字节/最终结束符相关问题。
    /// </summary>
    public static bool HasTrashOrFinalTerminatorIssues(this LegalityAnalysis analysis)
        => analysis.Results.Any(static z => IsTrashByteCode(z.Result));

    /// <summary>
    /// Attempts in-place repair for trash-byte/final-terminator issues.
    /// 原地尝试修复垃圾字节/最终结束符问题。
    /// </summary>
    /// <param name="pk">Pokémon instance to repair. 要修复的宝可梦实例。</param>
    /// <param name="analysis">Optional precomputed legality analysis. 可选的预计算合法性分析。</param>
    /// <returns>True if a repair action was applied. 若执行了修复动作则返回 true。</returns>
    public static bool TryRepairTrashAndTerminatorInPlace(this PKM pk, LegalityAnalysis? analysis = null)
    {
        analysis ??= new LegalityAnalysis(pk);
        if (!analysis.HasTrashOrFinalTerminatorIssues())
            return false;

        var needsFinalTerminator = analysis.Results.Any(static z => z.Result == TrashBytesMissingTerminatorFinal);
        var shouldClearTrash = analysis.Results.Any(static z => z.Result == TrashBytesShouldBeEmpty);
        if (!needsFinalTerminator && !shouldClearTrash)
            return false;

        var changed = false;

        if (shouldClearTrash)
        {
            // Re-encode visible strings only when legality expects empty trash.
            NormalizeNicknameTrash(pk);
            var ot = pk.OriginalTrainerName;
            pk.OriginalTrainerName = ot;
            changed = true;

            if (pk.HandlingTrainerTrash.Length != 0)
            {
                var ht = pk.HandlingTrainerName;
                pk.HandlingTrainerName = ht;
            }
        }

        if (needsFinalTerminator && (pk.Format >= 8 || pk.Context == EntityContext.Gen7b))
        {
            // HOME / modern formats: enforce final UTF-16 terminator (00 00) at the tail.
            changed |= EnsureUTF16FinalTerminator(pk.NicknameTrash);
            changed |= EnsureUTF16FinalTerminator(pk.OriginalTrainerTrash);
            changed |= EnsureUTF16FinalTerminator(pk.HandlingTrainerTrash);
        }
        else if (needsFinalTerminator && pk is PK3 pk3)
        {
            // Gen3 OT follows FF-prefill + zero tail pattern in legality checks.
            changed |= EnsureGen3FinalTerminator(pk3.OriginalTrainerTrash, pk3.Japanese ? 6 : 7);
        }

        if (changed)
            pk.RefreshChecksum();
        return changed;
    }

    private static void NormalizeNicknameTrash(PKM pk)
    {
        var isNicknamed = pk.IsNicknamed;
        var nickname = isNicknamed
            ? pk.Nickname
            : SpeciesName.GetSpeciesNameGeneration(pk.Species, pk.Language, pk.Format);
        pk.SetString(pk.NicknameTrash, nickname, nickname.Length, StringConverterOption.ClearZero);
        pk.IsNicknamed = isNicknamed;
    }

    private static bool EnsureUTF16FinalTerminator(Span<byte> trash)
    {
        if (trash.Length < 2)
            return false;

        var index = trash.Length - 2;
        if (trash[index] == 0 && trash[index + 1] == 0)
            return false;

        trash[index] = 0;
        trash[index + 1] = 0;
        return true;
    }

    private static bool EnsureGen3FinalTerminator(Span<byte> trash, int preFill)
    {
        if (trash.Length == 0)
            return false;

        var original = trash.ToArray();
        var first = TrashBytes8.GetTerminatorIndex(trash);
        if (first < 0)
            first = Math.Clamp(preFill - 1, 0, trash.Length - 1);
        else
            first = Math.Clamp(first, 0, trash.Length - 1);

        trash[first] = StringConverter3.TerminatorByte;

        var ffEnd = Math.Min(preFill, trash.Length);
        for (int i = first + 1; i < ffEnd; i++)
            trash[i] = StringConverter3.TerminatorByte;

        for (int i = ffEnd; i < trash.Length; i++)
            trash[i] = 0;

        return !trash.SequenceEqual(original);
    }

    private static bool IsTrashByteCode(LegalityCheckResultCode code)
        => code is >= TrashBytesExpected and <= TrashBytesResetViaTransfer;
    
    /// <summary>
    /// Generates a team of six random legal Pokémon for the given trainer and personal table.
    /// 为给定的训练家和个体表生成六只随机合法宝可梦的队伍。
    /// 使用默认的个体表。
    /// </summary>
    /// <param name="tr">Trainer information to use for generating Pokémon. 用于生成宝可梦的训练家信息。</param>
    /// <returns>An array of six legal <see cref="PKM"/> objects. 六只合法 <see cref="PKM"/> 对象的数组。</returns>
    public static PKM[] GetSixRandomMons(this ITrainerInfo tr) =>
        tr.GetSixRandomMons(GameData.GetPersonal(tr.Version));

    /// <summary>
    /// Generates a team of six random legal Pokémon for the given trainer and personal table.
    /// 为给定的训练家和个体表生成六只随机合法宝可梦的队伍。
    /// 优先使用 Smogon 配置，若失败则使用自动生成的配置（100级、最大EV、随机招式）。
    /// 支持按属性类型筛选（若配置了 <see cref="APILegality.RandTypes"/>）。
    /// </summary>
    /// <param name="tr">Trainer information to use for generating Pokémon. 用于生成宝可梦的训练家信息。</param>
    /// <param name="personal">Personal table containing species and form data. 包含物种和形态数据的个体表。</param>
    /// <returns>An array of six legal <see cref="PKM"/> objects. 六只合法 <see cref="PKM"/> 对象的数组。</returns>
    public static PKM[] GetSixRandomMons(this ITrainerInfo tr, IPersonalTable personal)
    {
        var result = new PKM[6];
        Span<int> ivs = stackalloc int[6];
        Span<ushort> selectedSpecies = stackalloc ushort[6];
        var rng = Util.Rand;

        int ctr = 0;
        MoveType[] types = APILegality.RandTypes;
        byte destGeneration = tr.Generation;
        var destVersion = tr.Version;

        while (ctr != 6)
        {
            var spec = (ushort)rng.Next(personal.MaxSpeciesID);

            if (selectedSpecies.Contains(spec))
                continue;

            byte form = 0;
            var rough = EntityBlank.GetBlank(tr);
            rough.Species = spec;
            rough.Gender = rough.GetSaneGender();

            if (!personal.IsSpeciesInGame(spec))
                continue;

            if (types.Length != 0)
            {
                var pi = rough.PersonalInfo;
                if (!types.Contains((MoveType)pi.Type1) || !types.Contains((MoveType)pi.Type2))
                    continue;
            }

            var formnumb = personal[spec].FormCount;
            if (formnumb == 1)
                formnumb = (byte)FormConverter.GetFormList(spec, GameInfo.Strings.types, GameInfo.Strings.forms, GameInfo.GenderSymbolUnicode, tr.Context).Length;

            do
            {
                if (formnumb == 0)
                    break;
                form = rough.Form = (byte)rng.Next(formnumb);
            }
            while (!personal.IsPresentInGame(spec, form) || FormInfo.IsLordForm(spec, form, tr.Context) || FormInfo.IsBattleOnlyForm(spec, form, destGeneration) || FormInfo.IsFusedForm(spec, form, destGeneration) || (FormInfo.IsTotemForm(spec, form) && tr.Context is not EntityContext.Gen7));

            if (spec is ((ushort)Meowstic) or ((ushort)Indeedee))
            {
                rough.Gender = rough.Form;
                form = rough.Form = rough.Gender;
            }

            var item = GetFormSpecificItem(destVersion, destGeneration, spec, form);
            if (item is not null)
                rough.HeldItem = (int)item;

            if (rough is { Species: (ushort)Keldeo, Form: 1 })
                rough.Move1 = (ushort)Move.SecretSword;

            if (GetIsFormInvalid(rough, destGeneration,tr.Context, form))
                continue;

            try
            {
                var goodset = new SmogonSetGenerator(rough);
                if (goodset is { Valid: true, Sets.Count: not 0 })
                {
                    var checknull = tr.GetLegalFromSet(goodset.Sets[rng.Next(goodset.Sets.Count)]);
                    if (checknull.Status != LegalizationResult.Regenerated)
                        continue;
                    checknull.Created.ResetPartyStats();
                    selectedSpecies[ctr] = spec;
                    result[ctr++] = checknull.Created;
                    continue;
                }
            }
            catch (Exception) { Debug.Write("Smogon Issues"); }

            var showstring = new ShowdownSet(rough).Text.Split('\r')[0];
            showstring += "\nLevel: 100\n";
            ivs.Clear();
            EffortValues.SetMax(ivs, rough);
            showstring += $"EVs: {ivs[0]} HP / {ivs[1]} Atk / {ivs[2]} Def / {ivs[3]} SpA / {ivs[4]} SpD / {ivs[5]} Spe\n";
            var m = new ushort[4];
            rough.GetMoveSet(m, true);

            var moves = GameInfo.GetStrings("en").Move;
            showstring += $"- {moves[m[0]]}\n- {moves[m[1]]}\n- {moves[m[2]]}\n- {moves[m[3]]}";
            showstring += "\n\n";
            var nullcheck = tr.GetLegalFromSet(new ShowdownSet(showstring));
            if (nullcheck.Status != LegalizationResult.Regenerated)
                continue;
            var pk = nullcheck.Created;
            pk.ResetPartyStats();
            selectedSpecies[ctr] = spec;
            result[ctr++] = pk;
        }

        return result;
    }
    
    /// <summary>
    /// Generates a living egg dex (one egg per species) for the given trainer and personal table.
    /// 为给定的训练家和个体表生成活蛋图鉴（每个物种一个蛋）。
    /// 使用并行处理提高生成速度，仅包含可以产蛋的物种。
    /// </summary>
    /// <param name="sav">Trainer information to use for generating eggs. 用于生成蛋的训练家信息。</param>
    /// <param name="personal">Personal table containing species data. 包含物种数据的个体表。</param>
    /// <returns>An enumerable of generated <see cref="PKM"/> egg objects, one per species. 生成的 <see cref="PKM"/> 蛋对象的可枚举集合，每个物种一个。</returns>
    public static IEnumerable<PKM> GenerateLivingEggDex(this ITrainerInfo sav, IPersonalTable personal)
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.Timeout = GetBoundedLivingDexTimeout(APILegality.Timeout);
        var pklist = new List<PKM>(personal.MaxSpeciesID);
        GenerateLivingEggDexCore(sav, personal, pklist.Add, CancellationToken.None);
        return pklist;
    }

    /// <summary>
    /// Generates a living egg dex and reports each accepted result immediately.
    /// 生成蛋图鉴，并在每只蛋被接受后立即回调。
    /// </summary>
    /// <param name="sav">Trainer information to use for generating eggs. 用于生成蛋的训练家信息。</param>
    /// <param name="personal">Personal table containing species data. 包含物种数据的个体表。</param>
    /// <param name="onGenerated">Callback invoked for each accepted egg. 每只生成成功的蛋都会触发回调。</param>
    /// <returns>Total count of generated eggs. 生成蛋的总数。</returns>
    public static int GenerateLivingEggDex(this ITrainerInfo sav, IPersonalTable personal, Action<PKM> onGenerated)
        => sav.GenerateLivingEggDex(personal, onGenerated, CancellationToken.None);

    /// <summary>
    /// Generates a living egg dex, streams accepted eggs, and supports cooperative cancellation.
    /// 生成蛋图鉴，流式返回已接受的蛋，并支持协作取消。
    /// </summary>
    public static int GenerateLivingEggDex(
        this ITrainerInfo sav,
        IPersonalTable personal,
        Action<PKM> onGenerated,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(onGenerated);

        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.Timeout = GetBoundedLivingDexTimeout(APILegality.Timeout);
        return GenerateLivingEggDexCore(sav, personal, onGenerated, cancellationToken);
    }

    private static ITrainerInfo GetLivingDexTrainer(ITrainerInfo sav)
    {
        if (!APILegality.UseTrainerData)
            return sav;

        // Use the same configured trainer source as the regular legalizer. This
        // honors trainers/ samples first and DefaultOT/DefaultTID16/DefaultSID16
        // when no sample exists for the target version (for example ZA).
        var configured = TrainerSettings.GetSavedTrainerData(sav.Version);
        var language = GetLivingDexLanguage(sav, configured);
        return new SimpleTrainerInfo(configured) { Language = (int)language };
    }

    private static LanguageID GetLivingDexLanguage(ITrainerInfo sav, ITrainerInfo configured)
    {
        var saved = (LanguageID)sav.Language;
        var configuredLanguage = (LanguageID)configured.Language;
        var hasChineseTrainerName = configured.OT.Any(c => c is >= '\u3400' and <= '\u4DBF' or >= '\u4E00' and <= '\u9FFF' or >= '\uF900' and <= '\uFAFF');

        // An explicitly selected language from the save or trainer sample remains
        // authoritative. Blank/English save metadata is then inferred from the
        // configured OT and the PKHeX display language, which fixes Chinese self-ID
        // generation without changing explicit Japanese/Chinese trainer data.
        if (saved is not (LanguageID.English or LanguageID.None or LanguageID.UNUSED_6))
            return saved;
        if (configuredLanguage is not (LanguageID.English or LanguageID.None or LanguageID.UNUSED_6))
            return configuredLanguage;
        if (hasChineseTrainerName)
        {
            if (GameInfo.CurrentLanguage.Equals("zh-Hant", StringComparison.OrdinalIgnoreCase))
                return LanguageID.ChineseT;
            if (GameInfo.CurrentLanguage.Equals("zh-Hans", StringComparison.OrdinalIgnoreCase))
                return LanguageID.ChineseS;
        }

        if (saved is LanguageID.None or LanguageID.UNUSED_6)
        {
            if (GameInfo.CurrentLanguage.Equals("zh-Hant", StringComparison.OrdinalIgnoreCase))
                return LanguageID.ChineseT;
            if (GameInfo.CurrentLanguage.Equals("zh-Hans", StringComparison.OrdinalIgnoreCase))
                return LanguageID.ChineseS;
            return LanguageID.English;
        }

        return saved;
    }

    private static int GenerateLivingEggDexCore(
        ITrainerInfo sav,
        IPersonalTable personal,
        Action<PKM> onGenerated,
        CancellationToken cancellationToken)
    {
        // Eggs cannot be transferred between games; constrain every generated egg to this save version.
        APILegality.AllowBatchCommands = true;
        var tr = sav;
        var context = sav.Context;
        var generator = EncounterGenerator.GetGenerator(sav.Version, sav.Generation);
        
        int successCount = 0;
        int failCount = 0;
        
        // Reset tracking count for progress bar
        // 重置跟踪计数以支持进度条
        TrackingCount = 0;

        Debug.WriteLine($"Starting egg dex generation for Gen{sav.Generation} {sav.Version}, Language={sav.Language}");
        Debug.WriteLine($"MaxSpeciesID: {personal.MaxSpeciesID}");
        if (!generator.CanGenerateEggs)
        {
            TrackingCount = personal.MaxSpeciesID;
            Debug.WriteLine($"Egg dex generation skipped: {sav.Version} (Gen{sav.Generation}) does not support eggs.");
            return 0;
        }

        // Sequential execution: the legalization engine (TryAPIConvert / GenerateEgg) is NOT thread-safe.
        // 串行执行：合法化引擎（TryAPIConvert / GenerateEgg）不是线程安全的。
        for (int id = 1; id <= personal.MaxSpeciesID; id++)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            var s = (Species)id;
            if (!personal.IsSpeciesInGame((ushort)s))
            {
                TrackingCount++;
                continue;
            }
            if (!Breeding.CanHatchAsEgg((ushort)s) || !Breeding.CanHatchAsEgg((ushort)s, 0, context))
            {
                TrackingCount++;
                continue;
            }

            try
            {
                // ShowdownSet only parses English species names
                // The generated egg will inherit language from trainer info (tr)
                // ShowdownSet 只能解析英文物种名
                // 生成的蛋会从训练家信息 (tr) 继承语言
                var blank = EntityBlank.GetBlank(tr);
                blank.Species = (ushort)s;
                blank.Form = 0;
                blank.Version = tr.Version;
                var eggTemplate = new RegenTemplate(blank, tr.Generation) { Shiny = false };
                eggTemplate.Regen.Extra.ShinyType = Shiny.Never;
                var pk = tr.GenerateEgg(eggTemplate, out var result);
                if (result == LegalizationResult.Regenerated && pk.IsEgg)
                {
                    onGenerated(pk);
                    successCount++;
                }
                else
                {
                    failCount++;
                    if (failCount <= 10) // Only log first 10 failures to avoid spam
                        Debug.WriteLine($"Failed to generate egg for {s}: result={result}, IsEgg={pk?.IsEgg}");
                }
            }
            catch (Exception ex)
            {
                failCount++;
                if (failCount <= 10) // Only log first 10 failures
                    Debug.WriteLine($"Exception generating egg for {s}: {ex.Message}");
            }
            finally
            {
                TrackingCount++;
            }
        }
        
        Debug.WriteLine($"Egg dex generation complete: {successCount} success, {failCount} failures.");
        return successCount;
    }

}
