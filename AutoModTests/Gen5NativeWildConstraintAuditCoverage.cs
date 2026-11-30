using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Trait("Category", "LongRunning")]
public static class Gen5NativeWildConstraintAuditCoverage
{
    [Fact]
    public static void VariableRatioDirectNativeCoverage()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        int wild = 0, statics = 0, fixedWild = 0, fixedStatic = 0;
        int attempted = 0, legal = 0, matched = 0, maxCandidates = 0;
        var failures = new List<string>();
        foreach (var version in new[] { GameVersion.B, GameVersion.W, GameVersion.B2, GameVersion.W2 })
        {
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            for (ushort species = 1; species <= 649; species++)
            {
                var search = new PK5 { Species = species, Version = version, CurrentLevel = 100 };
                var direct = EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
                    .Where(e => e.Species == species && e.Form == 0).ToArray();
                var w = direct.OfType<EncounterSlot5>().FirstOrDefault(e => e.Version == version &&
                    !e.IsHiddenGrotto && e.Ability == AbilityPermission.Any12 && e.Shiny == Shiny.Random);
                var t = direct.OfType<EncounterStatic5>().FirstOrDefault(e =>
                    e.IsWildCorrelationPID && !e.IsEgg && !e.IsRoaming && e.FixedBall == Ball.None &&
                    e.Gender == FixedGenderUtil.GenderRandom && e.Ability == AbilityPermission.Any12);
                byte ratio = PersonalTable.B2W2[species].Gender;
                if (ratio is 0 or 254 or 255)
                {
                    if (w is not null) fixedWild++;
                    if (t is not null) fixedStatic++;
                    continue;
                }
                if (w is not null) { wild++; Audit(w, ratio, "wild"); }
                if (t is not null) { statics++; Audit(t, ratio, "static"); }
            }

            void Audit(IEncounterable enc, byte ratio, string family)
            {
                foreach (var shiny in new[] { Shiny.Always, Shiny.Never })
                foreach (int mask in new[] { 0, 3 })
                {
                    attempted++;
                    var q = EncounterCriteria.Unrestricted with
                    {
                        Nature = Nature.Modest, Shiny = shiny, Ability = AbilityPermission.OnlyFirst, Mutations = 0,
                        IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                        IV_ATK = (sbyte)(mask == 0 ? 31 : 0), IV_SPE = (sbyte)(mask == 0 ? 31 : 0),
                        HiddenPowerType = 0,
                    };
                    string key = $"{version},{enc.Species},{family},{shiny},{mask}";
                    if (!APILegality.TryGetGen5OrdinaryWildPID(trainer.ID32, ratio, q,
                            unchecked(0x9E3779B9u * (uint)attempted), out uint pid, out int count) ||
                        !APILegality.TryGetGen5OrdinaryWildOptimumIV(q, out uint iv))
                    { failures.Add($"{key},solver"); continue; }
                    maxCandidates = Math.Max(maxCandidates, count);
                    if (enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted) is not PK5 pk)
                    { failures.Add($"{key},format"); continue; }
                    pk.PID = pid;
                    pk.Gender = EntityGender.GetFromPIDAndRatio(pid, ratio);
                    pk.Nature = q.Nature;
                    pk.RefreshAbility((int)(pid >> 16) & 1);
                    pk.IV32 = iv;
                    pk.ResetPartyStats();
                    pk.RefreshChecksum();
                    if (pk.ID32 != trainer.ID32 || pk.IsShiny != (shiny == Shiny.Always) ||
                        pk.Nature != q.Nature || (pk.IV32 & 0x3FFFFFFF) != iv ||
                        !q.IsSatisfiedAbility((int)(pid >> 16) & 1) || !q.IsSatisfiedHiddenPower(iv) ||
                        MonochromeRNG.GetBitXor(pk, pid) != 0)
                    { failures.Add($"{key},constraint"); continue; }
                    var la = new LegalityAnalysis(pk);
                    if (!la.Valid)
                    { failures.Add($"{key},illegal,{la.Report().Replace('\n', ' ').Replace('\r', ' ')}"); continue; }
                    legal++;
                    bool same = (enc, la.EncounterOriginal) switch
                    {
                        (EncounterSlot5 a, EncounterSlot5 b) => !b.IsHiddenGrotto && a.Version == b.Version &&
                            a.Species == b.Species && a.Form == b.Form && a.Location == b.Location && a.Type == b.Type,
                        (EncounterStatic5 a, EncounterStatic5 b) => b.IsWildCorrelationPID && !b.IsEgg && !b.IsRoaming &&
                            a.Species == b.Species && a.Form == b.Form && a.Location == b.Location && a.Level == b.Level,
                        _ => false,
                    };
                    if (!same) { failures.Add($"{key},attribution,{la.EncounterOriginal}"); continue; }
                    matched++;
                }
            }
        }
        foreach (string failure in failures)
            Console.WriteLine($"GEN5_NATIVE_COVERAGE_FAILURE,{failure}");
        Console.WriteLine($"GEN5_NATIVE_COVERAGE_RESULT,wild={wild},static={statics},fixedWild={fixedWild},fixedStatic={fixedStatic},attempted={attempted},legal={legal},matched={matched},maxPIDCandidates={maxCandidates},failures={failures.Count}");
        wild.Should().Be(912);
        statics.Should().Be(16);
        fixedWild.Should().Be(97);
        fixedStatic.Should().Be(36);
        attempted.Should().Be((wild + statics) * 4);
        failures.Should().BeEmpty("every candidate must preserve native legality and source attribution; exceptions require separate research");
    }
}
