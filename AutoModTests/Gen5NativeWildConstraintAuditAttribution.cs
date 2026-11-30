using System;
using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

/// <summary>Separate canonical match from possible native source. Never relax production acceptance.</summary>
[Trait("Category", "LongRunning")]
public static class Gen5NativeWildConstraintAuditAttribution
{
    [Fact]
    public static void AmbiguousNativeOriginCandidates()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        int combinations = 0, total = 0, legal = 0, canonical = 0, alternate = 0, missing = 0;
        int exactRange = 0, overlapOnly = 0;
        foreach (var version in new[] { GameVersion.B, GameVersion.W, GameVersion.B2, GameVersion.W2 })
        {
            bool sequel = version is GameVersion.B2 or GameVersion.W2;
            ushort[] speciesList = sequel ? [36, 62, 91, 121, 186, 208, 350] : [62, 186, 586];
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            foreach (ushort species in speciesList)
            {
                combinations++;
                byte ratio = PersonalTable.B2W2[species].Gender;
                var search = new PK5 { Species = species, Version = version, CurrentLevel = 100 };
                var slots = EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
                    .OfType<EncounterSlot5>().Where(e => e.Species == species && e.Form == 0 &&
                        e.Version == version && !e.IsHiddenGrotto && e.Ability == AbilityPermission.Any12 &&
                        e.Shiny == Shiny.Random).ToArray();
                slots.Should().NotBeEmpty();
                var q = EncounterCriteria.Unrestricted with
                {
                    Nature = Nature.Modest, Shiny = Shiny.Never, Ability = AbilityPermission.OnlyFirst, Mutations = 0,
                    IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31, IV_ATK = 0, IV_SPE = 0,
                    HiddenPowerType = 0,
                };
                APILegality.TryGetGen5OrdinaryWildPID(trainer.ID32, ratio, q, 0x9E3779B9,
                    out uint pid, out _).Should().BeTrue();
                APILegality.TryGetGen5OrdinaryWildOptimumIV(q, out uint iv).Should().BeTrue();
                int c = 0, a = 0, m = 0, bad = 0;
                foreach (var slot in slots)
                {
                    var pk = slot.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                    pk.PID = pid;
                    pk.Gender = EntityGender.GetFromPIDAndRatio(pid, ratio);
                    pk.Nature = q.Nature;
                    pk.RefreshAbility((int)(pid >> 16) & 1);
                    pk.IV32 = iv;
                    for (int level = slot.LevelMin; level <= slot.LevelMax; level++)
                    {
                        total++;
                        pk.MetLevel = pk.CurrentLevel = (byte)level;
                        pk.ResetPartyStats();
                        pk.RefreshChecksum();
                        var la = new LegalityAnalysis(pk);
                        if (!la.Valid)
                        {
                            bad++;
                            Console.WriteLine($"GEN5_ORIGIN_ILLEGAL,{version},{species},{slot.Location},{slot.Type},{level},{la.Report().Replace('\n',' ').Replace('\r',' ')}");
                            continue;
                        }
                        legal++;
                        bool Same(IEncounterable e) => e is EncounterSlot5 b && !b.IsHiddenGrotto &&
                            b.Version == slot.Version && b.Species == slot.Species && b.Form == slot.Form &&
                            b.Location == slot.Location && b.Type == slot.Type &&
                            b.LevelMin <= pk.MetLevel && pk.MetLevel <= b.LevelMax;
                        if (Same(la.EncounterOriginal)) { c++; canonical++; continue; }

                        // The original Core enumerator yields all matching encounters, not
                        // just the canonical legal match selected by LegalityAnalysis.
                        var candidates = EncounterGenerator5.Instance.GetEncounters(pk, la.Info).ToArray();
                        int index = Array.FindIndex(candidates, Same);
                        int exactIndex = Array.FindIndex(candidates, e => Same(e) && e is EncounterSlot5 b &&
                            b.LevelMin == slot.LevelMin && b.LevelMax == slot.LevelMax);
                        if (exactIndex >= 0) exactRange++;
                        else if (index >= 0) overlapOnly++;
                        var original = la.EncounterOriginal;
                        string origin = original is EncounterSlot5 native
                            ? $"{native.Species}:{native.Form}:{native.Location}:{native.Type}:{native.LevelMin}-{native.LevelMax}"
                            : $"{original.GetType().Name}:{original.Species}";
                        Console.WriteLine($"GEN5_ORIGIN_ORDER,{version},{species},{slot.Location},{slot.Type},{slot.LevelMin}-{slot.LevelMax},{level},original={origin},directIndex={index},exactRangeIndex={exactIndex},count={candidates.Length}");
                        if (index >= 0) { a++; alternate++; }
                        else { m++; missing++; }
                        Console.WriteLine($"GEN5_ORIGIN_CANDIDATE,{version},{species},{slot.Location},{slot.Type},{level},canonical={la.EncounterOriginal.Species},directIndex={index},count={candidates.Length}");
                    }
                }
                Console.WriteLine($"GEN5_ORIGIN_SUMMARY,{version},{species},slots={slots.Length},canonical={c},alternate={a},missing={m},illegal={bad}");
            }
        }
        combinations.Should().Be(20);
        total.Should().BeGreaterThan(0);
        (canonical + alternate + missing).Should().Be(legal);
        Console.WriteLine($"GEN5_ORIGIN_RESULT,combinations={combinations},total={total},legal={legal},canonical={canonical},alternate={alternate},missing={missing},illegal={total-legal}");
        Console.WriteLine($"GEN5_ORIGIN_RANGE_RESULT,exactRange={exactRange},overlapOnly={overlapOnly}");
        (exactRange + overlapOnly).Should().Be(alternate);
        // Both existing Core baselines classify every audited legal sample as a candidate.
        // Guard against a silent loss of candidate coverage or legality in later changes.
        missing.Should().Be(0);
        legal.Should().Be(total);
        // Research classification only. A candidate in the enumeration is
        // not proof of actual provenance, nor permission to change the strict gate.
    }
}
