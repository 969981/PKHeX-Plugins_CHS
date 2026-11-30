using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

// Included by the existing specialist filter, with no production widening.
[Trait("Category", "LongRunning")]
public static class Gen4GrassMethodJKExactReversalAuditCoverage
{
    static Gen4GrassMethodJKExactReversalAuditCoverage() => TestUtil.InitializePKHeXEnvironment();

    [Fact]
    public static void FiveVersionsMultipleSpeciesAndLocations()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        int total = 0, speciesVersions = 0, slots = 0, maxStates = 0;
        var watch = Stopwatch.StartNew();
        foreach (var version in new[] { GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS })
        {
            bool hgss = version is GameVersion.HG or GameVersion.SS;
            ushort[] speciesPool = hgss ? [16, 19, 161, 163, 21, 10, 13, 187, 69] : [399, 396, 403, 401, 406, 265, 41, 74];
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            int versionSpecies = 0, versionSlots = 0, versionCases = 0;
            foreach (ushort species in speciesPool)
            {
                var pi = PersonalTable.HGSS[species];
                if (pi.FormCount > 1)
                    continue;
                var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
                var eligible = EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
                    .OfType<EncounterSlot4>()
                    .Where(e => e.Species == species && e.Version == version && e.Type == SlotType4.Grass &&
                        e.LevelMin == e.LevelMax && e.FixedBall == Ball.None && !e.IsRerollMinimum31 &&
                        e.Form == 0 && (hgss ? !MethodK.IsLevelRand(e) : !MethodJ.IsLevelRand(e)))
                    .GroupBy(e => e.Location).Select(g => g.First()).Take(2).ToArray();
                if (eligible.Length == 0)
                    continue;
                versionSpecies++;
                foreach (var enc in eligible)
                {
                    versionSlots++;
                    for (uint i = 0; i < 4; i++)
                    {
                        var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                        uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + species);
                        if (hgss)
                            enc.SetRandomK(source, pi, EncounterCriteria.Unrestricted, seed);
                        else
                            enc.SetRandomJ(source, pi, EncounterCriteria.Unrestricted, seed);
                        uint iv = source.IV32 & 0x3FFFFFFF;
                        foreach (bool shiny in new[] { false, true })
                        {
                            ushort tid = 12345;
                            ushort sid = (ushort)(tid ^ (source.PID >> 16) ^ (source.PID & 0xFFFF) ^ (shiny ? 0u : 8u));
                            var identity = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = tid, SID16 = sid };
                            var request = EncounterCriteria.Unrestricted with
                            {
                                Shiny = shiny ? Shiny.Always : Shiny.Never, Nature = source.Nature,
                                Gender = (Gender)source.Gender,
                                Ability = (source.PID & 1) == 0 ? AbilityPermission.OnlyFirst : AbilityPermission.OnlySecond,
                                HiddenPowerType = (sbyte)HiddenPower.GetType(iv),
                                IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                                IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                                IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
                            };
                            var result = APILegality.TryGenerateGen4GrassMethodJKExact(enc, identity, request, out int states);
                            result.Should().NotBeNull($"version {version} species {species} location {enc.Location} seed {seed:X8} shiny {shiny}");
                            var pk = result!;
                            pk.ID32.Should().Be(identity.ID32);
                            pk.IsShiny.Should().Be(shiny);
                            pk.Nature.Should().Be(source.Nature);
                            pk.Gender.Should().Be(source.Gender);
                            (pk.PID & 1).Should().Be(source.PID & 1);
                            (pk.IV32 & 0x3FFFFFFF).Should().Be(iv);
                            MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
                            var la = new LegalityAnalysis(pk);
                            la.Valid.Should().BeTrue(la.Report());
                            var matched = la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which;
                            matched.Version.Should().Be(version);
                            matched.Species.Should().Be(species);
                            matched.Location.Should().Be(enc.Location);
                            matched.Type.Should().Be(SlotType4.Grass);
                            pk.MetLevel.Should().Be(enc.LevelMin);
                            states.Should().BeInRange(1,6);
                            maxStates = Math.Max(maxStates, states);
                            versionCases++;
                        }
                    }
                    Console.WriteLine($"Gen4 grass coverage slot version={version} species={species} location={enc.Location} slot={enc.SlotNumber} level={enc.LevelMin} cases=8");
                }
                if (versionSpecies == 4)
                    break;
            }
            versionSpecies.Should().Be(4, $"at least four eligible ordinary fixed-level species in {version}");
            versionSlots.Should().BeInRange(4,8);
            versionCases.Should().Be(versionSlots * 8);
            speciesVersions += versionSpecies;
            slots += versionSlots;
            total += versionCases;
            Console.WriteLine($"Gen4 grass coverage version={version} species={versionSpecies} slots={versionSlots} exactCases={versionCases}");
        }
        speciesVersions.Should().Be(20);
        total.Should().Be(slots * 8);
        Console.WriteLine($"Gen4 grass coverage total={total} speciesVersions={speciesVersions} slots={slots} maxStates={maxStates} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
    }
}
