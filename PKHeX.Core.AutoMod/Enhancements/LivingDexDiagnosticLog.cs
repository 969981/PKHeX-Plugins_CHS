using System;
using System.Linq;
using System.Text;

namespace PKHeX.Core.AutoMod;

public sealed record LivingDexRuntimeDiagnostic(
    string PluginVersion,
    string CorePath,
    string CoreTimestampUtc,
    string CoreSha256);

public static class LivingDexDiagnosticLog
{
    public static string CreateText(LivingDexGenerationSummary summary, LivingDexRuntimeDiagnostic runtime)
    {
        var sb = new StringBuilder(32_768);
        sb.AppendLine("PKHeX AutoMod Living Dex Diagnostic Log");
        sb.AppendLine($"CreatedUtc={DateTime.UtcNow:O}");
        sb.AppendLine($"PluginVersion={runtime.PluginVersion}");
        sb.AppendLine($"CorePath={runtime.CorePath}");
        sb.AppendLine($"CoreTimestampUtc={runtime.CoreTimestampUtc}");
        sb.AppendLine($"CoreSha256={runtime.CoreSha256}");
        sb.AppendLine($"Generated={summary.Generated}");
        sb.AppendLine($"ProcessedTargets={summary.ProcessedTargets}");
        sb.AppendLine($"FailedTargets={summary.FailedTargets.Length}");
        sb.AppendLine($"Cancelled={summary.Cancelled}");

        if (summary.Configuration is { } cfg)
        {
            sb.AppendLine();
            sb.AppendLine("[Configuration]");
            sb.AppendLine($"SaveVersion={cfg.SaveVersion}");
            sb.AppendLine($"Context={cfg.Context}");
            sb.AppendLine($"Generation={cfg.Generation}");
            sb.AppendLine($"IncludeForms={cfg.LivingDex.IncludeForms}");
            sb.AppendLine($"SetShiny={cfg.LivingDex.SetShiny}");
            sb.AppendLine($"SetAlpha={cfg.LivingDex.SetAlpha}");
            sb.AppendLine($"GameVersionPriority={cfg.GameVersionPriority}");
            sb.AppendLine($"PriorityOrder={string.Join(',', cfg.PriorityOrder)}");
            sb.AppendLine($"UseTrainerData={cfg.UseTrainerData}");
            sb.AppendLine($"TrainerOT={cfg.TrainerOT}");
            sb.AppendLine($"TrainerTID16={cfg.TrainerTID16}");
            sb.AppendLine($"TrainerSID16={cfg.TrainerSID16}");
            sb.AppendLine($"TrainerLanguage={cfg.TrainerLanguage}");
            sb.AppendLine($"ConfiguredTrainerOT={cfg.ConfiguredTrainerOT}");
            sb.AppendLine($"ConfiguredTrainerTID16={cfg.ConfiguredTrainerTID16}");
            sb.AppendLine($"ConfiguredTrainerSID16={cfg.ConfiguredTrainerSID16}");
            sb.AppendLine($"SetAllLegalRibbons={cfg.SetAllLegalRibbons}");
            sb.AppendLine($"SetBattleVersion={cfg.SetBattleVersion}");
            sb.AppendLine($"SetMatchingBalls={cfg.SetMatchingBalls}");
            sb.AppendLine($"ForceSpecifiedBall={cfg.ForceSpecifiedBall}");
            sb.AppendLine($"EncounterPriority={string.Join(',', cfg.EncounterPriority)}");
            sb.AppendLine($"UseRecommendedBattleBuild={cfg.LivingDex.UseRecommendedBattleBuild}");
            sb.AppendLine($"UseRecommendedBattleNature={cfg.LivingDex.UseRecommendedBattleNature}");
            sb.AppendLine($"UseRecommendedBattleIVs={cfg.LivingDex.UseRecommendedBattleIVs}");
            sb.AppendLine($"UseRecommendedBattleEVs={cfg.LivingDex.UseRecommendedBattleEVs}");
            sb.AppendLine($"UseRecommendedBattleMoves={cfg.LivingDex.UseRecommendedBattleMoves}");
            sb.AppendLine($"TransferVersion={cfg.LivingDex.TransferVersion}");
            sb.AppendLine($"TargetVersion={cfg.LivingDex.LivingDexTargetVersion}");
            sb.AppendLine($"TargetGeneration={cfg.LivingDex.LivingDexTargetGeneration}");
            sb.AppendLine($"CustomShowdownSetsLength={cfg.LivingDex.CustomShowdownSets?.Length ?? 0}");
        }

        sb.AppendLine();
        sb.AppendLine("[FailureCategories]");
        foreach (var group in summary.TargetResults.Where(z => !z.Succeeded).GroupBy(z => z.FailureReason).OrderBy(z => z.Key))
            sb.AppendLine($"{group.Key}={group.Count()}");

        sb.AppendLine();
        sb.AppendLine("[UnownSearch]");
        var unown = summary.TargetResults.Where(z => z.Target.Species == (ushort)Species.Unown).ToArray();
        sb.AppendLine($"ReverseAccepted={unown.Count(z => z.UnownSearch.AcceptedReverse)}");
        sb.AppendLine($"ReverseSlots={unown.Sum(z => z.UnownSearch.ReverseSlots)}");
        sb.AppendLine($"CandidatePids={unown.Sum(z => z.UnownSearch.CandidatePids)}");
        sb.AppendLine($"RandomFallbackCalls={unown.Sum(z => z.UnownSearch.RandomFallbackCalls)}");
        sb.AppendLine();
        sb.AppendLine("[ClassicEggSearch]");
        sb.AppendLine($"TargetsAttempted={summary.TargetResults.Count(z => z.EggSearch.Attempts > 0)}");
        sb.AppendLine($"TargetsWithHit={summary.TargetResults.Count(z => z.EggSearch.Hits > 0)}");
        sb.AppendLine($"Attempts={summary.TargetResults.Sum(z => z.EggSearch.Attempts)}");
        sb.AppendLine($"Hits={summary.TargetResults.Sum(z => z.EggSearch.Hits)}");
        sb.AppendLine($"CandidatePids={summary.TargetResults.Sum(z => z.EggSearch.CandidatePids)}");
        sb.AppendLine($"FallbackCalls={summary.TargetResults.Sum(z => z.EggSearch.FallbackCalls)}");
        sb.AppendLine();
        sb.AppendLine("[SlowestTargets]");
        foreach (var result in summary.TargetResults.OrderByDescending(z => z.ElapsedMilliseconds).Take(20))
            sb.AppendLine($"Species={result.Target.Species}; Form={result.Target.Form}; ElapsedMs={result.ElapsedMilliseconds:F3}; Succeeded={result.Succeeded}");
        sb.AppendLine();
        sb.AppendLine("[Targets]");
        foreach (var result in summary.TargetResults)
        {
            sb.AppendLine($"Species={result.Target.Species}; Form={result.Target.Form}; FormArgument={result.Target.FormArgument}; Succeeded={result.Succeeded}; FailureReason={result.FailureReason}; ElapsedMs={result.ElapsedMilliseconds:F3}; ActualShiny={result.ActualShiny}; ShinyLockPolicyApplied={result.ShinyLockPolicyApplied}; UnownReverseAccepted={result.UnownSearch.AcceptedReverse}; UnownCandidatePids={result.UnownSearch.CandidatePids}; UnownFallbackCalls={result.UnownSearch.RandomFallbackCalls}; EggAttempts={result.EggSearch.Attempts}; EggHits={result.EggSearch.Hits}; EggCandidatePids={result.EggSearch.CandidatePids}; EggFallbackCalls={result.EggSearch.FallbackCalls}");
            foreach (var attempt in result.Attempts)
            {
                sb.AppendLine($"  SourceVersion={attempt.SourceVersion}; EncounterType={attempt.EncounterType}; Stage={attempt.Stage}; Succeeded={attempt.Succeeded}; FailureReason={attempt.FailureReason}");
                AppendReport(sb, attempt.LegalityReport);
            }
            if (result.Attempts.Length == 0)
                AppendReport(sb, result.FinalLegalityReport);
        }
        return sb.ToString();
    }

    private static void AppendReport(StringBuilder sb, string report)
    {
        if (string.IsNullOrWhiteSpace(report))
            return;
        foreach (var line in report.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
            sb.Append("    ").AppendLine(line);
    }
}
