using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Trait("Category", "LongRunning")]
public static class Gen5NativeWildConstraintAuditFixedCoverage
{
    [Fact]
    public static void FixedRatioDirectNativeCoverage()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        int wild = 0, statics = 0, variableWild = 0, variableStatic = 0;
        int attempted = 0, legal = 0, matched = 0, maxCandidates = 0;
        int recovered = 0, maxSlotChecks = 0, maxLevelChecks = 0;
        var failures = new List<string>();
        foreach (var version in new[] { GameVersion.B, GameVersion.W, GameVersion.B2, GameVersion.W2 })
        {
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            for (ushort species = 1; species <= 649; species++)
            {
                var search = new PK5 { Species = species, Version = version, CurrentLevel = 100 };
                var direct = EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
                    .Where(e => e.Species == species && e.Form == 0).ToArray();
                var w = direct.OfType<EncounterSlot5>().Where(e => e.Version == version &&
                    !e.IsHiddenGrotto && e.Ability == AbilityPermission.Any12 && e.Shiny == Shiny.Random).ToArray();
                var t = direct.OfType<EncounterStatic5>().Where(e =>
                    e.IsWildCorrelationPID && !e.IsEgg && !e.IsRoaming && e.FixedBall == Ball.None &&
                    e.Gender == FixedGenderUtil.GenderRandom && e.Ability == AbilityPermission.Any12).ToArray();
                byte ratio = PersonalTable.B2W2[species].Gender;
                if (ratio is not (0 or 254 or 255))
                {
                    if (w.Length != 0) variableWild++;
                    if (t.Length != 0) variableStatic++;
                    continue;
                }
                if (w.Length != 0) { wild++; Audit(w, ratio, "wild"); }
                if (t.Length != 0) { statics++; Audit(t, ratio, "static"); }
            }

            void Audit(IReadOnlyList<IEncounterable> slots, byte ratio, string family)
            {
                foreach (var shiny in new[] { Shiny.Always, Shiny.Never })
                foreach (int mask in new[] { 0, 3 })
                foreach (var ability in new[] { AbilityPermission.OnlyFirst, AbilityPermission.OnlySecond })
                {
                    attempted++;
                    var q = EncounterCriteria.Unrestricted with
                    {
                        Nature = Nature.Modest, Shiny = shiny, Ability = ability, Mutations = 0,
                        Gender = ratio == 0 ? Gender.Male : ratio == 254 ? Gender.Female : EncounterCriteria.Unrestricted.Gender,
                        IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                        IV_ATK = (sbyte)(mask == 0 ? 31 : 0), IV_SPE = (sbyte)(mask == 0 ? 31 : 0),
                        HiddenPowerType = 0,
                    };
                    string key = $"{version},{slots[0].Species},{family},{shiny},{mask},{ability}";
                    if (!APILegality.TryGetGen5OrdinaryWildPID(trainer.ID32, ratio, q,
                            unchecked(0x9E3779B9u * (uint)attempted), out uint pid, out int count) ||
                        !APILegality.TryGetGen5OrdinaryWildOptimumIV(q, out uint iv))
                    { failures.Add($"{key},solver"); continue; }
                    maxCandidates = Math.Max(maxCandidates, count);
                    bool anyLegal = false, exact = false;
                    int slotChecks = 0, levelChecks = 0;
                    string lastReason = "no candidate";
                    foreach (var enc in slots)
                    {
                        slotChecks++;
                        if (enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted) is not PK5 pk)
                        { lastReason = "format"; continue; }
                        pk.PID = pid;
                        pk.Gender = EntityGender.GetFromPIDAndRatio(pid, ratio);
                        pk.Nature = q.Nature;
                        pk.RefreshAbility((int)(pid >> 16) & 1);
                        pk.IV32 = iv;
                        // First test native constructor's level; then every
                        // other level explicitly permitted by this same slot.
                        int originalLevel = pk.MetLevel;
                        var levels = Enumerable.Repeat(originalLevel, 1)
                            .Concat(Enumerable.Range(enc.LevelMin, enc.LevelMax - enc.LevelMin + 1)
                                .Where(level => level != originalLevel));
                        foreach (int level in levels)
                        {
                            levelChecks++;
                            pk.MetLevel = (byte)level;
                            pk.CurrentLevel = (byte)level;
                            pk.ResetPartyStats();
                            pk.RefreshChecksum();
                            if (pk.ID32 != trainer.ID32 || pk.IsShiny != (shiny == Shiny.Always) ||
                                pk.Nature != q.Nature || (pk.IV32 & 0x3FFFFFFF) != iv ||
                                pk.Gender != (ratio == 0 ? 0 : ratio == 254 ? 1 : 2) ||
                                !q.IsSatisfiedAbility((int)(pid >> 16) & 1) || !q.IsSatisfiedHiddenPower(iv) ||
                                MonochromeRNG.GetBitXor(pk, pid) != 0)
                            { lastReason = "constraint"; continue; }
                            var la = new LegalityAnalysis(pk);
                            if (!la.Valid)
                            { lastReason = $"illegal,{la.Report().Replace('\n', ' ').Replace('\r', ' ')}"; continue; }
                            anyLegal = true;
                            bool same = (enc, la.EncounterOriginal) switch
                            {
                                (EncounterSlot5 a, EncounterSlot5 b) => !b.IsHiddenGrotto && a.Version == b.Version &&
                                    a.Species == b.Species && a.Form == b.Form && a.Location == b.Location && a.Type == b.Type &&
                                    b.LevelMin <= pk.MetLevel && pk.MetLevel <= b.LevelMax,
                                (EncounterStatic5 a, EncounterStatic5 b) => b.IsWildCorrelationPID && !b.IsEgg && !b.IsRoaming &&
                                    a.Species == b.Species && a.Form == b.Form && a.Location == b.Location && a.Level == b.Level,
                                _ => false,
                            };
                            if (!same)
                            { lastReason = $"attribution,{la.EncounterOriginal}"; continue; }
                            exact = true;
                            break;
                        }
                        if (exact) break;
                    }
                    maxSlotChecks = Math.Max(maxSlotChecks, slotChecks);
                    maxLevelChecks = Math.Max(maxLevelChecks, levelChecks);
                    if (anyLegal) legal++;
                    if (!exact) { failures.Add($"{key},{lastReason}"); continue; }
                    if (slotChecks > 1 || levelChecks > 1)
                    {
                        recovered++;
                        Console.WriteLine($"GEN5_FIXED_COVERAGE_RECOVERED,{key},slots={slotChecks},levels={levelChecks}");
                    }
                    matched++;
                }
            }
        }
        foreach (string failure in failures)
            Console.WriteLine($"GEN5_FIXED_COVERAGE_FAILURE,{failure}");
        Console.WriteLine($"GEN5_FIXED_COVERAGE_RESULT,wild={wild},static={statics},variableWild={variableWild},variableStatic={variableStatic},attempted={attempted},legal={legal},matched={matched},maxPIDCandidates={maxCandidates},recovered={recovered},maxSlotChecks={maxSlotChecks},maxLevelChecks={maxLevelChecks},failures={failures.Count}");
        wild.Should().Be(97);
        statics.Should().Be(36);
        variableWild.Should().Be(912);
        variableStatic.Should().Be(16);
        attempted.Should().Be((wild + statics) * 8);
        failures.Should().BeEmpty("every candidate must preserve native legality and source attribution; exceptions require separate research");
    }
}
