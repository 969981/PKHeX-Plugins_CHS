using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModTests;

// Diagnostic oracle: intentionally independent of the private production profile selector.
// Deviations are recorded, not automatically rejected, because encounter correlations can require legal fallback.
internal static class LivingDexAcceptanceAudit
{
    internal static void Write(GameVersion version, LivingDexConfig config, IReadOnlyList<PKM> generated, LivingDexGenerationSummary report, TimeSpan elapsed)
    {
        var output = Environment.GetEnvironmentVariable("CHS_LIVING_DEX_AUDIT");
        if (string.IsNullOrWhiteSpace(output))
            return;
        Directory.CreateDirectory(output);
        var mode = config.SetAlpha ? "alpha" : config.UseRecommendedBattleBuild ? "recommended" : config.SetShiny == true ? "shiny" : "normal";
        var rows = generated.Select(pk =>
        {
            var expected = Profile(pk);
            int[] actualIV = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
            int[] actualEV = [pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPA, pk.EV_SPD, pk.EV_SPE];
            int[] expectedIV = [31, expected.Nature is Nature.Timid or Nature.Quiet ? 0 : 31, 31, 31, 31, expected.Nature is Nature.Brave or Nature.Quiet ? 0 : 31];
            var legal = new LegalityAnalysis(pk);
            return new
            {
                pk.Species, pk.Form, FormArgument = pk is IFormArgument arg ? arg.FormArgument : 0u,
                Origin = pk.Version.ToString(), pk.IsShiny, Alpha = pk is IAlphaReadOnly alpha ? (bool?)alpha.IsAlpha : null,
                Nature = pk.Nature.ToString(), StatNature = pk.StatAlignment.ToString(), actualIV, actualEV, Moves = pk.Moves,
                ExpectedNature = config.UseRecommendedBattleBuild ? expected.Nature.ToString() : null,
                ExpectedIV = config.UseRecommendedBattleBuild ? expectedIV : null,
                ExpectedEV = config.UseRecommendedBattleBuild ? expected.EVs : null,
                NatureMatch = config.UseRecommendedBattleBuild ? (bool?)(pk.StatAlignment == expected.Nature) : null,
                IVMatch = config.UseRecommendedBattleBuild ? (bool?)actualIV.SequenceEqual(expectedIV) : null,
                EVMatch = config.UseRecommendedBattleBuild ? (bool?)actualEV.SequenceEqual(expected.EVs) : null,
                Legal = legal.Valid, Encounter = legal.EncounterOriginal?.GetType().Name, EncounterShiny = legal.EncounterOriginal?.Shiny.ToString(),
            };
        }).ToArray();
        var summary = new
        {
            Game = version.ToString(), Mode = mode, Core = typeof(PKM).Assembly.GetName().Version?.ToString(),
            ElapsedMilliseconds = elapsed.TotalMilliseconds, report.ProcessedTargets, report.Generated, report.Cancelled,
            FailedTargets = report.FailedTargets,
            SlowestTargets = report.TargetResults.OrderByDescending(x => x.ElapsedMilliseconds).Take(30).ToArray(),
            TargetResults = report.TargetResults.Select(x => new { x.Target, x.Succeeded, x.FailureReason, x.ElapsedMilliseconds, x.ActualShiny, x.ShinyLockPolicyApplied, x.UnownSearch, x.EggSearch }).ToArray(),
            ClassicEggSearch = new { TargetsAttempted = report.TargetResults.Count(x => x.EggSearch.Attempts > 0), TargetsWithHit = report.TargetResults.Count(x => x.EggSearch.Hits > 0), Attempts = report.TargetResults.Sum(x => x.EggSearch.Attempts), Hits = report.TargetResults.Sum(x => x.EggSearch.Hits), CandidatePids = report.TargetResults.Sum(x => x.EggSearch.CandidatePids), FallbackCalls = report.TargetResults.Sum(x => x.EggSearch.FallbackCalls) },
            EntriesPerSecond = elapsed.TotalSeconds > 0 ? report.Generated / elapsed.TotalSeconds : 0,
            Legal = rows.Count(x => x.Legal), Illegal = rows.Count(x => !x.Legal),
            Shiny = rows.Count(x => x.IsShiny), Alpha = rows.Count(x => x.Alpha == true),
            NonAlpha = rows.Count(x => x.Alpha == false),
            NatureMismatch = rows.Count(x => x.NatureMatch == false),
            IVMismatch = rows.Count(x => x.IVMatch == false),
            EVMismatch = rows.Count(x => x.EVMatch == false),
            EmptyMoves = rows.Count(x => x.Moves.All(m => m == 0)),
            Entries = rows,
        };
        File.WriteAllText(Path.Combine(output, $"{mode}-{version}.json"), JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static (Nature Nature, int[] EVs) Profile(PKM pk)
    {
        var p = pk.PersonalInfo;
        int atk = p.ATK, spa = p.SPA, def = p.DEF, spd = p.SPD, spe = p.SPE;
        if (def > 120 && def > spd + 15) return (Nature.Impish, [252, 0, 252, 0, 4, 0]);
        if (spd > 120 && spd > def + 15) return (Nature.Careful, [252, 0, 4, 0, 252, 0]);
        if (spe < 60 && atk > spa + 15) return (Nature.Brave, [252, 252, 4, 0, 0, 0]);
        if (spe < 60 && spa > atk + 15) return (Nature.Quiet, [252, 0, 0, 252, 4, 0]);
        if (atk > 90 && spa > 90 && Math.Abs(atk - spa) <= 10) return (Nature.Hasty, [0, 128, 0, 252, 0, 128]);
        if (atk > spa + 15 && (spe >= 70 || atk > 100)) return (Nature.Jolly, [0, 252, 0, 0, 4, 252]);
        if (spa > atk + 15 && (spe >= 70 || spa > 100)) return (Nature.Timid, [0, 0, 0, 252, 4, 252]);
        if (p.HP > 80 || def > 80 || spd > 80)
        {
            if (def > spd + 15) return (Nature.Impish, [252, 0, 252, 0, 4, 0]);
            if (spd > def + 15) return (Nature.Careful, [252, 0, 4, 0, 252, 0]);
        }
        return (Nature.Serious, [252, 0, 128, 0, 0, 128]);
    }
}
