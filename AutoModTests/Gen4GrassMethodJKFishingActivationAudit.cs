using System;
using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

// Research-only: no changes to generation or production eligibility.
[Trait("Category", "LongRunning")]
public static class Gen4GrassMethodJKFishingActivationAudit
{
    private readonly record struct ExactCaptureLevel(byte LevelMin, byte LevelMax) : ILevelRange;

    [Fact]
    public static void FiveVersionsThreeRodsActivationAndLevelAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        TestUtil.InitializePKHeXEnvironment();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        int checks = 0, slots = 0, frames = 0;
        foreach (var version in new[] { GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS })
        {
            bool hgss = version is GameVersion.HG or GameVersion.SS;
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            foreach (var rod in new[] { SlotType4.Old_Rod, SlotType4.Good_Rod, SlotType4.Super_Rod })
            {
                EncounterSlot4? enc = null;
                foreach (ushort species in new ushort[] { 129, 118, 72, 60, 54, 339, 223, 120, 90, 116, 170, 211, 130, 119, 130, 318, 366 })
                {
                    var pk = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
                    enc = EncounterMovesetGenerator.GenerateEncounters(pk, trainer, ReadOnlyMemory<ushort>.Empty, version)
                        .OfType<EncounterSlot4>().FirstOrDefault(e => e.Species == species && e.Version == version &&
                            e.Type == rod && e.Form == 0 && e.FixedBall == Ball.None &&
                            !e.IsRerollMinimum31 && !e.Parent.IsCoronetFeebasArea &&
                            e.LevelMin < e.LevelMax);
                    if (enc is not null)
                        break;
                }
                enc.Should().NotBeNull($"ordinary variable-level {rod} in {version}");
                var slot = enc!;
                int rate = rod switch { SlotType4.Old_Rod => 25, SlotType4.Good_Rod => 50, _ => 75 };
                (hgss ? MethodK.IsEncounterCheckApplicable(rod) : MethodJ.IsEncounterCheckApplicable(rod)).Should().BeTrue();
                int nonePass = 0, pressurePass = 0, suction = 0;
                foreach (var lead in new[] { LeadRequired.None, LeadRequired.PressureHustleSpirit })
                {
                    for (uint roll = 0; roll <= ushort.MaxValue; roll++)
                    {
                        uint seed = (roll << 16) | 0x1234u;
                        LeadSeed actual;
                        bool accepted = hgss
                            ? MethodK.CheckEncounterActivation(slot, seed, lead, out actual)
                            : MethodJ.CheckEncounterActivation(slot, seed, lead, out actual);
                        bool direct = hgss ? roll % 100 < rate + 50 : roll / 656 < rate;
                        bool boost = hgss && !direct && lead == LeadRequired.None && roll % 100 < (rate + 50) * 2;
                        if (accepted != (direct || boost) ||
                            accepted && (actual.Seed != LCRNG.Prev(seed) ||
                                actual.Lead != (boost ? LeadRequired.SuctionCups : lead)))
                            throw new InvalidOperationException($"Activation mismatch {version}/{rod} roll={roll} lead={lead}");
                        if (accepted && lead == LeadRequired.None) nonePass++;
                        if (accepted && lead == LeadRequired.PressureHustleSpirit) pressurePass++;
                        if (boost) suction++;
                        checks++;
                    }
                }

                // Native forward generator supplies a correlated PID origin.
                // Verify a level-aware reverse frame and native level roll.
                var pi = PersonalTable.HGSS[slot.Species];
                for (uint i = 0; i < 8; i++)
                {
                    var pk = slot.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                    uint initial = unchecked(0x9E3779B9u * i + 0x12345678u + slot.Species);
                    uint origin = hgss ? slot.SetRandomK(pk, pi, EncounterCriteria.Unrestricted, initial)
                        : slot.SetRandomJ(pk, pi, EncounterCriteria.Unrestricted, initial);
                    byte level = pk.MetLevel;
                    level.Should().BeInRange(slot.LevelMin, slot.LevelMax);
                    var exact = new ExactCaptureLevel(level, level);
                    var reverse = hgss ? MethodK.GetSeed(slot, origin, exact) : MethodJ.GetSeed(slot, origin, exact);
                    reverse.IsValid.Should().BeTrue($"{version}/{rod} species={slot.Species} origin={origin:X8}");
                    uint levelState = hgss ? MethodK.SkipToLevelRand(slot, reverse.Seed, reverse.Lead)
                        : MethodJ.SkipToLevelRand(slot, reverse.Seed);
                    levelState.Should().Be(LCRNG.Next3(reverse.Seed));
                    uint actualLevel = hgss ? MethodK.GetRandomLevel(slot, levelState >> 16, reverse.Lead)
                        : MethodJ.GetRandomLevel(slot, levelState >> 16, reverse.Lead);
                    actualLevel.Should().Be(level);
                    frames++;
                }
                slots++;
                Console.WriteLine($"Gen4 fishing activation version={version} rod={rod} species={slot.Species} location={slot.Location} slot={slot.SlotNumber} levelMin={slot.LevelMin} levelMax={slot.LevelMax} nonePass={nonePass} pressurePass={pressurePass} suction={suction} frames=8");
            }
        }
        slots.Should().Be(15);
        checks.Should().Be(15 * 2 * 65536);
        frames.Should().Be(120);
        Console.WriteLine($"Gen4 fishing activation total slots={slots} checks={checks} frames={frames}");
    }
}
