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

    [Fact]
    public static void FiveVersionsMultipleSpeciesOptimumAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        var compared = new HashSet<(ushort, int)>();
        int total = 0, shinyHits = 0, nonshinyHits = 0, referenceCases = 0;
        foreach (var version in new[] { GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS })
        {
            bool hgss = version is GameVersion.HG or GameVersion.SS;
            ushort[] speciesPool = hgss ? [16, 19, 161, 163] : [399, 396, 403, 401];
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            int versionCases = 0, versionShiny = 0, versionNonshiny = 0;
            foreach (ushort species in speciesPool)
            {
                var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
                var eligible = EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
                    .OfType<EncounterSlot4>()
                    .Where(e => e.Species == species && e.Version == version && e.Type == SlotType4.Grass &&
                        e.LevelMin == e.LevelMax && e.FixedBall == Ball.None && !e.IsRerollMinimum31 &&
                        e.Form == 0 && (hgss ? !MethodK.IsLevelRand(e) : !MethodJ.IsLevelRand(e)))
                    .GroupBy(e => e.Location).Select(g => g.First()).Take(2).ToArray();
                eligible.Length.Should().Be(2);
                foreach (var enc in eligible)
                foreach (int mask in new[] { 0, 3 })
                {
                    var request = EncounterCriteria.Unrestricted with
                    {
                        Shiny = Shiny.Always, Nature = mask == 0 ? Nature.Modest : Nature.Quiet,
                        IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                        IV_ATK = (sbyte)(mask == 0 ? 31 : 0), IV_SPE = (sbyte)(mask == 0 ? 31 : 0),
                    };
                    var shiny = APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(enc, trainer, request,
                        out _, out _, out int vectors);
                    if (shiny is not null)
                    {
                        Verify(shiny, enc, trainer, request);
                        versionShiny++;
                    }
                    if (compared.Add((species, mask)))
                    {
                        var full = APILegality.TryGenerateGen4GrassMethodJKBestShiny(enc, trainer, request, out int keys, out _);
                        keys.Should().Be(524288);
                        (shiny is null).Should().Be(full is null);
                        if (full is not null)
                        {
                            Verify(full, enc, trainer, request);
                            Score(shiny!).Should().Be(Score(full));
                        }
                        referenceCases++;
                    }
                    var nonshinyRequest = request with { Shiny = Shiny.Never };
                    var normal = APILegality.TryGenerateGen4GrassMethodJKBestNonshiny(enc, trainer, nonshinyRequest,
                        out int patterns, out int states);
                    patterns.Should().BeInRange(1, 187);
                    states.Should().BeInRange(0, patterns * 6);
                    if (normal is not null)
                    {
                        Verify(normal, enc, trainer, nonshinyRequest);
                        versionNonshiny++;
                    }
                    Console.WriteLine($"Gen4 grass optimum version={version} species={species} location={enc.Location} slot={enc.SlotNumber} mask={mask} shinyScore={(shiny is null ? -1 : Score(shiny))} nonshinyScore={(normal is null ? -1 : Score(normal))} vectors={vectors} patterns={patterns} states={states}");
                    versionCases++;
                }
            }
            versionCases.Should().Be(16);
            total += versionCases;
            shinyHits += versionShiny;
            nonshinyHits += versionNonshiny;
            Console.WriteLine($"Gen4 grass optimum version={version} cases={versionCases} shinyHits={versionShiny} nonshinyHits={versionNonshiny}");
        }
        total.Should().Be(80);
        referenceCases.Should().Be(16);
        Console.WriteLine($"Gen4 grass optimum total={total} shinyHits={shinyHits} nonshinyHits={nonshinyHits} referenceCases={referenceCases}");

        static int Score(PK4 pk)
        {
            int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
            return ivs.Count(v => v == 31) * 256 + ivs.Sum();
        }

        static void Verify(PK4 pk, EncounterSlot4 enc, SimpleTrainerInfo trainer, EncounterCriteria request)
        {
            pk.ID32.Should().Be(trainer.ID32);
            pk.IsShiny.Should().Be(request.Shiny == Shiny.Always);
            pk.Nature.Should().Be(request.Nature);
            if (request.IV_ATK == 0) pk.IV_ATK.Should().Be(0);
            if (request.IV_SPE == 0) pk.IV_SPE.Should().Be(0);
            MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
            var la = new LegalityAnalysis(pk);
            la.Valid.Should().BeTrue(la.Report());
            var matched = la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which;
            matched.Version.Should().Be(enc.Version);
            matched.Species.Should().Be(enc.Species);
            matched.Location.Should().Be(enc.Location);
            matched.Type.Should().Be(enc.Type);
            pk.MetLevel.Should().Be(enc.LevelMin);
        }
    }

    [Fact]
    public static void IdentityXorSwitchAndConstraintOptimumAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        int total = 0, hits = 0, misses = 0, rebuilds = 0, warm = 0;
        APILegality.ClearGen4WildShinyIndexCacheForAudit();
        uint[] xors = [0, 65535, 12345 ^ 54321, 0];
        for (int phase = 0; phase < xors.Length; phase++)
        {
            uint xor = xors[phase];
            int phaseCases = 0, phaseHits = 0;
            foreach (var version in new[] { GameVersion.Pt, GameVersion.HG })
            {
                ushort species = version == GameVersion.Pt ? (ushort)403 : (ushort)19;
                // Distinct ID32 values with the same XOR must share only the
                // raw index, never a cached PKM or an encounter result.
                ushort tid = version == GameVersion.Pt ? (ushort)10011 : (ushort)52006;
                var trainer = new SimpleTrainerInfo(version)
                {
                    OT = "ALMUT", TID16 = tid, SID16 = (ushort)(tid ^ xor),
                };
                var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
                var enc = EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
                    .OfType<EncounterSlot4>()
                    .First(e => e.Species == species && e.Version == version && e.Type == SlotType4.Grass &&
                        e.LevelMin == e.LevelMax && e.FixedBall == Ball.None && !e.IsRerollMinimum31 &&
                        e.Form == 0 && (version == GameVersion.HG ? !MethodK.IsLevelRand(e) : !MethodJ.IsLevelRand(e)));
                for (int mask = 0; mask < 4; mask++)
                {
                    uint raw = 0x3FFFFFFF;
                    if ((mask & 1) != 0) raw &= ~(31u << 5);
                    if ((mask & 2) != 0) raw &= ~(31u << 15);
                    var request = EncounterCriteria.Unrestricted with
                    {
                        Mutations = 0, Shiny = Shiny.Always,
                        Nature = mask < 2 ? Nature.Modest : Nature.Quiet,
                        Gender = (mask & 1) == 0 ? Gender.Male : Gender.Female,
                        Ability = (mask & 2) == 0 ? AbilityPermission.OnlyFirst : AbilityPermission.OnlySecond,
                        IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                        IV_ATK = (sbyte)((mask & 1) == 0 ? 31 : 0),
                        IV_SPE = (sbyte)((mask & 2) == 0 ? 31 : 0),
                    };
                    if (mask != 0)
                        request = request with { HiddenPowerType = (sbyte)HiddenPower.GetType(raw) };
                    var indexed = APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(enc, trainer, request,
                        out bool hit, out int keys, out int vectors);
                    hit.Should().Be(phaseCases > 0 || phase == 3, "three distinct XORs remain cached, including the returning first XOR");
                    keys.Should().Be(hit ? 0 : 524288);
                    if (hit) warm++; else rebuilds++;
                    var reference = APILegality.TryGenerateGen4GrassMethodJKBestShiny(enc, trainer, request,
                        out int refKeys, out _);
                    refKeys.Should().Be(524288);
                    (indexed is null).Should().Be(reference is null);
                    if (indexed is not null)
                    {
                        Verify(indexed, enc, trainer, request);
                        Verify(reference!, enc, trainer, request);
                        Score(indexed).Should().Be(Score(reference!));
                        hits++;
                        phaseHits++;
                    }
                    else misses++;
                    Console.WriteLine($"Gen4 grass identity phase={phase} xor={xor} version={version} mask={mask} hit={hit} keys={keys} vectors={vectors} score={(indexed is null ? -1 : Score(indexed))}");
                    phaseCases++;
                    total++;
                }
            }
            phaseCases.Should().Be(8);
            Console.WriteLine($"Gen4 grass identity phase={phase} xor={xor} cases={phaseCases} found={phaseHits}");
        }
        total.Should().Be(32);
        warm.Should().Be(29);
        rebuilds.Should().Be(3);
        Console.WriteLine($"Gen4 grass identity total={total} found={hits} misses={misses} warm={warm} rebuilds={rebuilds}");

        static int Score(PK4 pk)
        {
            int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
            return ivs.Count(v => v == 31) * 256 + ivs.Sum();
        }

        static void Verify(PK4 pk, EncounterSlot4 enc, SimpleTrainerInfo trainer, EncounterCriteria request)
        {
            pk.ID32.Should().Be(trainer.ID32);
            pk.IsShiny.Should().BeTrue();
            pk.Nature.Should().Be(request.Nature);
            pk.Gender.Should().Be((byte)request.Gender);
            request.IsSatisfiedAbility((int)(pk.PID & 1)).Should().BeTrue();
            if (request.IV_ATK == 0) pk.IV_ATK.Should().Be(0);
            if (request.IV_SPE == 0) pk.IV_SPE.Should().Be(0);
            if (request.IsSpecifiedHiddenPower())
                request.IsSatisfiedHiddenPower(pk.IV32 & 0x3FFFFFFF).Should().BeTrue();
            MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
            var la = new LegalityAnalysis(pk);
            la.Valid.Should().BeTrue(la.Report());
            var matched = la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which;
            matched.Version.Should().Be(enc.Version);
            matched.Species.Should().Be(enc.Species);
            matched.Location.Should().Be(enc.Location);
            matched.Type.Should().Be(enc.Type);
            pk.MetLevel.Should().Be(enc.LevelMin);
        }
    }

    // Research-only: native level-aware frame verification for ordinary
    // variable-level encounters with no separate encounter activation roll.
    // Do not dispatch from production until the observed domains are known.
    [Fact]
    public static void FishingThreeRodsExactForwardReverseAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        int total = 0, maxStates = 0, slotCount = 0;
        var watch = Stopwatch.StartNew();
        foreach (var version in new[] { GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS })
        {
            bool hgss = version is GameVersion.HG or GameVersion.SS;
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            foreach (var rod in new[] { SlotType4.Old_Rod, SlotType4.Good_Rod, SlotType4.Super_Rod })
            {
                EncounterSlot4? selected = null;
                foreach (ushort species in new ushort[] { 129, 118, 72, 60, 54, 339, 223, 120, 90, 116, 170, 211, 130, 119, 318, 366 })
                {
                    if (PersonalTable.HGSS[species].FormCount > 1)
                        continue;
                    var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
                    selected = EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
                        .OfType<EncounterSlot4>().FirstOrDefault(e => e.Species == species && e.Version == version &&
                            e.Type == rod && e.Form == 0 && e.FixedBall == Ball.None &&
                            !e.IsRerollMinimum31 && !e.Parent.IsCoronetFeebasArea &&
                            e.LevelMin >= 2 && (hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e)));
                    if (selected is not null)
                        break;
                }
                selected.Should().NotBeNull($"{version}/{rod}");
                var enc = selected!;
                var pi = PersonalTable.HGSS[enc.Species];
                int slotCases = 0;
                for (uint i = 0; i < 4; i++)
                {
                    var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                    uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + enc.Species);
                    if (hgss)
                        enc.SetRandomK(source, pi, EncounterCriteria.Unrestricted, seed);
                    else
                        enc.SetRandomJ(source, pi, EncounterCriteria.Unrestricted, seed);
                    uint iv = source.IV32 & 0x3FFFFFFF;
                    foreach (bool shiny in new[] { false, true })
                    {
                        ushort tid = (ushort)(12345 + i);
                        ushort sid = (ushort)(tid ^ (source.PID >> 16) ^ (source.PID & 0xFFFF) ^ (shiny ? 0u : 8u));
                        var identity = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = tid, SID16 = sid };
                        byte level = source.MetLevel;
                        var request = EncounterCriteria.Unrestricted with
                        {
                            Shiny = shiny ? Shiny.Always : Shiny.Never, Nature = source.Nature,
                            Gender = (Gender)source.Gender,
                            Ability = (source.PID & 1) == 0 ? AbilityPermission.OnlyFirst : AbilityPermission.OnlySecond,
                            HiddenPowerType = (sbyte)HiddenPower.GetType(iv), Mutations = 0,
                            LevelMin = level, LevelMax = level,
                            IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                            IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                            IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
                        };
                        var result = APILegality.TryGenerateGen4FishingMethodJKExact(enc, identity, request, level, out int states);
                        result.Should().NotBeNull($"{version}/{rod} species={enc.Species} level={level} seed={seed:X8} shiny={shiny}");
                        var pk = result!;
                        pk.ID32.Should().Be(identity.ID32);
                        pk.IsShiny.Should().Be(shiny);
                        pk.Nature.Should().Be(source.Nature);
                        pk.Gender.Should().Be(source.Gender);
                        (pk.PID & 1).Should().Be(source.PID & 1);
                        (pk.IV32 & 0x3FFFFFFF).Should().Be(iv);
                        pk.MetLevel.Should().Be(level);
                        MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
                        var la = new LegalityAnalysis(pk);
                        la.Valid.Should().BeTrue(la.Report());
                        var matched = la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which;
                        matched.Version.Should().Be(version);
                        matched.Species.Should().Be(enc.Species);
                        matched.Location.Should().Be(enc.Location);
                        matched.Type.Should().Be(rod);
                        states.Should().BeInRange(1, 6);
                        maxStates = Math.Max(maxStates, states);
                        APILegality.TryGenerateGen4FishingMethodJKExact(enc, identity, request,
                            (byte)(enc.LevelMax + 1), out int rejected).Should().BeNull();
                        rejected.Should().Be(0);
                        slotCases++;
                    }
                }
                total += slotCases;
                slotCount++;
                Console.WriteLine($"Gen4 fishing exact version={version} rod={rod} species={enc.Species} location={enc.Location} levelMin={enc.LevelMin} levelMax={enc.LevelMax} cases={slotCases}");
            }
        }
        slotCount.Should().Be(15);
        total.Should().Be(120);
        Console.WriteLine($"Gen4 fishing exact total={total} slots={slotCount} maxStates={maxStates} elapsedMs={watch.Elapsed.TotalMilliseconds:F3}");
    }

    private readonly record struct ExactCaptureLevel(byte LevelMin, byte LevelMax) : ILevelRange;

    [Fact]
    public static void RandomLevelMethodJKForwardReverseAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        int total = 0, slots = 0, maxStates = 0;
        var watch = Stopwatch.StartNew();
        foreach (var version in new[] { GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS })
        {
            bool hgss = version is GameVersion.HG or GameVersion.SS;
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            var eligible = new List<EncounterSlot4>();
            foreach (ushort species in new ushort[] { 41, 74, 72, 54, 60, 129, 118, 194, 79, 92, 66, 95 })
            {
                if (PersonalTable.HGSS[species].FormCount > 1)
                    continue;
                var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
                eligible.AddRange(EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
                    .OfType<EncounterSlot4>()
                    .Where(e => e.Species == species && e.Version == version && e.LevelMin < e.LevelMax &&
                        e.FixedBall == Ball.None && !e.IsRerollMinimum31 && e.Form == 0 &&
                        (hgss ? MethodK.IsLevelRand(e) && !MethodK.IsEncounterCheckApplicable(e.Type)
                            : MethodJ.IsLevelRand(e) && !MethodJ.IsEncounterCheckApplicable(e.Type))));
            }
            var selected = eligible.GroupBy(e => e.Type).Select(g => g.First()).Take(2).ToArray();
            selected.Should().NotBeEmpty($"variable-level ordinary encounter in {version}");
            int cases = 0;
            foreach (var enc in selected)
            {
                var pi = PersonalTable.HGSS[enc.Species];
                var observedLevels = new HashSet<byte>();
                for (uint i = 0; i < 8; i++)
                {
                    var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                    uint initial = unchecked(0x9E3779B9u * i + 0x12345678u + enc.Species);
                    uint origin = hgss ? enc.SetRandomK(source, pi, EncounterCriteria.Unrestricted, initial)
                        : enc.SetRandomJ(source, pi, EncounterCriteria.Unrestricted, initial);
                    byte level = source.MetLevel;
                    observedLevels.Add(level);
                    level.Should().BeInRange(enc.LevelMin, enc.LevelMax);
                    APILegality.TryGenerateGen4SurfMethodJKExact(enc, trainer,
                        EncounterCriteria.Unrestricted, (byte)(enc.LevelMax + 1), out int rejectedStates)
                        .Should().BeNull();
                    rejectedStates.Should().Be(0);
                    var exact = new ExactCaptureLevel(level, level);
                    var forwardLead = hgss ? MethodK.GetSeed(enc, origin, exact) : MethodJ.GetSeed(enc, origin, exact);
                    forwardLead.IsValid.Should().BeTrue($"forward seed {origin:X8}, level {level}");
                    GetLevel(enc, hgss, forwardLead).Should().Be(level);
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
                        var pk = APILegality.TryGenerateGen4SurfMethodJKExact(enc, identity, request, level, out int states);
                        pk.Should().NotBeNull($"version {version} species {enc.Species} type {enc.Type} level {level} shiny {shiny}");
                        pk!.ID32.Should().Be(identity.ID32);
                        pk.IsShiny.Should().Be(shiny);
                        pk.Nature.Should().Be(source.Nature);
                        pk.Gender.Should().Be(source.Gender);
                        (pk.PID & 1).Should().Be(source.PID & 1);
                        (pk.IV32 & 0x3FFFFFFF).Should().Be(iv);
                        pk.MetLevel.Should().Be(level);
                        states.Should().BeInRange(1, 6);
                        maxStates = Math.Max(maxStates, states);
                        cases++;
                    }
                }
                slots++;
                Console.WriteLine($"Gen4 random level slot version={version} species={enc.Species} type={enc.Type} location={enc.Location} slot={enc.SlotNumber} min={enc.LevelMin} max={enc.LevelMax} distinctLevels={observedLevels.Count} cases=16");
            }
            total += cases;
            Console.WriteLine($"Gen4 random level version={version} slots={selected.Length} cases={cases}");
        }
        total.Should().Be(slots * 16);
        Console.WriteLine($"Gen4 random level total={total} slots={slots} maxStates={maxStates} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");

        static uint GetLevel(EncounterSlot4 enc, bool hgss, LeadSeed lead) => hgss
            ? MethodK.GetRandomLevel(enc, MethodK.SkipToLevelRand(enc, lead.Seed, lead.Lead) >> 16, lead.Lead)
            : MethodJ.GetRandomLevel(enc, MethodJ.SkipToLevelRand(enc, lead.Seed) >> 16, lead.Lead);

    }
}
