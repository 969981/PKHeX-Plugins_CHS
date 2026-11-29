using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using PKHeX.Core.Enhancements;

namespace AutoModPlugins;

/// <summary>
/// Logic that loads a <see cref="ShowdownSet"/>.
/// 加载 <see cref="ShowdownSet"/> 的逻辑。
/// </summary>
public static class ShowdownSetLoader
{
    // Initialized during plugin setup
    public static ISaveFileProvider SaveFileEditor { private get; set; } = null!;
    public static IPKMView PKMEditor { private get; set; } = null!;

    private static TranslationContext Translation => WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage);

    private static string Tr(string key, string fallback) => Translation.GetTranslatedText(key, fallback) ?? fallback;

    private static string Tf(string key, string fallback, params object[] args) => string.Format(Tr(key, fallback), args);

    private static string CurrentALMVersion => ALMVersion.Versions.AlmVersionCurrent?.ToString() ?? "Unknown";

    private static string CurrentPKHeXVersion => ALMVersion.Versions.CoreVersionCurrent?.ToString() ?? "Unknown";

    /// <summary>
    /// Imports <see cref="ShowdownSet"/> list(s) originating from a concatenated list.
    /// 从连接列表导入 <see cref="ShowdownSet"/> 列表。
    /// </summary>
    /// <param name="source">Text containing <see cref="ShowdownSet"/> data</param>
    public static void Import(string source)
    {
        if (ShowdownUtil.IsTeamBackup(source))
        {
            var teams = ShowdownTeamSet.GetTeams(source);
            var names = teams.Select(z => z.Summary);
            WinFormsUtil.Alert(Tr("ShowdownSetLoader_Alert_GeneratingTeams", "Generating the following teams:"), string.Join(Environment.NewLine, names));
            Import(teams.SelectMany(z => z.Team).ToList());
            return;
        }

        var sets = ShowdownUtil.ShowdownSets(source);
        Import(sets);
    }

    /// <summary>
    /// Imports <see cref="ShowdownSet"/> list(s).
    /// 导入 <see cref="ShowdownSet"/> 列表。
    /// </summary>
    /// <param name="sets">Text containing <see cref="ShowdownSet"/> data</param>
    public static void Import(IEnumerable<string> sets)
    {
        var entries = sets.Select(ShowdownImportSupport.ParseSet).ToList();
        Import(entries);
    }

    /// <summary>
    /// Import Showdown Sets and alert user of any messages intended.
    /// 导入 Showdown Set 并提示用户任何预期消息。
    /// </summary>
    /// <param name="sets">Data to be loaded</param>
    /// <param name="skipDialog">Prevents creating dialog messages</param>
    public static void Import(IReadOnlyList<ShowdownSet> sets, bool skipDialog = false)
    {
        AutoModErrorCode result;
        if (sets.Count == 1)
        {
            result = ImportSetToTabs(sets[0], skipDialog);
        }
        else
        {
            var replace = (Control.ModifierKeys & Keys.Alt) != 0;
            result = ImportSetsToBoxes(sets, replace);
        }

        var message = result.GetMessage();
        if (!string.IsNullOrEmpty(message))
            WinFormsUtil.Alert(message);
    }

    /// <summary>
    /// Imports a single set to tabs.
    /// 将单个 Set 导入到标签页。
    /// </summary>
    private static AutoModErrorCode ImportSetToTabs(ShowdownSet set, bool skipDialog = false)
    {
        var preparation = ShowdownImportSupport.Prepare([set], SaveFileEditor.SAV.Generation);
        var regen = preparation.Regens[0];
        if (preparation.Issues.Count != 0)
        {
            ShowParseIssues(preparation.Issues);
            return AutoModErrorCode.CODE_SILENT;
        }

        if (!skipDialog && DialogResult.Yes != WinFormsUtil.Prompt(MessageBoxButtons.YesNo, Tr("ShowdownSetLoader_Prompt_Import", "Import this set?"), regen.Text))
        {
            return AutoModErrorCode.NoSingleImport;
        }

        Debug.WriteLine($"Commencing Import of {GameInfo.Strings.Species[set.Species]}");
        var timer = Stopwatch.StartNew();

        var sav = SaveFileEditor.SAV;
        var almres = sav.GetLegalFromSet(regen);
        var legal = almres.Created;
        var msg = almres.Status;
        timer.Stop();

        if (msg is LegalizationResult.VersionMismatch)
        {
            var errorstr = Tf("ALM_Error_Mismatch",
                "Version mismatch between ALM and PKHeX.\n\nCurrent ALM version: {0}\nCurrent PKHeX version: {1}\n\nClick the \"Wiki\" button to learn how to fix this error.",
                CurrentALMVersion,
                CurrentPKHeXVersion);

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

            return AutoModErrorCode.VersionMismatch;
        }

        if (msg is LegalizationResult.Timeout or LegalizationResult.Failed)
        {
            Legalizer.Dump(regen, msg == LegalizationResult.Failed);

            string? analysis = null;
            if (msg is LegalizationResult.Failed)
            {
                analysis = regen.SetAnalysis(sav, legal);
            }

            var summary = analysis == null
                ? (msg == LegalizationResult.Failed
                    ? Tr("ShowdownSetLoader_Single_ResultFailed", "Set failed to generate.")
                    : Tr("ShowdownSetLoader_Single_ResultTimedOut", "Set timed out."))
                : Tf("ShowdownSetLoader_Single_ResultInvalid", "Set Invalid: {0}", analysis);
            var invalid_set_error = ComposeFailureMessage(summary, GetSingleFallbackSuggestions());
            var error = WinFormsUtil.ALMErrorBasic(invalid_set_error);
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

            return AutoModErrorCode.CODE_SILENT;
        }

        Debug.WriteLine("Single Set Genning Complete. Loading final data to tabs.");
        PKMEditor.PopulateFields(legal);

        var timespan = timer.Elapsed;
        Debug.WriteLine($"Time to complete {nameof(ImportSetToTabs)}: {timespan.Minutes:00} minutes {timespan.Seconds:00} seconds {timespan.Milliseconds / 10:00} milliseconds");
        return AutoModErrorCode.None;
    }

    /// <summary>
    /// Function that generates legal PKM objects from ShowdownSets and views them/sets them in boxes.
    /// 从 ShowdownSets 生成合法的 PKM 对象并查看/设置到盒子中的函数。
    /// </summary>
    /// <param name="sets">A list of ShowdownSet(s) that need to be generated</param>
    /// <param name="replace">A boolean that determines if current Pokémon will be replaced or not</param>
    private static AutoModErrorCode ImportSetsToBoxes(IReadOnlyList<ShowdownSet> sets, bool replace)
    {
        var timer = Stopwatch.StartNew();
        var sav = SaveFileEditor.SAV;
        var BoxData = sav.BoxData;
        var start = SaveFileEditor.CurrentBox * sav.BoxSlotCount;
        var preparation = ShowdownImportSupport.Prepare(sets, sav.Generation);
        if (preparation.Issues.Count != 0)
        {
            ShowParseIssues(preparation.Issues);
            return AutoModErrorCode.CODE_SILENT;
        }

        Debug.WriteLine($"Commencing Import of {sets.Count} set(s).");
        AutoModErrorCode result;
        List<RegenTemplate> invalid, timeout;
        try
        {
            result = sav.ImportToExisting(preparation.Regens, BoxData, out invalid, out timeout, start, replace);
        }
        finally
        {
            SaveFileEditor.ReloadSlots();
        }
        if (timeout.Count > 0 || invalid.Count > 0)
        {
            var errorstr = Tf("ShowdownSetLoader_Batch_ResultSummary", "{0} set(s) timed out and {1} set(s) are invalid.", timeout.Count, invalid.Count)
                           + FormatGenerationFallback(sav, timeout, invalid);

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
        }

        if (result is AutoModErrorCode.VersionMismatch)
        {
            var errorstr = Tf("ALM_Error_Mismatch",
                "Version mismatch between ALM and PKHeX.\n\nCurrent ALM version: {0}\nCurrent PKHeX version: {1}\n\nClick the \"Wiki\" button to learn how to fix this error.",
                CurrentALMVersion,
                CurrentPKHeXVersion);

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

            return AutoModErrorCode.VersionMismatch;
        }

        // Partial imports may already have written valid slots; refresh before returning the error.
        Debug.WriteLine("Multi Set Genning Complete. Setting data to the save file and reloading view.");
        // Debug Statements
        timer.Stop();
        var timespan = timer.Elapsed;
        Debug.WriteLine($"Time to complete {nameof(ImportSetsToBoxes)}: {timespan.Minutes:00} minutes {timespan.Seconds:00} seconds {timespan.Milliseconds / 10:00} milliseconds");
        return result;
    }

    private static void ShowParseIssues(IReadOnlyList<ShowdownImportParseIssue> issues)
    {
        var localization = BattleTemplateParseErrorLocalization.Get(WinFormsTranslator.CurrentLanguage);
        var sb = new StringBuilder();
        foreach (var issue in issues)
        {
            sb.AppendLine(issue.Summary);
            foreach (var error in issue.Errors)
                sb.AppendLine($"- {error.Humanize(localization)}");
            sb.AppendLine();
        }

        WinFormsUtil.Alert(
            Tf("ShowdownSetLoader_ParseIssues_Title", "Detected {0} set(s) with unsupported or malformed lines.", issues.Count),
            sb.ToString().TrimEnd(),
            BuildFallbackBlock(GetParseFallbackSuggestions()));
    }

    private static string FormatGenerationFallback(SaveFile sav, IReadOnlyList<RegenTemplate> timeout, IReadOnlyList<RegenTemplate> invalid)
    {
        static IEnumerable<string> GetSummaries(IEnumerable<RegenTemplate> templates) =>
            templates.Take(5).Select(t => t.Text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? GameInfo.Strings.Species[t.Species]);

        var sb = new StringBuilder();
        sb.AppendLine().AppendLine();
        sb.Append(Tr("ShowdownSetLoader_Help_Generation", "Refer to the wiki for more help on generating sets correctly."));
        if (invalid.Count > 0)
            sb.AppendLine().AppendLine().Append(Tf("ShowdownSetLoader_Batch_InvalidSets", "Invalid sets: {0}", string.Join(", ", GetSummaries(invalid))));
        if (timeout.Count > 0)
            sb.AppendLine().Append(Tf("ShowdownSetLoader_Batch_TimeoutSets", "Timed out sets: {0}", string.Join(", ", GetSummaries(timeout))));
        AppendInvalidDiagnostics(sb, sav, invalid);
        sb.AppendLine().AppendLine().Append(Tr("ShowdownSetLoader_Batch_SkippedSets", "The failed sets were skipped and were not imported."));
        sb.AppendLine().AppendLine().Append(BuildFallbackBlock(GetBatchFallbackSuggestions()));
        sb.AppendLine().AppendLine().Append(Tr("ShowdownSetLoader_Help_ReportIssue", "If you are sure this set is valid, please create an issue on GitHub and upload the error_log.txt file in the issue."));
        return sb.ToString();
    }

    private static void AppendInvalidDiagnostics(StringBuilder sb, SaveFile sav, IReadOnlyList<RegenTemplate> invalid)
    {
        if (invalid.Count == 0)
            return;

        sb.AppendLine().AppendLine().Append(Tr("ShowdownSetLoader_Batch_DiagnosticHeader", "Diagnostic details:"));
        foreach (var regen in invalid.Take(3))
        {
            var attempt = sav.GetLegalFromSet(regen);
            var summary = regen.Text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? GameInfo.Strings.Species[regen.Species];
            var analysis = regen.SetAnalysis(sav, attempt.Created).Replace(Environment.NewLine, $"{Environment.NewLine}  ");
            sb.AppendLine()
                .Append("- ")
                .Append(summary)
                .Append(": ")
                .Append(analysis);
        }
    }

    private static string ComposeFailureMessage(string summary, IReadOnlyList<string> suggestions)
    {
        var sb = new StringBuilder(summary);
        sb.AppendLine().AppendLine().Append(Tr("ShowdownSetLoader_Help_Generation", "Refer to the wiki for more help on generating sets correctly."));
        sb.AppendLine().AppendLine().Append(BuildFallbackBlock(suggestions));
        sb.AppendLine().AppendLine().Append(Tr("ShowdownSetLoader_Help_ReportIssue", "If you are sure this set is valid, please create an issue on GitHub and upload the error_log.txt file in the issue."));
        return sb.ToString();
    }

    private static string BuildFallbackBlock(IReadOnlyList<string> suggestions)
    {
        var sb = new StringBuilder(Tr("ShowdownSetLoader_Fallback_Title", "Fallback suggestions:"));
        for (int i = 0; i < suggestions.Count; i++)
            sb.AppendLine().Append(i + 1).Append(". ").Append(suggestions[i]);
        return sb.ToString();
    }

    private static IReadOnlyList<string> GetSingleFallbackSuggestions() =>
    [
        Tr("ShowdownSetLoader_Fallback_Single_1", "Keep `.Moves=$suggest` and relax move, ball, mark, or size constraints."),
        Tr("ShowdownSetLoader_Fallback_Single_2", "Remove the strictest batch lines first, then import the base Showdown set."),
        Tr("ShowdownSetLoader_Fallback_Single_3", "If only a few fields are unsupported, import first and finish them with PKHeX batch editing."),
    ];

    private static IReadOnlyList<string> GetBatchFallbackSuggestions() =>
    [
        Tr("ShowdownSetLoader_Fallback_Batch_1", "Relax the strictest legality requirements first, especially marks, ribbons, ball, scale, and met date."),
        Tr("ShowdownSetLoader_Fallback_Batch_2", "Keep `.Moves=$suggest` and avoid over-constraining manual moves when the encounter pool is narrow."),
        Tr("ShowdownSetLoader_Fallback_Batch_3", "If one attribute is impossible in the target game, import the closest legal result first and then batch-edit the non-legality-sensitive fields."),
    ];

    private static IReadOnlyList<string> GetParseFallbackSuggestions() =>
    [
        Tr("ShowdownSetLoader_Fallback_Parse_1", "Remove the lines listed above and retry."),
        Tr("ShowdownSetLoader_Fallback_Parse_2", "Keep `.Moves=$suggest` and let ALM fill moves automatically."),
        Tr("ShowdownSetLoader_Fallback_Parse_3", "If a ball, mark, scale, or date is too strict, import the base Showdown set first and finish the extra fields with PKHeX batch editing."),
    ];

    /// <summary>
    /// Sets API legality settings.
    /// 设置 API 合法性设置。
    /// </summary>
    public static void SetAPILegalitySettings(PluginSettings settings)
    {
        APILegality.UseTrainerData = settings.UseTrainerFolder;
        TrainerSettings.DefaultOT = settings.DefaultOT;
        TrainerSettings.DefaultTID16 = settings.DefaultTID16;
        TrainerSettings.DefaultSID16 = settings.DefaultSID16;
        APILegality.SetAllLegalRibbons = settings.SetAllLegalRibbons;
        APILegality.SetMatchingBalls = settings.SetMatchingBalls;
        APILegality.ForceSpecifiedBall = settings.ForceSpecifiedBall;
        APILegality.MatchRequestedBuild = settings.MatchRequestedBuild;
        APILegality.RequestedNatureMatchPolicy = settings.RequestedNatureMatchPolicy;
        APILegality.MatchRequestedEVs = settings.MatchRequestedEVs;
        APILegality.ConstrainedIVStrategy = settings.ConstrainedIVStrategy;
        APILegality.UseCompetitiveMarkings = settings.UseCompetitiveMarkings;
        APILegality.UseMarkings = settings.UseMarkings;
        APILegality.EnableDevMode = settings.EnableDevMode;
        APILegality.GameVersionPriority = settings.GameVersionPriority;
        settings.PriorityOrder = APILegality.PriorityOrder = SettingsUtil.SanitizePriorityOrder(settings.PriorityOrder);
        APILegality.SetBattleVersion = settings.SetBattleVersion;
        APILegality.AllowTrainerOverride = settings.AllowTrainerOverride;
        APILegality.Timeout = settings.Timeout;
        APILegality.ForceLevel100for50 = settings.ForceLevel100for50;
        APILegality.ExportFormat = settings.ExportFormat;
        APILegality.RandTypes = settings.RandomTypes;
        Legalizer.EnableEasterEggs = settings.EnableEasterEggs;
        SmogonGenner.PromptForImport = settings.PromptForSmogonImport;
        ModLogic.Config = new LivingDexConfig
        {
            IncludeForms = settings.IncludeForms,
            SetShiny = settings.SetShiny,
            SetAlpha = settings.SetAlpha,
            UseRecommendedBattleBuild = settings.UseRecommendedBattleBuild,
            UseRecommendedBattleNature = settings.UseRecommendedBattleNature,
            UseRecommendedBattleIVs = settings.UseRecommendedBattleIVs,
            UseRecommendedBattleEVs = settings.UseRecommendedBattleEVs,
            UseRecommendedBattleMoves = settings.UseRecommendedBattleMoves,
            UseLivingDexMinimumLevel = settings.UseLivingDexMinimumLevel,
            LivingDexMinimumLevelPriority = settings.LivingDexMinimumLevelPriority,
            CustomShowdownSets = settings.LivingDexCustomShowdownSets,
            LivingDexTargetVersion = settings.LivingDexTargetVersion,
            LivingDexTargetGeneration = settings.LivingDexTargetGeneration,
            TransferVersion = settings.TransferVersion,
            UseMultiProcessWorker = settings.UseMultiProcessWorker,
            WorkerCount = settings.WorkerCount,
            WorkerExecutablePath = settings.WorkerExecutablePath,
        };

        if (APILegality.UseCompetitiveMarkings)
            MarkingApplicator.MarkingMethod = APILegality.CompetitiveMarking;

        if (APILegality.EnableDevMode && settings.LatestAllowedVersion == "0.0.0.0")
        {
            settings.LatestAllowedVersion = ALMVersion.Versions.CoreVersionLatest?.ToString() ?? "0.0.0.0";
            APILegality.LatestAllowedVersion = settings.LatestAllowedVersion;
        }
        else
        {
            APILegality.LatestAllowedVersion = settings.LatestAllowedVersion;
        }

        var validPriorities = Enum.GetValues<EncounterTypeGroup>()
            .Where(static ep => ep != (EncounterTypeGroup)0)
            .ToArray();
        settings.PrioritizeEncounters = [.. settings.PrioritizeEncounters
            .Where(ep => validPriorities.Contains(ep))
            .Distinct()];

        foreach (var ep in validPriorities)
        {
            if (!settings.PrioritizeEncounters.Contains(ep))
                settings.PrioritizeEncounters.Add(ep);
        }
        EncounterMovesetGenerator.PriorityList = settings.PrioritizeEncounters;
    }
}
