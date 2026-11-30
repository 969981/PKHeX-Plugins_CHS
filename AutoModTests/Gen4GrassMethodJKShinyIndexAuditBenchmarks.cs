using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

// Name intentionally matches the existing specialist workflow filter.
// Test collections are serialized by xunit.runner.json.
[Trait("Category", "LongRunning")]
public static class Gen4GrassMethodJKShinyIndexAuditBenchmarks
{
    [Fact]
    public static void ColdWarmAndFullScan()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        var requests = new List<(EncounterSlot4 Slot, SimpleTrainerInfo Trainer, EncounterCriteria Criteria)>();
        foreach (var version in new[] { GameVersion.Pt, GameVersion.HG })
        {
            ushort species = version == GameVersion.Pt ? (ushort)399 : (ushort)16;
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
            var enc = EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
                .OfType<EncounterSlot4>()
                .First(e => e.Type == SlotType4.Grass && e.LevelMin == e.LevelMax && e.FixedBall == Ball.None &&
                    !e.IsRerollMinimum31 && e.Form == 0 &&
                    (version == GameVersion.HG ? !MethodK.IsLevelRand(e) : !MethodJ.IsLevelRand(e)));
            foreach (var nature in new[] { Nature.Modest, Nature.Timid })
            for (int mask = 0; mask < 4; mask++)
            {
                var criteria = EncounterCriteria.Unrestricted with
                {
                    Shiny = Shiny.Always, Nature = nature,
                    IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                    IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
                    IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
                };
                requests.Add((enc, trainer, criteria));
            }
        }
        requests.Count.Should().Be(16);
        var first = requests[0];
        var other = new SimpleTrainerInfo(first.Trainer.Version)
        {
            OT = "ALMUT", TID16 = 12345, SID16 = 12345,
        };
        // JIT warm-up, then force a cache miss for the target identity.
        APILegality.TryGenerateGen4GrassMethodJKBestShiny(first.Slot, first.Trainer, first.Criteria, out _, out _).Should().NotBeNull();
        APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(first.Slot, other, first.Criteria, out _, out _, out _);

        APILegality.ClearGen4WildShinyIndexCacheForAudit();

        var coldResults = new PK4?[requests.Count];
        var warmResults = new PK4?[requests.Count];
        var fullResults = new PK4?[requests.Count];
        var clock = new Stopwatch();
        long before = GC.GetAllocatedBytesForCurrentThread();
        clock.Start();
        coldResults[0] = APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(first.Slot, first.Trainer, first.Criteria,
            out bool coldHit, out int coldKeys, out int coldVectors);
        clock.Stop();
        long coldBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        double coldMs = clock.Elapsed.TotalMilliseconds;
        coldHit.Should().BeFalse();
        coldKeys.Should().Be(524288);
        coldResults[0].Should().NotBeNull();

        // Measure 16 identical requests on a warm index versus 16 full
        // scans. Assertions and independent post-validation are outside
        // the timing windows; no machine-dependent timing thresholds.
        int warmKeys = 0, warmHits = 0, warmVectors = 0;
        before = GC.GetAllocatedBytesForCurrentThread();
        clock.Restart();
        for (int i = 0; i < requests.Count; i++)
        {
            var q = requests[i];
            warmResults[i] = APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(q.Slot, q.Trainer, q.Criteria,
                out bool hit, out int keys, out int vectors);
            if (hit) warmHits++;
            warmKeys += keys;
            warmVectors += vectors;
        }
        clock.Stop();
        long warmBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        double warmMs = clock.Elapsed.TotalMilliseconds;
        int fullKeys = 0, fullStates = 0;
        before = GC.GetAllocatedBytesForCurrentThread();
        clock.Restart();
        for (int i = 0; i < requests.Count; i++)
        {
            var q = requests[i];
            fullResults[i] = APILegality.TryGenerateGen4GrassMethodJKBestShiny(q.Slot, q.Trainer, q.Criteria,
                out int keys, out int states);
            fullKeys += keys;
            fullStates += states;
        }
        clock.Stop();
        long fullBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        double fullMs = clock.Elapsed.TotalMilliseconds;

        warmHits.Should().Be(16);
        warmKeys.Should().Be(0);
        fullKeys.Should().Be(16 * 524288);
        for (int i = 0; i < requests.Count; i++)
        {
            var q = requests[i];
            warmResults[i].Should().NotBeNull();
            fullResults[i].Should().NotBeNull();
            Verify(warmResults[i]!, q.Slot, q.Trainer, q.Criteria);
            Verify(fullResults[i]!, q.Slot, q.Trainer, q.Criteria);
            Score(warmResults[i]!).Should().Be(Score(fullResults[i]!));
        }
        Score(coldResults[0]!).Should().Be(Score(fullResults[0]!));
        Console.WriteLine($"Gen4 grass JK benchmark coldMs={coldMs:F3} coldAllocatedBytes={coldBytes} coldKeys={coldKeys} coldVectors={coldVectors} warm16Ms={warmMs:F3} warmAllocatedBytes={warmBytes} warmHits={warmHits} warmKeys={warmKeys} warmVectors={warmVectors} full16Ms={fullMs:F3} fullAllocatedBytes={fullBytes} fullKeys={fullKeys} fullStates={fullStates}");
    }

    [Fact]
    public static void CompactRawIndexMatchesOriginalDomain()
    {
        // Reference is the original HashSet + LINQ implementation. Compare
        // every sorted vector, not just successful public optimum samples.
        // Timings and current-thread allocation are observational only.
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var watch = new Stopwatch();
        foreach (uint xor in new uint[] { 12345 ^ 54321, 0, 65535 })
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            watch.Restart();
            var expected = OriginalRows(xor);
            watch.Stop();
            double originalMs = watch.Elapsed.TotalMilliseconds;
            long originalBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            before = GC.GetAllocatedBytesForCurrentThread();
            watch.Restart();
            var actual = APILegality.BuildGen4GrassShinyIndexRows(xor);
            watch.Stop();
            double compactMs = watch.Elapsed.TotalMilliseconds;
            long compactBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            actual.Length.Should().Be(25);
            int vectors = 0;
            for (int nature = 0; nature < 25; nature++)
            {
                actual[nature].Length.Should().Be(expected[nature].Length);
                actual[nature].AsSpan().SequenceEqual(expected[nature]).Should().BeTrue($"xor {xor}, nature {nature}");
                vectors += actual[nature].Length;
            }
            Console.WriteLine($"Gen4 grass compact index xor={xor} rows=25 vectors={vectors} payloadBytes={vectors * 4L} originalMs={originalMs:F3} compactMs={compactMs:F3} originalAllocatedBytes={originalBytes} compactAllocatedBytes={compactBytes}");
        }

        static uint[][] OriginalRows(uint xor)
        {
            var buckets = Enumerable.Range(0, 25).Select(_ => new HashSet<uint>()).ToArray();
            Span<uint> seeds = stackalloc uint[LCRNG.MaxCountSeedsIV];
            for (uint key = 0; key < (1u << 19); key++)
            {
                uint low = key >> 3;
                uint high = low ^ xor ^ (key & 7);
                uint pid = (high << 16) | low;
                int count = LCRNGReversal.GetSeeds(seeds, low << 16, high << 16);
                for (int i = 0; i < count; i++)
                {
                    uint state = seeds[i];
                    if (ClassicEraRNG.GetSequentialPID(ref state) != pid)
                        continue;
                    buckets[(int)(pid % 25)].Add(ClassicEraRNG.GetSequentialIVs(ref state));
                }
            }
            return buckets.Select(b => b.OrderByDescending(ScoreRaw).ThenBy(v => v).ToArray()).ToArray();
        }

        static int ScoreRaw(uint iv)
        {
            int score = 0;
            for (int stat = 0; stat < 6; stat++)
            {
                int value = (int)((iv >> (stat * 5)) & 31);
                score += value + (value == 31 ? 256 : 0);
            }
            return score;
        }
    }

    [Fact]
    public static void NativeNatureHotLoopAllocationAudit()
    {
        // Exhaust the same shiny PID domain with each predicate, measure
        // allocations outside assertions, and compare acceptance bitsets.
        var criteria = EncounterCriteria.Unrestricted with { Nature = Nature.Modest };
        criteria = criteria with { Mutations = 0 };
        const uint xor = 12345 ^ 54321;
        const int count = 1 << 19;
        var baseline = new bool[count];
        var fast = new bool[count];
        var watch = new Stopwatch();
        criteria.IsSatisfiedNature(123u);
        APILegality.IsClassicPIDNatureSatisfied(criteria, 123u);
        long before = GC.GetAllocatedBytesForCurrentThread();
        watch.Start();
        for (uint key = 0; key < count; key++)
        {
            uint low = key >> 3;
            uint high = low ^ xor ^ (key & 7);
            baseline[key] = criteria.IsSatisfiedNature((high << 16) | low);
        }
        watch.Stop();
        double baselineMs = watch.Elapsed.TotalMilliseconds;
        long baselineBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        watch.Restart();
        for (uint key = 0; key < count; key++)
        {
            uint low = key >> 3;
            uint high = low ^ xor ^ (key & 7);
            fast[key] = APILegality.IsClassicPIDNatureSatisfied(criteria, (high << 16) | low);
        }
        watch.Stop();
        double fastMs = watch.Elapsed.TotalMilliseconds;
        long fastBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        fast.AsSpan().SequenceEqual(baseline).Should().BeTrue();
        // Cover every fixed nature, random nature, and mutation combinations
        // using upstream comparison as the reference.
        int checks = 0;
        foreach (var mutation in Enum.GetValues<EncounterMutation>())
        for (int n = 0; n <= 25; n++)
        for (uint i = 0; i < 250; i++)
        {
            var request = criteria with { Nature = (Nature)n, Mutations = mutation };
            uint pid = unchecked(i * 0x9E3779B9u);
            APILegality.IsClassicPIDNatureSatisfied(request, pid).Should().Be(request.IsSatisfiedNature(pid));
            checks++;
        }
        Console.WriteLine($"Gen4 grass nature hotloop keys={count} accepted={fast.Count(x => x)} extraChecks={checks} baselineMs={baselineMs:F3} fastMs={fastMs:F3} baselineAllocatedBytes={baselineBytes} fastAllocatedBytes={fastBytes}");
    }

    [Fact]
    public static void ClassicPIDNatureHotLoopFullSeedAudit()
    {
        // Historical event PIDs are not limited to the Gen4 shiny XOR domain.
        // Compare every 16-bit LCRNG origin for multiple fixed natures,
        // including adjusted PID high bits and both specified-nature guards.
        int checks = 0;
        foreach (var nature in new[] { Nature.Hardy, Nature.Modest, Nature.Timid, Nature.Quiet, Nature.Quirky })
        {
            var criteria = EncounterCriteria.Unrestricted with { Nature = nature, Mutations = 0 };
            for (uint seed = 0; seed <= ushort.MaxValue; seed++)
            {
                uint state = seed;
                uint pid = ClassicEraRNG.GetSequentialPID(ref state);
                for (int shape = 0; shape < 2; shape++)
                {
                    uint candidate = pid ^ ((uint)shape << 31);
                    if (criteria.IsSatisfiedNature(candidate) != APILegality.IsClassicPIDNatureSatisfied(criteria, candidate))
                        throw new InvalidOperationException($"Nature mismatch seed={seed:X4} pid={candidate:X8} nature={nature}");
                    checks++;
                }
            }
        }
        // Preserve the exact old short-circuit semantics for mutation flags
        // and unspecified natures as used by historical event/egg loops.
        foreach (var mutation in Enum.GetValues<EncounterMutation>())
        for (int n = 0; n <= 25; n++)
        for (uint i = 0; i < 250; i++)
        {
            var criteria = EncounterCriteria.Unrestricted with { Nature = (Nature)n, Mutations = mutation };
            uint pid = unchecked(i * 0x9E3779B9u);
            bool expected = !criteria.IsSpecifiedNature() || criteria.IsSatisfiedNature(pid);
            bool actual = !criteria.IsSpecifiedNature() || APILegality.IsClassicPIDNatureSatisfied(criteria, pid);
            if (expected != actual)
                throw new InvalidOperationException($"Guarded nature mismatch pid={pid:X8} nature={n} mutation={mutation}");
            checks++;
        }
        Console.WriteLine($"Classic PID nature audit comparisons={checks}");
    }

    [Fact]
    public static void SurfIndexedRangeAgainstFullShinyScan()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        int cases = 0;
        foreach (var version in new[] { GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS })
        {
            bool hgss = version is GameVersion.HG or GameVersion.SS;
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            var slots = new List<EncounterSlot4>();
            foreach (ushort species in new ushort[] { 72, 54, 60, 118, 194, 79 })
            {
                if (PersonalTable.HGSS[species].FormCount > 1)
                    continue;
                var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
                slots.AddRange(EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
                    .OfType<EncounterSlot4>().Where(e => e.Species == species && e.Version == version &&
                        e.Type == SlotType4.Surf && e.LevelMin < e.LevelMax && e.FixedBall == Ball.None &&
                        !e.IsRerollMinimum31 && e.Form == 0 &&
                        (hgss ? MethodK.IsLevelRand(e) && !MethodK.IsEncounterCheckApplicable(e.Type)
                            : MethodJ.IsLevelRand(e) && !MethodJ.IsEncounterCheckApplicable(e.Type))));
            }
            var selected = slots.GroupBy(e => (e.Species, e.Location)).Select(g => g.First()).Take(2).ToArray();
            selected.Should().NotBeEmpty($"ordinary Surf in {version}");
            foreach (var enc in selected)
            {
                var request = EncounterCriteria.Unrestricted with
                {
                    Shiny = Shiny.Always, Nature = Nature.Modest, Mutations = 0,
                    IV_HP = 31, IV_ATK = 31, IV_DEF = 31, IV_SPE = 31, IV_SPA = 31, IV_SPD = 31,
                };
                var clock = Stopwatch.StartNew();
                var indexed = APILegality.TryGenerateGen4SurfMethodJKBestShinyIndexed(enc, trainer, request,
                    out bool hit, out int keys, out int vectors);
                double indexedMs = clock.Elapsed.TotalMilliseconds;
                clock.Restart();
                int expected = FullSurfScore(enc, trainer, request);
                double fullMs = clock.Elapsed.TotalMilliseconds;
                indexed.Should().NotBeNull();
                Verify(indexed!, enc, trainer, request);
                indexed!.MetLevel.Should().BeInRange(enc.LevelMin, enc.LevelMax);
                Score(indexed).Should().Be(expected);
                // A concrete IV vector from the optimum must be reversible
                // over the entire legal capture-level range in <= 6 states.
                var exact = request with
                {
                    IV_HP = (sbyte)indexed.IV_HP, IV_ATK = (sbyte)indexed.IV_ATK,
                    IV_DEF = (sbyte)indexed.IV_DEF, IV_SPE = (sbyte)indexed.IV_SPE,
                    IV_SPA = (sbyte)indexed.IV_SPA, IV_SPD = (sbyte)indexed.IV_SPD,
                };
                var ranged = APILegality.TryGenerateGen4SurfMethodJKExactRange(enc, trainer, exact, out int states);
                ranged.Should().NotBeNull();
                states.Should().BeInRange(1, 6);
                Score(ranged!).Should().Be(expected);
                var nonRequest = request with { Shiny = Shiny.Never };
                var non = APILegality.TryGenerateGen4SurfMethodJKBestNonshiny(enc, trainer, nonRequest,
                    out int patterns, out int nonStates);
                patterns.Should().BeInRange(1, 187);
                nonStates.Should().BeLessThanOrEqualTo(patterns * 6);
                if (non is not null)
                {
                    non.IsShiny.Should().BeFalse();
                    non.ID32.Should().Be(trainer.ID32);
                    non.Nature.Should().Be(nonRequest.Nature);
                    non.MetLevel.Should().BeInRange(enc.LevelMin, enc.LevelMax);
                    new LegalityAnalysis(non).Valid.Should().BeTrue();
                }
                Console.WriteLine($"Gen4 Surf range version={version} species={enc.Species} location={enc.Location} cacheHit={hit} keys={keys} vectors={vectors} score={expected} level={indexed.MetLevel} indexedMs={indexedMs:F3} fullMs={fullMs:F3} exactStates={states} nonHit={non is not null} nonPatterns={patterns} nonStates={nonStates}");
                cases++;
            }
        }
        cases.Should().BeGreaterThanOrEqualTo(5);
    }

    // Independent full PID enumeration, no raw IV index. For each
    // improving vector, use the existing explicit-level exact entry.
    private static PK4? ExactWildOracle(EncounterSlot4 enc, SimpleTrainerInfo trainer, EncounterCriteria criteria, byte level)
        => enc.Type switch
        {
            SlotType4.Grass => APILegality.TryGenerateGen4GrassMethodJKExact(enc, trainer, criteria, out _),
            SlotType4.Surf => APILegality.TryGenerateGen4SurfMethodJKExact(enc, trainer, criteria, level, out _),
            _ => APILegality.TryGenerateGen4FishingMethodJKExact(enc, trainer, criteria, level, out _),
        };

    private static int FullSurfScore(EncounterSlot4 enc, SimpleTrainerInfo trainer, EncounterCriteria criteria)
    {
        uint xor = (uint)(trainer.TID16 ^ trainer.SID16);
        Span<uint> seeds = stackalloc uint[LCRNG.MaxCountSeedsIV];
        int best = -1;
        for (uint key = 0; key < (1u << 19); key++)
        {
            uint low = key >> 3;
            uint high = low ^ xor ^ (key & 7);
            uint pid = (high << 16) | low;
            if (pid % 25 != (uint)criteria.Nature)
                continue;
            int count = LCRNGReversal.GetSeeds(seeds, low << 16, high << 16);
            for (int i = 0; i < count; i++)
            {
                uint state = seeds[i];
                if (ClassicEraRNG.GetSequentialPID(ref state) != pid)
                    continue;
                uint iv = ClassicEraRNG.GetSequentialIVs(ref state);
                if (criteria.IV_ATK == 0 && ((iv >> 5) & 31) != 0 ||
                    criteria.IV_SPE == 0 && ((iv >> 15) & 31) != 0 ||
                    criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(iv))
                    continue;
                int score = 0;
                for (int stat = 0; stat < 6; stat++)
                {
                    int v = (int)((iv >> (stat * 5)) & 31);
                    score += v + (v == 31 ? 256 : 0);
                }
                if (score <= best)
                    continue;
                var request = criteria with
                {
                    IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                    IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                    IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
                };
                for (int level = enc.LevelMin; level <= enc.LevelMax; level++)
                {
                    if (ExactWildOracle(enc, trainer, request, (byte)level) is null)
                        continue;
                    best = score;
                    break;
                }
            }
        }
        return best;
    }

    [Fact]
    public static void SurfMultiIdentityAndConstraintAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        int cases = 0, shinyHits = 0, nonHits = 0;
        foreach (var version in new[] { GameVersion.Pt, GameVersion.HG })
        {
            bool hgss = version == GameVersion.HG;
            var finder = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            var slots = new List<EncounterSlot4>();
            foreach (ushort species in new ushort[] { 72, 54, 60, 118, 194, 79, 41, 129 })
            {
                if (PersonalTable.HGSS[species].FormCount > 1)
                    continue;
                var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
                var slot = EncounterMovesetGenerator.GenerateEncounters(search, finder, ReadOnlyMemory<ushort>.Empty, version)
                    .OfType<EncounterSlot4>().FirstOrDefault(e => e.Species == species && e.Version == version &&
                        e.Type == SlotType4.Surf && e.LevelMin < e.LevelMax && e.FixedBall == Ball.None &&
                        !e.IsRerollMinimum31 && e.Form == 0 &&
                        (hgss ? MethodK.IsLevelRand(e) && !MethodK.IsEncounterCheckApplicable(e.Type)
                            : MethodJ.IsLevelRand(e) && !MethodJ.IsEncounterCheckApplicable(e.Type)));
                if (slot is not null)
                    slots.Add(slot);
                if (slots.Count == 2)
                    break;
            }
            slots.Count.Should().Be(2);
            foreach (uint xor in new uint[] { 0, 65535, 12345 ^ 54321 })
            {
                int index = 0;
                foreach (var enc in slots)
                for (int mask = 0; mask < 4; mask++)
                {
                    // Same XOR, different full ID: cached vectors must never
                    // carry over the identity of an earlier generated PKM.
                    ushort tid = (ushort)(10000 + index * 71);
                    var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = tid, SID16 = (ushort)(tid ^ xor) };
                    byte level = mask % 2 == 0 ? enc.LevelMin : enc.LevelMax;
                    var request = EncounterCriteria.Unrestricted with
                    {
                        Shiny = Shiny.Always, Nature = mask % 2 == 0 ? Nature.Modest : Nature.Timid, Mutations = 0,
                        IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                        IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
                        IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
                        LevelMin = level, LevelMax = level,
                        Ability = (mask & 1) == 0 ? AbilityPermission.OnlyFirst : AbilityPermission.OnlySecond,
                    };
                    // Exercise Hidden Power on half the cases, including
                    // possible no-solution requests; compare misses too.
                    if ((mask & 2) != 0)
                    {
                        uint raw = 31u | ((uint)request.IV_ATK << 5) | (31u << 10) |
                            ((uint)request.IV_SPE << 15) | (31u << 20) | (31u << 25);
                        request = request with { HiddenPowerType = (sbyte)HiddenPower.GetType(raw) };
                    }
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    var watch = Stopwatch.StartNew();
                    var pk = APILegality.TryGenerateGen4SurfMethodJKBestShinyIndexed(enc, trainer, request,
                        out bool hit, out int keys, out int vectors);
                    double indexedMs = watch.Elapsed.TotalMilliseconds;
                    long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                    if (index != 0)
                    {
                        hit.Should().BeTrue();
                        keys.Should().Be(0);
                    }
                    else
                        keys.Should().Be(hit ? 0 : 524288);
                    int expected = FullSurfScore(enc, trainer, request);
                    (pk is null ? -1 : Score(pk)).Should().Be(expected);
                    if (pk is not null)
                    {
                        Verify(pk, enc, trainer, request);
                        pk.MetLevel.Should().Be(level);
                        request.IsSatisfiedAbility((int)(pk.PID & 1)).Should().BeTrue();
                        if (request.IsSpecifiedHiddenPower())
                            request.IsSatisfiedHiddenPower(pk.IV32 & 0x3FFFFFFF).Should().BeTrue();
                        shinyHits++;
                    }
                    var nonRequest = request with { Shiny = Shiny.Never };
                    var non = APILegality.TryGenerateGen4SurfMethodJKBestNonshiny(enc, trainer, nonRequest,
                        out int patterns, out int states);
                    // Independent ordering oracle: enumerate all one-deficit
                    // vectors with the explicit-level API and take the maximum.
                    int nonExpected = FullSingleDeficitScore(enc, trainer, nonRequest, level);
                    (non is null ? -1 : Score(non)).Should().Be(nonExpected);
                    states.Should().BeLessThanOrEqualTo(patterns * 6);
                    var expanded = APILegality.TryGenerateGen4SurfMethodJKBestNonshinyTwoDeficit(enc, trainer, nonRequest,
                        out int expandedPatterns, out int expandedStates);
                    int expandedExpected = nonExpected >= 0 ? nonExpected : FullTwoDeficitScore(enc, trainer, nonRequest, level);
                    (expanded is null ? -1 : Score(expanded)).Should().Be(expandedExpected);
                    expandedStates.Should().BeLessThanOrEqualTo(expandedPatterns * 6);
                    if (expanded is not null)
                    {
                        expanded.ID32.Should().Be(trainer.ID32);
                        expanded.IsShiny.Should().BeFalse();
                        expanded.Nature.Should().Be(nonRequest.Nature);
                        expanded.MetLevel.Should().Be(level);
                        if (nonRequest.IV_ATK == 0) expanded.IV_ATK.Should().Be(0);
                        if (nonRequest.IV_SPE == 0) expanded.IV_SPE.Should().Be(0);
                        nonRequest.IsSatisfiedAbility((int)(expanded.PID & 1)).Should().BeTrue();
                        if (nonRequest.IsSpecifiedHiddenPower())
                            nonRequest.IsSatisfiedHiddenPower(expanded.IV32 & 0x3FFFFFFF).Should().BeTrue();
                        new LegalityAnalysis(expanded).Valid.Should().BeTrue();
                    }
                    Console.WriteLine($"Gen4 Surf two deficit version={version} species={enc.Species} xor={xor} mask={mask} singleScore={nonExpected} expandedScore={expandedExpected} patterns={expandedPatterns} states={expandedStates}");
                    if (non is not null)
                    {
                        non.ID32.Should().Be(trainer.ID32);
                        non.IsShiny.Should().BeFalse();
                        non.Nature.Should().Be(nonRequest.Nature);
                        non.MetLevel.Should().Be(level);
                        new LegalityAnalysis(non).Valid.Should().BeTrue();
                        nonHits++;
                    }
                    // Real specified IVs ensure these guards are exercised.
                    var outside = request with { LevelMin = (byte)(enc.LevelMax + 1), LevelMax = (byte)(enc.LevelMax + 1) };
                    APILegality.TryGenerateGen4SurfMethodJKExactRange(enc, trainer, outside, out int rejected).Should().BeNull();
                    rejected.Should().Be(0);
                    APILegality.TryGenerateGen4SurfMethodJKBestShinyIndexed(enc, trainer, outside,
                        out bool rejectedHit, out int rejectedKeys, out int rejectedVectors).Should().BeNull();
                    rejectedHit.Should().BeFalse();
                    rejectedKeys.Should().Be(0);
                    rejectedVectors.Should().Be(0);
                    Console.WriteLine($"Gen4 Surf constraint version={version} species={enc.Species} location={enc.Location} xor={xor} mask={mask} level={level} cacheHit={hit} keys={keys} vectors={vectors} score={expected} nonScore={nonExpected} indexedMs={indexedMs:F3} allocatedBytes={bytes}");
                    index++;
                    cases++;
                }
            }
        }
        cases.Should().Be(48);
        Console.WriteLine($"Gen4 Surf constraints total={cases} shinyHits={shinyHits} nonHits={nonHits}");
    }

    private static int FullSingleDeficitScore(EncounterSlot4 enc, SimpleTrainerInfo trainer, EncounterCriteria criteria, byte level)
    {
        var exact = ExactWildOracle(enc, trainer, criteria, level);
        if (exact is not null)
            return Score(exact);
        int best = -1;
        for (int stat = 0; stat < 6; stat++)
        {
            if (stat == 1 && criteria.IV_ATK == 0 || stat == 3 && criteria.IV_SPE == 0)
                continue;
            for (sbyte value = 0; value < 31; value++)
            {
                var q = stat switch
                {
                    0 => criteria with { IV_HP = value },
                    1 => criteria with { IV_ATK = value },
                    2 => criteria with { IV_DEF = value },
                    3 => criteria with { IV_SPE = value },
                    4 => criteria with { IV_SPA = value },
                    _ => criteria with { IV_SPD = value },
                };
                var pk = ExactWildOracle(enc, trainer, q, level);
                if (pk is not null)
                    best = Math.Max(best, Score(pk));
            }
        }
        return best;
    }

    // Independently enumerate every pair of lowered target stats without
    // using the optimized total-deficit ordering or parity prefilter.
    private static int FullTwoDeficitScore(EncounterSlot4 enc, SimpleTrainerInfo trainer, EncounterCriteria criteria, byte level)
    {
        int[] target = [criteria.IV_HP, criteria.IV_ATK, criteria.IV_DEF, criteria.IV_SPE, criteria.IV_SPA, criteria.IV_SPD];
        int best = -1;
        for (int i = 0; i < 6; i++)
        {
            if (target[i] != 31)
                continue;
            for (int j = i + 1; j < 6; j++)
            {
                if (target[j] != 31)
                    continue;
                var iv = (int[])target.Clone();
                for (int x = 0; x < 31; x++)
                for (int y = 0; y < 31; y++)
                {
                    iv[i] = x;
                    iv[j] = y;
                    var q = criteria with
                    {
                        IV_HP = (sbyte)iv[0], IV_ATK = (sbyte)iv[1], IV_DEF = (sbyte)iv[2],
                        IV_SPE = (sbyte)iv[3], IV_SPA = (sbyte)iv[4], IV_SPD = (sbyte)iv[5],
                    };
                    var pk = ExactWildOracle(enc, trainer, q, level);
                    if (pk is not null)
                        best = Math.Max(best, Score(pk));
                }
            }
        }
        return best;
    }

    [Fact]
    public static void WildShinyThreeIdentityCacheEvictionAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        var finder = new SimpleTrainerInfo(GameVersion.Pt) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
        var grassSearch = new PK4 { Species = 399, Version = GameVersion.Pt, CurrentLevel = 100 };
        var surfSearch = new PK4 { Species = 72, Version = GameVersion.Pt, CurrentLevel = 100 };
        var grass = EncounterMovesetGenerator.GenerateEncounters(grassSearch, finder, ReadOnlyMemory<ushort>.Empty, GameVersion.Pt)
            .OfType<EncounterSlot4>().First(e => e.Species == 399 && e.Version == GameVersion.Pt &&
                e.Type == SlotType4.Grass && e.LevelMin == e.LevelMax && e.FixedBall == Ball.None &&
                !e.IsRerollMinimum31 && e.Form == 0 && !MethodJ.IsLevelRand(e));
        var surf = EncounterMovesetGenerator.GenerateEncounters(surfSearch, finder, ReadOnlyMemory<ushort>.Empty, GameVersion.Pt)
            .OfType<EncounterSlot4>().First(e => e.Species == 72 && e.Version == GameVersion.Pt &&
                e.Type == SlotType4.Surf && e.LevelMin < e.LevelMax && e.FixedBall == Ball.None &&
                !e.IsRerollMinimum31 && e.Form == 0 && MethodJ.IsLevelRand(e) &&
                !MethodJ.IsEncounterCheckApplicable(e.Type));
        var request = EncounterCriteria.Unrestricted with
        {
            Shiny = Shiny.Always, Nature = Nature.Modest, Mutations = 0,
            IV_HP = 31, IV_ATK = 31, IV_DEF = 31, IV_SPE = 31, IV_SPA = 31, IV_SPD = 31,
        };
        // Fill A/B/C, touch A, insert D (evicts B), then verify C and A
        // remain hot, B rebuilds (evicts D), and A remains hot.
        (uint Xor, bool Surf, bool Hit)[] sequence =
        [
            (0, false, false), (65535, true, false), (58376, false, false),
            (0, true, true), (1234, false, false), (58376, true, true),
            (0, false, true), (65535, false, false), (0, true, true),
        ];
        APILegality.ClearGen4WildShinyIndexCacheForAudit();
        int builds = 0, hits = 0;
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < sequence.Length; i++)
        {
            var q = sequence[i];
            ushort tid = (ushort)(10000 + i);
            var trainer = new SimpleTrainerInfo(GameVersion.Pt) { OT = "ALMUT", TID16 = tid, SID16 = (ushort)(tid ^ q.Xor) };
            bool hit;
            int keys, vectors;
            var pk = q.Surf
                ? APILegality.TryGenerateGen4SurfMethodJKBestShinyIndexed(surf, trainer, request, out hit, out keys, out vectors)
                : APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(grass, trainer, request, out hit, out keys, out vectors);
            hit.Should().Be(q.Hit, $"step {i}, XOR {q.Xor}");
            keys.Should().Be(q.Hit ? 0 : 524288);
            if (hit) hits++; else builds++;
            pk.Should().NotBeNull();
            Verify(pk!, q.Surf ? surf : grass, trainer, request);
            if (q.Surf)
                Score(pk!).Should().Be(FullSurfScore(surf, trainer, request));
            else
            {
                var full = APILegality.TryGenerateGen4GrassMethodJKBestShiny(grass, trainer, request, out _, out _);
                full.Should().NotBeNull();
                Score(pk!).Should().Be(Score(full!));
            }
            Console.WriteLine($"Gen4 wild XOR cache step={i} xor={q.Xor} surf={q.Surf} hit={hit} keys={keys} vectors={vectors}");
        }
        builds.Should().Be(5);
        hits.Should().Be(4);
        Console.WriteLine($"Gen4 wild XOR cache total={sequence.Length} builds={builds} hits={hits} elapsedMs={watch.Elapsed.TotalMilliseconds:F3}");
        APILegality.ClearGen4WildShinyIndexCacheForAudit();
    }

    [Fact]
    public static void FishingFiveVersionsThreeRodsOptimumAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        APILegality.ClearGen4WildShinyIndexCacheForAudit();
        int cases = 0, shinyHits = 0, normalHits = 0, builds = 0, warm = 0;
        foreach (var version in new[] { GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS })
        {
            bool hgss = version is GameVersion.HG or GameVersion.SS;
            var finder = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            foreach (var rod in new[] { SlotType4.Old_Rod, SlotType4.Good_Rod, SlotType4.Super_Rod })
            {
                EncounterSlot4? selected = null;
                foreach (ushort species in new ushort[] { 129, 118, 72, 60, 54, 339, 223, 120, 90, 116, 170, 211, 130, 119, 318, 366 })
                {
                    if (PersonalTable.HGSS[species].FormCount > 1)
                        continue;
                    var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
                    selected = EncounterMovesetGenerator.GenerateEncounters(search, finder, ReadOnlyMemory<ushort>.Empty, version)
                        .OfType<EncounterSlot4>().FirstOrDefault(e => e.Species == species && e.Version == version &&
                            e.Type == rod && e.Form == 0 && e.FixedBall == Ball.None && !e.IsRerollMinimum31 &&
                            !e.Parent.IsCoronetFeebasArea && e.LevelMin >= 2 &&
                            (hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e)));
                    if (selected is not null)
                        break;
                }
                selected.Should().NotBeNull();
                var enc = selected!;
                for (int mask = 0; mask < 4; mask++)
                {
                    ushort tid = (ushort)(10000 + cases);
                    var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = tid, SID16 = (ushort)(tid ^ 58376) };
                    byte level = mask % 2 == 0 ? enc.LevelMin : enc.LevelMax;
                    var request = EncounterCriteria.Unrestricted with
                    {
                        Shiny = Shiny.Always, Nature = mask % 2 == 0 ? Nature.Modest : Nature.Timid, Mutations = 0,
                        IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                        IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
                        IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
                        LevelMin = level, LevelMax = level,
                        Ability = (mask & 1) == 0 ? AbilityPermission.OnlyFirst : AbilityPermission.OnlySecond,
                    };
                    var watch = Stopwatch.StartNew();
                    var shiny = APILegality.TryGenerateGen4FishingMethodJKBestShinyIndexed(enc, trainer, request,
                        out bool hit, out int keys, out int vectors);
                    double indexedMs = watch.Elapsed.TotalMilliseconds;
                    hit.Should().Be(cases != 0);
                    keys.Should().Be(hit ? 0 : 524288);
                    if (hit) warm++; else builds++;
                    int expected = FullSurfScore(enc, trainer, request);
                    (shiny is null ? -1 : Score(shiny)).Should().Be(expected);
                    if (shiny is not null)
                    {
                        Check(shiny, request);
                        shinyHits++;
                    }
                    var normalRequest = request with { Shiny = Shiny.Never };
                    var normal = APILegality.TryGenerateGen4FishingMethodJKBestNonshinyTwoDeficit(enc, trainer, normalRequest,
                        out int patterns, out int states);
                    int normalExpected = FullSingleDeficitScore(enc, trainer, normalRequest, level);
                    if (normalExpected < 0)
                        normalExpected = FullTwoDeficitScore(enc, trainer, normalRequest, level);
                    (normal is null ? -1 : Score(normal)).Should().Be(normalExpected);
                    states.Should().BeLessThanOrEqualTo(patterns * 6);
                    if (normal is not null)
                    {
                        Check(normal, normalRequest);
                        normalHits++;
                    }
                    Console.WriteLine($"Gen4 fishing optimum version={version} rod={rod} species={enc.Species} location={enc.Location} mask={mask} level={level} cacheHit={hit} keys={keys} vectors={vectors} shinyScore={expected} nonScore={normalExpected} patterns={patterns} states={states} indexedMs={indexedMs:F3}");
                    cases++;

                    void Check(PK4 pk, EncounterCriteria q)
                    {
                        pk.ID32.Should().Be(trainer.ID32);
                        pk.IsShiny.Should().Be(q.Shiny == Shiny.Always);
                        pk.Nature.Should().Be(q.Nature);
                        pk.MetLevel.Should().Be(level);
                        if (q.IV_ATK == 0) pk.IV_ATK.Should().Be(0);
                        if (q.IV_SPE == 0) pk.IV_SPE.Should().Be(0);
                        q.IsSatisfiedAbility((int)(pk.PID & 1)).Should().BeTrue();
                        MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
                        var la = new LegalityAnalysis(pk);
                        la.Valid.Should().BeTrue(la.Report());
                        var matched = la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which;
                        matched.Type.Should().Be(rod);
                        matched.Version.Should().Be(version);
                        matched.Location.Should().Be(enc.Location);
                    }
                }
            }
        }
        cases.Should().Be(60);
        builds.Should().Be(1);
        warm.Should().Be(59);
        Console.WriteLine($"Gen4 fishing optimum total={cases} shinyHits={shinyHits} nonHits={normalHits} builds={builds} warm={warm}");
    }

    [Fact]
    public static void GrassFiveVersionsTwoDeficitAndWildCacheAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        APILegality.ClearGen4WildShinyIndexCacheForAudit();
        int cases = 0, singleMisses = 0, recovered = 0, hits = 0, cacheBuilds = 0, cacheHits = 0;
        foreach (var version in new[] { GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS })
        {
            bool hgss = version is GameVersion.HG or GameVersion.SS;
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            ushort species = hgss ? (ushort)16 : (ushort)399;
            EncounterSlot4 Select(ushort id, SlotType4 type) =>
                EncounterMovesetGenerator.GenerateEncounters(new PK4 { Species = id, Version = version, CurrentLevel = 100 },
                    trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>()
                    .First(e => e.Species == id && e.Version == version && e.Type == type &&
                        e.Form == 0 && e.FixedBall == Ball.None && !e.IsRerollMinimum31 &&
                        !e.Parent.IsCoronetFeebasArea && (type == SlotType4.Grass
                            ? e.LevelMin == e.LevelMax && !(hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e))
                            : (hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e)) &&
                              (type != SlotType4.Surf || e.LevelMin < e.LevelMax)));
            var grass = Select(species, SlotType4.Grass);
            var surf = Select(72, SlotType4.Surf);
            var fish = Select(129, SlotType4.Old_Rod);
            foreach (uint xor in new uint[] { 0, 65535, 58376 })
            {
                for (int mask = 0; mask < 4; mask++)
                {
                    ushort tid = (ushort)(10000 + cases);
                    var identity = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = tid, SID16 = (ushort)(tid ^ xor) };
                    var request = EncounterCriteria.Unrestricted with
                    {
                        Shiny = Shiny.Never, Nature = mask % 2 == 0 ? Nature.Modest : Nature.Timid,
                        IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                        IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
                        IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
                        Ability = (mask & 1) == 0 ? AbilityPermission.OnlyFirst : AbilityPermission.OnlySecond,
                        HiddenPowerType = mask == 3 ? (sbyte)0 : (sbyte)-1,
                        LevelMin = grass.LevelMin, LevelMax = grass.LevelMax, Mutations = 0,
                    };
                    var single = APILegality.TryGenerateGen4GrassMethodJKBestNonshiny(grass, identity, request, out _, out _);
                    int expected = FullSingleDeficitScore(grass, identity, request, grass.LevelMin);
                    (single is null ? -1 : Score(single)).Should().Be(expected);
                    if (expected < 0)
                    {
                        singleMisses++;
                        expected = FullTwoDeficitScore(grass, identity, request, grass.LevelMin);
                        if (expected >= 0) recovered++;
                    }
                    var best = APILegality.TryGenerateGen4GrassMethodJKBestNonshinyTwoDeficit(grass, identity, request, out int patterns, out int states);
                    (best is null ? -1 : Score(best)).Should().Be(expected);
                    states.Should().BeLessThanOrEqualTo(patterns * 6);
                    if (best is not null)
                    {
                        hits++;
                        best.ID32.Should().Be(identity.ID32);
                        best.IsShiny.Should().BeFalse();
                        best.Nature.Should().Be(request.Nature);
                        best.MetLevel.Should().Be(grass.LevelMin);
                        if (request.IV_ATK == 0) best.IV_ATK.Should().Be(0);
                        if (request.IV_SPE == 0) best.IV_SPE.Should().Be(0);
                        request.IsSatisfiedAbility((int)(best.PID & 1)).Should().BeTrue();
                        if (request.IsSpecifiedHiddenPower())
                            request.IsSatisfiedHiddenPower(best.IV32 & 0x3FFFFFFF).Should().BeTrue();
                        new LegalityAnalysis(best).Valid.Should().BeTrue();
                    }
                    cases++;
                    Console.WriteLine($"Gen4 grass unified version={version} xor={xor} mask={mask} singleScore={(single is null ? -1 : Score(single))} score={expected} patterns={patterns} states={states}");
                }

                // Same XOR, changing full IDs and encounter domains; all
                // three must share only raw IV vectors, never a generated PKM.
                var q = EncounterCriteria.Unrestricted with
                {
                    Shiny = Shiny.Always, Nature = Nature.Modest, Mutations = 0,
                    IV_HP = 31, IV_ATK = 31, IV_DEF = 31, IV_SPE = 31, IV_SPA = 31, IV_SPD = 31,
                };
                foreach (var slot in new[] { grass, surf, fish })
                {
                    ushort tid = (ushort)(20000 + cacheBuilds + cacheHits);
                    var identity = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = tid, SID16 = (ushort)(tid ^ xor) };
                    bool hit; int keys;
                    var pk = slot.Type switch
                    {
                        SlotType4.Grass => APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(slot, identity, q, out hit, out keys, out _),
                        SlotType4.Surf => APILegality.TryGenerateGen4SurfMethodJKBestShinyIndexed(slot, identity, q, out hit, out keys, out _),
                        _ => APILegality.TryGenerateGen4FishingMethodJKBestShinyIndexed(slot, identity, q, out hit, out keys, out _),
                    };
                    hit.Should().Be(cacheBuilds == 3 || slot.Type != SlotType4.Grass);
                    keys.Should().Be(hit ? 0 : 524288);
                    if (hit) cacheHits++; else cacheBuilds++;
                    (pk is null ? -1 : Score(pk)).Should().Be(FullSurfScore(slot, identity, q));
                    if (pk is not null) Verify(pk, slot, identity, q);
                }
            }
        }
        cases.Should().Be(60);
        cacheBuilds.Should().Be(3);
        cacheHits.Should().Be(42);
        Console.WriteLine($"Gen4 wild unified total={cases} singleMisses={singleMisses} recovered={recovered} hits={hits} cacheBuilds={cacheBuilds} cacheHits={cacheHits}");
    }

    [Fact]
    public static void GrassFightingDualZeroThreeDeficitAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        int cases = 0, hits = 0;
        foreach (var version in new[] { GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS })
        {
            bool hgss = version is GameVersion.HG or GameVersion.SS;
            var finder = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            ushort species = hgss ? (ushort)16 : (ushort)399;
            var enc = EncounterMovesetGenerator.GenerateEncounters(new PK4 { Species = species, Version = version, CurrentLevel = 100 },
                finder, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>()
                .First(e => e.Species == species && e.Version == version && e.Type == SlotType4.Grass &&
                    e.Form == 0 && e.FixedBall == Ball.None && !e.IsRerollMinimum31 &&
                    e.LevelMin == e.LevelMax && !(hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e)));
            foreach (uint xor in new uint[] { 0, 65535, 58376 })
            {
                ushort tid = (ushort)(10000 + cases);
                var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = tid, SID16 = (ushort)(tid ^ xor) };
                var request = EncounterCriteria.Unrestricted with
                {
                    Shiny = Shiny.Never, Nature = Nature.Timid, Ability = AbilityPermission.OnlySecond,
                    IV_HP = 31, IV_ATK = 0, IV_DEF = 31, IV_SPE = 0, IV_SPA = 31, IV_SPD = 31,
                    HiddenPowerType = 0, LevelMin = enc.LevelMin, LevelMax = enc.LevelMax, Mutations = 0,
                };
                APILegality.TryGenerateGen4GrassMethodJKBestNonshinyTwoDeficit(enc, trainer, request, out int impossiblePatterns, out int impossibleStates).Should().BeNull();
                impossiblePatterns.Should().Be(0);
                impossibleStates.Should().Be(0);
                var watch = Stopwatch.StartNew();
                var pk = APILegality.TryGenerateGen4GrassFightingDualZeroThreeDeficit(enc, trainer, request, out int patterns, out int states);
                double ms = watch.Elapsed.TotalMilliseconds;
                // Independent oracle: choose the only remaining perfect
                // stat, enumerate all values of other stats, and let native
                // Hidden Power and exact reversal reject mismatches.
                int expected = -1, oracleVectors = 0;
                int[] stats = [0, 2, 4, 5];
                foreach (int perfect in stats)
                {
                    var other = stats.Where(i => i != perfect).ToArray();
                    var iv = new int[6];
                    iv[perfect] = 31;
                    for (int x = 0; x < 31; x++)
                    for (int y = 0; y < 31; y++)
                    for (int z = 0; z < 31; z++)
                    {
                        iv[other[0]] = x; iv[other[1]] = y; iv[other[2]] = z;
                        uint packed = (uint)(iv[0] | iv[2] << 10 | iv[4] << 20 | iv[5] << 25);
                        if (!request.IsSatisfiedHiddenPower(packed))
                            continue;
                        oracleVectors++;
                        var q = request with
                        {
                            IV_HP = (sbyte)iv[0], IV_DEF = (sbyte)iv[2],
                            IV_SPA = (sbyte)iv[4], IV_SPD = (sbyte)iv[5],
                        };
                        var candidate = APILegality.TryGenerateGen4GrassMethodJKExact(enc, trainer, q, out _);
                        if (candidate is not null) expected = Math.Max(expected, Score(candidate));
                    }
                }
                (pk is null ? -1 : Score(pk)).Should().Be(expected);
                oracleVectors.Should().Be(8192);
                patterns.Should().BeInRange(1, oracleVectors);
                states.Should().BeLessThanOrEqualTo(patterns * 6);
                if (pk is not null)
                {
                    hits++;
                    pk.ID32.Should().Be(trainer.ID32);
                    pk.IV_ATK.Should().Be(0); pk.IV_SPE.Should().Be(0);
                    pk.IsShiny.Should().BeFalse();
                    pk.Nature.Should().Be(Nature.Timid);
                    (pk.PID & 1).Should().Be(1u);
                    pk.MetLevel.Should().Be(enc.LevelMin);
                    request.IsSatisfiedHiddenPower(pk.IV32 & 0x3FFFFFFF).Should().BeTrue();
                    new LegalityAnalysis(pk).Valid.Should().BeTrue();
                }
                cases++;
                Console.WriteLine($"Gen4 grass fighting three deficit version={version} xor={xor} score={expected} patterns={patterns} states={states} oracleVectors={oracleVectors} ms={ms:F3}");
            }
        }
        cases.Should().Be(15);
        Console.WriteLine($"Gen4 grass fighting three deficit total={cases} hits={hits}");
    }

    [Fact]
    public static void WildHiddenPowerParityLowerBoundAllMasksAudit()
    {
        int cases = 0, impossible = 0, overTwo = 0, maxFinite = 0;
        for (int mask = 0; mask < 4; mask++)
        for (int hp = 0; hp < 16; hp++)
        {
            var q = EncounterCriteria.Unrestricted with
            {
                Nature = Nature.Modest, Shiny = Shiny.Never, Mutations = 0,
                IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
                IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
                HiddenPowerType = (sbyte)hp,
            };
            int[] target = [q.IV_HP, q.IV_ATK, q.IV_DEF, q.IV_SPE, q.IV_SPA, q.IV_SPD];
            int expected = int.MaxValue;
            // Independent oracle: test each subset of actual 31 -> 30
            // edits, packing the result and using the upstream HP predicate.
            for (int subset = 0; subset < 64; subset++)
            {
                uint packed = 0;
                int edits = 0;
                bool invalid = false;
                for (int i = 0; i < 6; i++)
                {
                    int v = target[i];
                    if ((subset & (1 << i)) != 0)
                    {
                        if (v == 0) { invalid = true; break; }
                        v--; edits++;
                    }
                    packed |= (uint)v << (5 * i);
                }
                if (!invalid && q.IsSatisfiedHiddenPower(packed))
                    expected = Math.Min(expected, edits);
            }
            int actual = APILegality.GetGen4WildHiddenPowerMinimumDeficits(q);
            actual.Should().Be(expected, $"mask={mask} hp={hp}");
            APILegality.GetGen4WildHiddenPowerMinimumDeficits(q with { HiddenPowerType = -1 }).Should().Be(0);
            if (actual == int.MaxValue) impossible++;
            else
            {
                maxFinite = Math.Max(maxFinite, actual);
                if (actual > 2) overTwo++;
            }
            cases++;
            Console.WriteLine($"Gen4 wild HP parity mask={mask} type={hp} minDeficits={(actual == int.MaxValue ? -1 : actual)}");
        }
        cases.Should().Be(64);
        Console.WriteLine($"Gen4 wild HP parity total={cases} impossible={impossible} overTwo={overTwo} maxFinite={maxFinite}");
    }

    [Fact]
    public static void WildThreeDeficitParityAndNativeEncounterAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        int cases = 0, hits = 0, rejected = 0;
        foreach (var version in new[] { GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS })
        {
            bool hgss = version is GameVersion.HG or GameVersion.SS;
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            foreach (var type in new[] { SlotType4.Grass, SlotType4.Surf, SlotType4.Old_Rod })
            {
                ushort species = type == SlotType4.Grass ? (hgss ? (ushort)16 : (ushort)399) :
                    type == SlotType4.Surf ? (ushort)72 : (ushort)129;
                var enc = EncounterMovesetGenerator.GenerateEncounters(new PK4 { Species = species, Version = version, CurrentLevel = 100 },
                    trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>()
                    .First(e => e.Species == species && e.Version == version && e.Type == type &&
                        e.Form == 0 && e.FixedBall == Ball.None && !e.IsRerollMinimum31 &&
                        !e.Parent.IsCoronetFeebasArea && (type == SlotType4.Grass
                            ? e.LevelMin == e.LevelMax && !(hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e))
                            : (hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e)) &&
                              (type != SlotType4.Surf || e.LevelMin < e.LevelMax)));
                foreach (sbyte hp in new sbyte[] { 0, 3 })
                {
                    byte level = hp == 0 ? enc.LevelMin : enc.LevelMax;
                    var request = EncounterCriteria.Unrestricted with
                    {
                        Shiny = Shiny.Never, Nature = Nature.Timid, Ability = AbilityPermission.OnlySecond,
                        IV_HP = 31, IV_ATK = 0, IV_DEF = 31, IV_SPE = 0, IV_SPA = 31, IV_SPD = 31,
                        HiddenPowerType = hp, LevelMin = level, LevelMax = level, Mutations = 0,
                    };
                    APILegality.GetGen4WildHiddenPowerMinimumDeficits(request).Should().Be(3);
                    var watch = Stopwatch.StartNew();
                    var pk = APILegality.TryGenerateGen4WildBestNonshinyThreeDeficit(enc, trainer, request, out int patterns, out int states);
                    double ms = watch.Elapsed.TotalMilliseconds;
                    int expected = -1, oracleVectors = 0;
                    int[] stats = [0, 2, 4, 5];
                    // Enumerate all three-deficit values in an independent
                    // order, using the native Hidden Power predicate.
                    foreach (int perfect in stats)
                    {
                        var other = stats.Where(i => i != perfect).ToArray();
                        var iv = new int[6];
                        iv[perfect] = 31;
                        for (int x = 0; x < 31; x++)
                        for (int y = 0; y < 31; y++)
                        for (int z = 0; z < 31; z++)
                        {
                            iv[other[0]] = x; iv[other[1]] = y; iv[other[2]] = z;
                            uint packed = (uint)(iv[0] | iv[2] << 10 | iv[4] << 20 | iv[5] << 25);
                            if (!request.IsSatisfiedHiddenPower(packed)) continue;
                            oracleVectors++;
                            var q = request with
                            {
                                IV_HP = (sbyte)iv[0], IV_DEF = (sbyte)iv[2],
                                IV_SPA = (sbyte)iv[4], IV_SPD = (sbyte)iv[5],
                            };
                            var candidate = ExactWildOracle(enc, trainer, q, level);
                            if (candidate is not null) expected = Math.Max(expected, Score(candidate));
                        }
                    }
                    (pk is null ? -1 : Score(pk)).Should().Be(expected);
                    patterns.Should().BeInRange(1, oracleVectors);
                    states.Should().BeLessThanOrEqualTo(patterns * 6);
                    if (pk is not null)
                    {
                        hits++;
                        pk.ID32.Should().Be(trainer.ID32);
                        pk.IsShiny.Should().BeFalse();
                        pk.Nature.Should().Be(request.Nature);
                        pk.IV_ATK.Should().Be(0);
                        pk.IV_SPE.Should().Be(0);
                        (pk.PID & 1).Should().Be(1u);
                        pk.MetLevel.Should().Be(level);
                        request.IsSatisfiedHiddenPower(pk.IV32 & 0x3FFFFFFF).Should().BeTrue();
                        MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
                        var la = new LegalityAnalysis(pk);
                        la.Valid.Should().BeTrue(la.Report());
                        var matched = la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which;
                        matched.Version.Should().Be(version);
                        matched.Location.Should().Be(enc.Location);
                        matched.Type.Should().Be(type);
                    }
                    cases++;
                    Console.WriteLine($"Gen4 wild three deficit version={version} type={type} hp={hp} score={expected} patterns={patterns} states={states} oracleVectors={oracleVectors} ms={ms:F3}");
                    // Poison is mathematically impossible with both hard zeroes.
                    APILegality.TryGenerateGen4WildBestNonshinyThreeDeficit(enc, trainer,
                        request with { HiddenPowerType = 2 }, out int noPatterns, out int noStates).Should().BeNull();
                    noPatterns.Should().Be(0); noStates.Should().Be(0);
                    rejected++;
                }
            }
        }
        cases.Should().Be(30);
        rejected.Should().Be(30);
        Console.WriteLine($"Gen4 wild three deficit total={cases} hits={hits} rejected={rejected}");
    }

    [Fact]
    public static void WildFourDeficitForcedParityAndNativeEncounterAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        int cases = 0;
        foreach (var version in new[] { GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS })
        {
            bool hgss = version is GameVersion.HG or GameVersion.SS;
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            foreach (var type in new[] { SlotType4.Grass, SlotType4.Surf, SlotType4.Old_Rod })
            {
                ushort species = type == SlotType4.Grass ? (hgss ? (ushort)16 : (ushort)399) :
                    type == SlotType4.Surf ? (ushort)72 : (ushort)129;
                var enc = EncounterMovesetGenerator.GenerateEncounters(new PK4 { Species = species, Version = version, CurrentLevel = 100 },
                    trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>()
                    .First(e => e.Species == species && e.Version == version && e.Type == type &&
                        e.Form == 0 && e.FixedBall == Ball.None && !e.IsRerollMinimum31 &&
                        !e.Parent.IsCoronetFeebasArea && (type == SlotType4.Grass
                            ? e.LevelMin == e.LevelMax && !(hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e))
                            : (hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e)) &&
                              (type != SlotType4.Surf || e.LevelMin < e.LevelMax)));
                foreach (var (atk, spe, hp) in new (sbyte, sbyte, sbyte)[] { (31, 31, 0), (0, 31, 0), (31, 0, 3) })
                {
                    byte level = enc.LevelMin;
                    var request = EncounterCriteria.Unrestricted with
                    {
                        Shiny = Shiny.Never, Nature = Nature.Timid, Ability = AbilityPermission.OnlySecond,
                        IV_HP = 31, IV_ATK = atk, IV_DEF = 31, IV_SPE = spe, IV_SPA = 31, IV_SPD = 31,
                        HiddenPowerType = hp, LevelMin = level, LevelMax = level, Mutations = 0,
                    };
                    APILegality.GetGen4WildHiddenPowerMinimumDeficits(request).Should().Be(4);
                    APILegality.TryGenerateGen4WildBestNonshinyThreeDeficit(enc, trainer, request, out int p3, out int s3).Should().BeNull();
                    p3.Should().Be(0); s3.Should().Be(0);
                    var watch = Stopwatch.StartNew();
                    var pk = APILegality.TryGenerateGen4WildBestNonshinyFourDeficit(enc, trainer, request, out int patterns, out int states);
                    double ms = watch.Elapsed.TotalMilliseconds;
                    pk.Should().NotBeNull();
                    if (pk is null) throw new InvalidOperationException("Forced four-deficit candidate missing");
                    int[] target = [31, atk, 31, spe, 31, 31];
                    int[] actual = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPE, pk.IV_SPA, pk.IV_SPD];
                    int total = target.Sum() - actual.Sum();
                    actual.Count(x => x == 31).Should().Be(target.Count(x => x == 31) - 4);
                    // Exhaust every equal or better four-deficit score, independent of production ordering.
                    int expected = -1, oracleVectors = 0;
                    for (int i = 0; i < 3; i++)
                    for (int j = i + 1; j < 4; j++)
                    for (int k = j + 1; k < 5; k++)
                    for (int l = k + 1; l < 6; l++)
                    {
                        if (target[i] != 31 || target[j] != 31 || target[k] != 31 || target[l] != 31)
                            continue;
                        var iv = (int[])target.Clone();
                        for (int a = 1; a <= Math.Min(31, total - 3); a++)
                        for (int b = 1; b <= Math.Min(31, total - a - 2); b++)
                        for (int c = 1; c <= Math.Min(31, total - a - b - 1); c++)
                        for (int d = 1; d <= Math.Min(31, total - a - b - c); d++)
                        {
                            iv[i] = 31-a; iv[j] = 31-b; iv[k] = 31-c; iv[l] = 31-d;
                            uint packed = (uint)(iv[0] | iv[1] << 5 | iv[2] << 10 | iv[3] << 15 | iv[4] << 20 | iv[5] << 25);
                            if (!request.IsSatisfiedHiddenPower(packed)) continue;
                            oracleVectors++;
                            var q = request with
                            {
                                IV_HP = (sbyte)iv[0], IV_ATK = (sbyte)iv[1], IV_DEF = (sbyte)iv[2],
                                IV_SPE = (sbyte)iv[3], IV_SPA = (sbyte)iv[4], IV_SPD = (sbyte)iv[5],
                            };
                            var candidate = ExactWildOracle(enc, trainer, q, level);
                            if (candidate is not null) expected = Math.Max(expected, Score(candidate));
                        }
                    }
                    Score(pk).Should().Be(expected);
                    patterns.Should().BeInRange(1, oracleVectors);
                    states.Should().BeLessThanOrEqualTo(patterns * 6);
                    pk.ID32.Should().Be(trainer.ID32);
                    pk.IsShiny.Should().BeFalse();
                    pk.Nature.Should().Be(request.Nature);
                    if (atk == 0) pk.IV_ATK.Should().Be(0);
                    if (spe == 0) pk.IV_SPE.Should().Be(0);
                    (pk.PID & 1).Should().Be(1u);
                    pk.MetLevel.Should().Be(level);
                    request.IsSatisfiedHiddenPower(pk.IV32 & 0x3FFFFFFF).Should().BeTrue();
                    MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
                    var la = new LegalityAnalysis(pk);
                    la.Valid.Should().BeTrue(la.Report());
                    var matched = la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which;
                    matched.Version.Should().Be(version);
                    matched.Location.Should().Be(enc.Location);
                    matched.Type.Should().Be(type);
                    cases++;
                    Console.WriteLine($"Gen4 wild four deficit version={version} type={type} atk={atk} spe={spe} hp={hp} score={expected} patterns={patterns} states={states} oracleVectors={oracleVectors} ms={ms:F3}");
                }
            }
        }
        cases.Should().Be(45);
    }

    [Fact]
    public static void WildShinyCompetitiveZeroPartitionsPreserveOrderedDomains()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 15;
        long[] before = new long[3], after = new long[3];
        int comparisons = 0;
        uint[] masks = [31u << 5, 31u << 15, (31u << 5) | (31u << 15)];
        foreach (uint xor in new uint[] { 0, 65535, 12345 ^ 54321 })
        foreach (var row in APILegality.BuildGen4GrassShinyIndexRows(xor))
        {
            var partitions = APILegality.PartitionGen4ShinyRowByHiddenPower(row);
            for (int hp = 0; hp <= 16; hp++)
            {
                int type = hp;
                var domain = hp == 16 ? row : partitions[hp];
                for (int i = 0; i < masks.Length; i++)
                {
                    uint mask = masks[i];
                    var result = APILegality.FilterGen4ShinyRowByCompetitiveZero(domain, mask);
                    result.Should().Equal(row.Where(iv => (iv & mask) == 0 &&
                        (type == 16 || HiddenPower.GetType(iv) == type)));
                    before[i] += domain.Length;
                    after[i] += result.Length;
                    comparisons++;
                }
            }
        }
        comparisons.Should().Be(3825);
        for (int i = 0; i < masks.Length; i++)
            Console.WriteLine($"Gen4 shiny zero partition mask={masks[i]:X8} baseline={before[i]} filtered={after[i]} extraBytes={after[i] * sizeof(uint)}");
        Console.WriteLine($"Gen4 shiny zero partitions comparisons={comparisons} extraBytes={after.Sum() * sizeof(uint)}");
    }

    [Fact]
    public static void WildShinyHiddenPowerPartitionsPreserveOrderedDomains()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 15;
        long total = 0, scanned = 0, baseline = 0;
        foreach (uint xor in new uint[] { 0, 65535, 12345 ^ 54321 })
        {
            var rows = APILegality.BuildGen4GrassShinyIndexRows(xor);
            foreach (var row in rows)
            {
                var partitions = APILegality.PartitionGen4ShinyRowByHiddenPower(row);
                partitions.Length.Should().Be(16);
                partitions.Sum(x => x.Length).Should().Be(row.Length);
                for (int hp = 0; hp < 16; hp++)
                {
                    int type = hp;
                    var expected = row.Where(iv => HiddenPower.GetType(iv) == type).ToArray();
                    partitions[hp].Should().Equal(expected);
                    foreach (uint zeroMask in new uint[] { 0, 31u << 5, 31u << 15, (31u << 5) | (31u << 15) })
                    {
                        partitions[hp].Where(iv => (iv & zeroMask) == 0).Should()
                            .Equal(row.Where(iv => (iv & zeroMask) == 0 && HiddenPower.GetType(iv) == type));
                    }
                    scanned += partitions[hp].Length;
                    baseline += row.Length;
                }
                total += row.Length;
            }
        }
        scanned.Should().Be(total);
        baseline.Should().Be(total * 16);
        Console.WriteLine($"Gen4 shiny HP partitions rows=75 vectors={total} baselineFullScans={baseline} partitionFullScans={scanned} extraVectorBytes={total * sizeof(uint)}");
    }

    [Fact]
    public static void WildShinyAllHiddenPowerNativeOptimumAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        int cases = 0, hits = 0, impossible = 0, misses = 0, builds = 0, warm = 0;
        APILegality.ClearGen4WildShinyIndexCacheForAudit();
        foreach (var version in new[] { GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS })
        {
            bool hgss = version is GameVersion.HG or GameVersion.SS;
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            foreach (var type in new[] { SlotType4.Grass, SlotType4.Surf, SlotType4.Old_Rod })
            {
                ushort species = type == SlotType4.Grass ? (hgss ? (ushort)16 : (ushort)399) :
                    type == SlotType4.Surf ? (ushort)72 : (ushort)129;
                var enc = EncounterMovesetGenerator.GenerateEncounters(new PK4 { Species = species, Version = version, CurrentLevel = 100 },
                    trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>()
                    .First(e => e.Species == species && e.Version == version && e.Type == type &&
                        e.Form == 0 && e.FixedBall == Ball.None && !e.IsRerollMinimum31 &&
                        !e.Parent.IsCoronetFeebasArea && (type == SlotType4.Grass
                            ? e.LevelMin == e.LevelMax && !(hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e))
                            : (hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e)) &&
                              (type != SlotType4.Surf || e.LevelMin < e.LevelMax)));
                foreach (var (atk, spe) in new (sbyte, sbyte)[] { (0, 0), (31, 31), (0, 31), (31, 0) })
                // Poison first: impossible with both hard zeroes, including cold cache.
                foreach (sbyte hp in Enumerable.Range(0, 16).Select(i => (sbyte)((i + 2) % 16)))
                {
                    byte level = hp % 2 == 0 ? enc.LevelMin : enc.LevelMax;
                    var request = EncounterCriteria.Unrestricted with
                    {
                        Shiny = Shiny.Always, Nature = Nature.Timid, Ability = AbilityPermission.OnlySecond,
                        IV_HP = 31, IV_ATK = atk, IV_DEF = 31, IV_SPE = spe, IV_SPA = 31, IV_SPD = 31,
                        HiddenPowerType = hp, LevelMin = level, LevelMax = level, Mutations = 0,
                    };
                    // Native HP predicate over every admissible parity assignment.
                    bool possible = false;
                    for (int p = 0; p < 64; p++)
                    {
                        if (atk == 0 && (p & 2) != 0 || spe == 0 && (p & 8) != 0) continue;
                        uint packed = 0;
                        for (int stat = 0; stat < 6; stat++)
                            packed |= (uint)((p >> stat) & 1) << (stat * 5);
                        if (request.IsSatisfiedHiddenPower(packed)) { possible = true; break; }
                    }
                    bool cacheHit;
                    int keys, vectors;
                    var watch = Stopwatch.StartNew();
                    var pk = type switch
                    {
                        SlotType4.Grass => APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(enc, trainer, request, out cacheHit, out keys, out vectors),
                        SlotType4.Surf => APILegality.TryGenerateGen4SurfMethodJKBestShinyIndexed(enc, trainer, request, out cacheHit, out keys, out vectors),
                        _ => APILegality.TryGenerateGen4FishingMethodJKBestShinyIndexed(enc, trainer, request, out cacheHit, out keys, out vectors),
                    };
                    double ms = watch.Elapsed.TotalMilliseconds;
                    cases++;
                    if (!possible)
                    {
                        pk.Should().BeNull();
                        cacheHit.Should().BeFalse();
                        keys.Should().Be(0);
                        vectors.Should().Be(0);
                        impossible++;
                        continue;
                    }
                    if (cacheHit) { keys.Should().Be(0); warm++; }
                    else { keys.Should().Be(524288); builds++; }
                    // Full PID enumeration independently verifies both hits and misses.
                    int expected = FullSurfScore(enc, trainer, request);
                    (pk is null ? -1 : Score(pk)).Should().Be(expected,
                        $"version={version} type={type} atk={atk} spe={spe} hp={hp}");
                    if (pk is null)
                    {
                        misses++;
                    }
                    else
                    {
                        hits++;
                        pk.ID32.Should().Be(trainer.ID32);
                        pk.IsShiny.Should().BeTrue();
                        pk.Nature.Should().Be(request.Nature);
                        if (atk == 0) pk.IV_ATK.Should().Be(0);
                        if (spe == 0) pk.IV_SPE.Should().Be(0);
                        (pk.PID & 1).Should().Be(1u);
                        pk.MetLevel.Should().Be(level);
                        request.IsSatisfiedHiddenPower(pk.IV32 & 0x3FFFFFFF).Should().BeTrue();
                        MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
                        var la = new LegalityAnalysis(pk);
                        la.Valid.Should().BeTrue(la.Report());
                        var matched = la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which;
                        matched.Version.Should().Be(version);
                        matched.Location.Should().Be(enc.Location);
                        matched.Type.Should().Be(type);
                    }
                    Console.WriteLine($"Gen4 shiny all HP version={version} type={type} atk={atk} spe={spe} hp={hp} score={expected} keys={keys} vectors={vectors} ms={ms:F3}");
                }
            }
        }
        cases.Should().Be(960);
        impossible.Should().Be(195);
        (hits + misses).Should().Be(765);
        builds.Should().Be(1);
        warm.Should().Be(764);
        Console.WriteLine($"Gen4 shiny all HP total={cases} hits={hits} misses={misses} impossible={impossible} builds={builds} warm={warm}");
    }

    [Fact]
    public static void WildAllHiddenPowerNativeOptimumAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
        int cases = 0, hits = 0, impossible = 0;
        foreach (var version in new[] { GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS })
        {
            bool hgss = version is GameVersion.HG or GameVersion.SS;
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            foreach (var type in new[] { SlotType4.Grass, SlotType4.Surf, SlotType4.Old_Rod })
            {
                ushort species = type == SlotType4.Grass ? (hgss ? (ushort)16 : (ushort)399) :
                    type == SlotType4.Surf ? (ushort)72 : (ushort)129;
                var enc = EncounterMovesetGenerator.GenerateEncounters(new PK4 { Species = species, Version = version, CurrentLevel = 100 },
                    trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>()
                    .First(e => e.Species == species && e.Version == version && e.Type == type &&
                        e.Form == 0 && e.FixedBall == Ball.None && !e.IsRerollMinimum31 &&
                        !e.Parent.IsCoronetFeebasArea && (type == SlotType4.Grass
                            ? e.LevelMin == e.LevelMax && !(hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e))
                            : (hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e)) &&
                              (type != SlotType4.Surf || e.LevelMin < e.LevelMax)));
                foreach (var (atk, spe) in new (sbyte, sbyte)[] { (31, 31), (0, 31), (31, 0), (0, 0) })
                for (sbyte hp = 0; hp < 16; hp++)
                {
                    byte level = hp % 2 == 0 ? enc.LevelMin : enc.LevelMax;
                    var request = EncounterCriteria.Unrestricted with
                    {
                        Shiny = Shiny.Never, Nature = Nature.Timid, Ability = AbilityPermission.OnlySecond,
                        IV_HP = 31, IV_ATK = atk, IV_DEF = 31, IV_SPE = spe, IV_SPA = 31, IV_SPD = 31,
                        HiddenPowerType = hp, LevelMin = level, LevelMax = level, Mutations = 0,
                    };
                    int[] target = [31, atk, 31, spe, 31, 31];
                    int lower = int.MaxValue;
                    // Independent parity lower bound using native HP predicate.
                    for (int mask = 0; mask < 64; mask++)
                    {
                        uint packed = 0;
                        int lowered = 0;
                        bool valid = true;
                        for (int stat = 0; stat < 6; stat++)
                        {
                            bool drop = (mask & (1 << stat)) != 0;
                            if (target[stat] == 0 && drop) { valid = false; break; }
                            packed |= (uint)(target[stat] - (drop ? 1 : 0)) << (stat * 5);
                            if (drop) lowered++;
                        }
                        if (valid && request.IsSatisfiedHiddenPower(packed))
                            lower = Math.Min(lower, lowered);
                    }
                    APILegality.GetGen4WildHiddenPowerMinimumDeficits(request).Should().Be(lower);
                    var watch = Stopwatch.StartNew();
                    var pk = APILegality.TryGenerateGen4WildBestNonshinyFourDeficit(enc, trainer, request, out int patterns, out int states);
                    double ms = watch.Elapsed.TotalMilliseconds;
                    cases++;
                    if (lower == int.MaxValue)
                    {
                        pk.Should().BeNull();
                        patterns.Should().Be(0); states.Should().Be(0);
                        impossible++;
                        continue;
                    }
                    pk.Should().NotBeNull($"version={version} type={type} atk={atk} spe={spe} hp={hp}");
                    if (pk is null) throw new InvalidOperationException("Feasible bounded HP candidate missing");
                    int score = Score(pk);
                    int expected = ExactWildScorePrefixOracle(enc, trainer, request, level, target, score, out int vectors);
                    score.Should().Be(expected);
                    // Only HP-compatible vectors may enter the native reversal,
                    // and a first hit cannot exceed the complete score prefix.
                    patterns.Should().BeInRange(1, vectors);
                    states.Should().BeLessThanOrEqualTo(patterns * 6);
                    pk.ID32.Should().Be(trainer.ID32);
                    pk.IsShiny.Should().BeFalse();
                    pk.Nature.Should().Be(request.Nature);
                    if (atk == 0) pk.IV_ATK.Should().Be(0);
                    if (spe == 0) pk.IV_SPE.Should().Be(0);
                    (pk.PID & 1).Should().Be(1u);
                    pk.MetLevel.Should().Be(level);
                    request.IsSatisfiedHiddenPower(pk.IV32 & 0x3FFFFFFF).Should().BeTrue();
                    MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
                    var la = new LegalityAnalysis(pk);
                    la.Valid.Should().BeTrue(la.Report());
                    var matched = la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which;
                    matched.Version.Should().Be(version);
                    matched.Location.Should().Be(enc.Location);
                    matched.Type.Should().Be(type);
                    hits++;
                    Console.WriteLine($"Gen4 all HP version={version} type={type} atk={atk} spe={spe} hp={hp} lower={lower} score={score} patterns={patterns} states={states} oracleVectors={vectors} ms={ms:F3}");
                }
            }
        }
        cases.Should().Be(960);
        (hits + impossible).Should().Be(cases);
        Console.WriteLine($"Gen4 all HP total={cases} hits={hits} impossible={impossible}");
    }

    // Independent lexicographic score-prefix oracle: choose changed-stat sets,
    // then enumerate actual IV values, not deficit-sum order. A returned
    // candidate must be optimal against every equal or higher score.
    private static int ExactWildScorePrefixOracle(EncounterSlot4 enc, SimpleTrainerInfo trainer,
        EncounterCriteria request, byte level, int[] target, int threshold, out int vectors)
    {
        int perfect = target.Count(x => x == 31);
        int baseline = perfect * 256 + target.Sum();
        int best = -1, checkedVectors = 0;
        for (int mask = 0; mask < 64; mask++)
        {
            var changed = Enumerable.Range(0, 6).Where(i => (mask & (1 << i)) != 0).ToArray();
            if (changed.Any(i => target[i] != 31)) continue;
            int remaining = baseline - changed.Length * 256 - threshold;
            if (remaining < changed.Length) continue;
            // A native HP check on representative parity assignments
            // eliminates impossible subsets without the solver's flip formula.
            bool possible = false;
            for (int sub = mask; ; sub = (sub - 1) & mask)
            {
                uint parityProbe = 0;
                for (int stat = 0; stat < 6; stat++)
                    parityProbe |= (uint)(target[stat] - ((sub & (1 << stat)) == 0 ? 0 : 1)) << (stat * 5);
                if (request.IsSatisfiedHiddenPower(parityProbe)) { possible = true; break; }
                if (sub == 0) break;
            }
            if (!possible) continue;
            var iv = (int[])target.Clone();
            Visit(0, remaining);
            void Visit(int depth, int budget)
            {
                if (depth == changed.Length)
                {
                    uint packed = (uint)(iv[0] | iv[1] << 5 | iv[2] << 10 | iv[3] << 15 | iv[4] << 20 | iv[5] << 25);
                    if (!request.IsSatisfiedHiddenPower(packed)) return;
                    checkedVectors++;
                    var q = request with
                    {
                        IV_HP = (sbyte)iv[0], IV_ATK = (sbyte)iv[1], IV_DEF = (sbyte)iv[2],
                        IV_SPE = (sbyte)iv[3], IV_SPA = (sbyte)iv[4], IV_SPD = (sbyte)iv[5],
                    };
                    var candidate = ExactWildOracle(enc, trainer, q, level);
                    if (candidate is not null) best = Math.Max(best, Score(candidate));
                    return;
                }
                int stat = changed[depth];
                int max = Math.Min(31, budget - (changed.Length - depth - 1));
                for (int loss = 1; loss <= max; loss++)
                {
                    iv[stat] = 31 - loss;
                    Visit(depth + 1, budget - loss);
                }
                iv[stat] = 31;
            }
        }
        vectors = checkedVectors;
        return best;
    }

    private static int Score(PK4 pk)
    {
        int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
        return ivs.Count(x => x == 31) * 256 + ivs.Sum();
    }

    private static void Verify(PK4 pk, EncounterSlot4 slot, SimpleTrainerInfo trainer, EncounterCriteria criteria)
    {
        pk.ID32.Should().Be(trainer.ID32);
        pk.IsShiny.Should().BeTrue();
        pk.Nature.Should().Be(criteria.Nature);
        if (criteria.IV_ATK == 0) pk.IV_ATK.Should().Be(0);
        if (criteria.IV_SPE == 0) pk.IV_SPE.Should().Be(0);
        var la = new LegalityAnalysis(pk);
        la.Valid.Should().BeTrue(la.Report());
        la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which.Location.Should().Be(slot.Location);
    }
}
