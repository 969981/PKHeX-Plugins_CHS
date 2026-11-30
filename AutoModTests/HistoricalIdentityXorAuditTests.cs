using System;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using AutoModPlugins;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class HistoricalIdentityXorAuditTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(GameVersion.E, true)]
    [InlineData(GameVersion.E, false)]
    [InlineData(GameVersion.FR, true)]
    [InlineData(GameVersion.FR, false)]
    [InlineData(GameVersion.HG, true)]
    [InlineData(GameVersion.HG, false)]
    public void NativeStaticIdentityXorMatrix(GameVersion version, bool shiny)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 15;
        var save = BlankSaveFile.Get(version, "ALM");
        uint state = 0x12345678;
        uint pid = ClassicEraRNG.GetSequentialPID(ref state);
        uint iv = ClassicEraRNG.GetSequentialIVs(ref state);
        ushort pidXor = (ushort)((pid >> 16) ^ (pid & 0xFFFF));
        const ushort tid = 12345;
        var oldTrainer = new SimpleTrainerInfo(version)
        {
            OT = "ALMUT", TID16 = tid,
            SID16 = (ushort)(tid ^ pidXor ^ (shiny ? 0 : 8)), Language = 2
        };
        PKM source;
        if (version == GameVersion.HG)
        {
            var enc = new EncounterStatic4(GameVersion.HGSS)
            {
                Species = 150, Level = 70, Location = 199, GroundTile = GroundTileAllowed.Cave
            };
            var criteria = EncounterCriteria.Unrestricted with
            {
                Nature = (Nature)(pid % 25), Shiny = shiny ? Shiny.Always : Shiny.Never,
                IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
            };
            source = APILegality.TryGenerateGen4StaticMethod1Exact(enc, oldTrainer, criteria, out _)!;
            Assert.NotNull(source);
        }
        else
        {
            var enc = version == GameVersion.E
                ? new EncounterStatic3(384, 70, GameVersion.RSE) { Location = 85 }
                : new EncounterStatic3(150, 70, GameVersion.FRLG) { Location = 141 };
            var native = enc.ConvertToPKM(oldTrainer, EncounterCriteria.Unrestricted);
            native.PID = pid;
            native.IV32 = iv;
            native.RefreshAbility((int)(pid & 1));
            native.ResetPartyStats();
            native.RefreshChecksum();
            source = native;
        }
        var original = new LegalityAnalysis(source);
        Assert.True(original.Valid, original.Report());
        Assert.Equal(shiny, source.IsShiny);
        Assert.Equal(PIDType.Method_1, MethodFinder.Analyze(source).Type);
        var bytes = source.Data.ToArray();
        // Eight XORs in the source shiny bucket, eight in a different bucket,
        // plus 64 deterministic XORs spread across the 16-bit identity domain.
        int sameBucket = (source.TID16 ^ source.SID16) & ~7;
        var xors = new HashSet<ushort>();
        for (int i = 0; i < 8; i++)
        {
            xors.Add((ushort)(sameBucket | i));
            xors.Add((ushort)((sameBucket ^ 8) | i));
        }
        for (int i = 0; i < 64; i++)
            xors.Add((ushort)(i * 997));

        int direct = 0, solved = 0, rejected = 0, unchangedPid = 0;
        int directEligible = 0;
        var watch = Stopwatch.StartNew();
        foreach (ushort xor in xors)
        {
            const ushort targetTid = 13579;
            var trainer = new CustomTools.TrainerData
            {
                OT = "Alice", TID16 = targetTid, SID16 = (ushort)(targetTid ^ xor),
                Language = source.Language, Gender = source.OriginalTrainerGender
            };
            var directCandidate = source.Clone();
            CustomTools.ApplyTrainerInfo(directCandidate, trainer);
            if (!source.IsNicknamed)
                directCandidate.ClearNickname();
            directCandidate.RefreshChecksum();
            bool directValid = directCandidate.IsShiny == source.IsShiny &&
                new LegalityAnalysis(directCandidate).Valid;
            if (directValid)
                directEligible++;
            var result = CustomTools.TryReplaceOT(source, trainer, save);
            if (result is null)
            {
                rejected++;
                continue;
            }
            if (result.PID == source.PID)
            {
                direct++;
                unchangedPid++;
            }
            else
                solved++;
            var final = new LegalityAnalysis(result);
            Assert.True(final.Valid, final.Report());
            Assert.Equal(source.Version, result.Version);
            Assert.Equal(trainer.OT, result.OriginalTrainerName);
            Assert.Equal(trainer.TID16, result.TID16);
            Assert.Equal(trainer.SID16, result.SID16);
            Assert.Equal(source.Nature, result.Nature);
            Assert.Equal(source.IsShiny, result.IsShiny);
            Assert.Equal(source.Gender, result.Gender);
            Assert.Equal(source.Ability, result.Ability);
            Assert.Equal(source.Moves, result.Moves);
            Assert.Equal(source.IV_HP, result.IV_HP);
            Assert.Equal(source.IV_ATK, result.IV_ATK);
            Assert.Equal(source.IV_DEF, result.IV_DEF);
            Assert.Equal(source.IV_SPA, result.IV_SPA);
            Assert.Equal(source.IV_SPD, result.IV_SPD);
            Assert.Equal(source.IV_SPE, result.IV_SPE);
            Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
        }
        Assert.Equal(xors.Count, direct + solved + rejected);
        Assert.Equal(bytes, source.Data.ToArray());
        Assert.True(direct + solved > 0);
        Assert.Equal(directEligible, unchangedPid);
        if (shiny)
            Assert.True(rejected > 0, "Exact IVs cannot satisfy every possible shiny identity.");
        output.WriteLine($"CT-006 XOR version={version} shiny={shiny} seed=12345678 cases={xors.Count} directEligible={directEligible} direct={direct} solved={solved} rejected={rejected} elapsedMs={watch.Elapsed.TotalMilliseconds:F3}");
    }

    // Original upstream legality fixtures (pinned PKHeX bfe89c74); their
    // decrypted native bytes are embedded unchanged, not generated by our solver.
    [Theory]
    [InlineData("Houndoom", PIDType.Method_2, "IdYM7GQrkUnCyc/IvsnJx/8AAgLBv8nMwb//ABFDAADlAAAAVPcAAAApAAB7AC4AuQA8ARQUFCgCAAACAAAAAAAAAAAAOaQpcOb8lwAAAAA=")]
    [InlineData("Quagsire", PIDType.Method_2, "Isf+YGQrkUnLz7vBzcPMv/8AAgLBv8nMwb//AK3iAADDAAAAX3QAAABLAAAZARUAVQGFAAoUDxQAAAAAAAAAAAAAAAAAOZ4p3n3uFgAAAAA=")]
    [InlineData("Masquerain", PIDType.Method_4, "R6lNMvN3VH7Hu83Lz7/Mu8PIAgLNu8y7/87cAEmMAAA4AQAA7kAAAABQAAA9AGIAlABaARQeFA8CAgACAAAAAAAAAAAAHZiggO1UGwAAAAA=")]
    [InlineData("Spinda", PIDType.Method_3, "SbvRPUvCa8SboGGuef8AAOhDAQJNrv////8AACiIAAA0AQAAjAoAAABHAAAhAP0AuQAAACMKFAAAAAAAAAAAAAAAAAAAHI8Jl/00BgAAAAA=")]
    public void NativeWildOriginalFixtureCorrelationAudit(string name, PIDType method, string base64)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 15;
        var source = new PK3(Convert.FromBase64String(base64));
        var original = new LegalityAnalysis(source);
        Assert.True(original.Valid, original.Report());
        Assert.IsType<EncounterSlot3>(original.EncounterOriginal);
        Assert.Equal(method, MethodFinder.Analyze(source).Type);
        var before = source.Data.ToArray();
        int accepted = 0, rejected = 0, directEligible = 0, maxStates = 0;
        var watch = Stopwatch.StartNew();
        var pids = IndependentGen3IVPidOracle(source, method);
        Assert.Contains(source.PID, pids);
        uint pidXor = (source.PID >> 16) ^ (source.PID & 0xFFFF);
        output.WriteLine($"CT-006 fixture={name} pid={source.PID:X8} iv={source.IV32:X8} version={source.Version} nature={source.Nature} gender={source.Gender} personalRatio={source.PersonalInfo.Gender} nativeRatio={EntityGender.GetGenderRatio(source.Species)} fateful={source.FatefulEncounter} oraclePids={string.Join(",", pids)}");
        for (int i = 0; i < 8; i++)
        {
            ushort xor = (ushort)(pidXor ^ (uint)(source.IsShiny ? i : 8 + i));
            const ushort tid = 13579;
            var trainer = new SimpleTrainerInfo(source.Version)
            {
                OT = source.OriginalTrainerName, TID16 = tid, SID16 = (ushort)(tid ^ xor),
                Gender = source.OriginalTrainerGender, Language = source.Language
            };
            var candidate = source.Clone();
            candidate.TID16 = trainer.TID16;
            candidate.SID16 = trainer.SID16;
            candidate.RefreshChecksum();
            var direct = new LegalityAnalysis(candidate);
            if (direct.Valid && Equals(original.EncounterOriginal, direct.EncounterOriginal) && candidate.IsShiny == source.IsShiny)
                directEligible++;

            var expected = new HashSet<uint>();
            foreach (uint pid in pids)
            {
                var probe = candidate.Clone();
                probe.PID = pid;
                if (probe.Nature != source.Nature || probe.Gender != source.Gender ||
                    probe.Form != source.Form || probe.Ability != source.Ability ||
                    probe.IsShiny != source.IsShiny || (pid & 1) != (source.PID & 1) ||
                    MethodFinder.Analyze(probe).Type != method)
                    continue;
                probe.RefreshChecksum();
                var check = new LegalityAnalysis(probe);
                if (check.Valid && Equals(check.EncounterOriginal, original.EncounterOriginal))
                    expected.Add(pid);
            }

            var result = APILegality.TryRepairNativeHistoricalOT(source, candidate, trainer, out int searched);
            maxStates = Math.Max(maxStates, searched);
            output.WriteLine($"CT-006 wild case={name}/{i} xor={xor:X4} direct={direct.Valid} sameEncounter={Equals(original.EncounterOriginal, direct.EncounterOriginal)} oracle={expected.Count} searched={searched} accepted={result is not null} report={direct.Report()}");
            Assert.Equal(expected.Count != 0, result is not null);
            if (result is null)
            {
                rejected++;
                continue;
            }
            Assert.Contains(result.PID, expected);
            Assert.Equal(source.IV32, ((PK3)result).IV32);
            Assert.Equal(trainer.ID32, result.ID32);
            Assert.Equal(method, MethodFinder.Analyze(result).Type);
            Assert.Equal(source.Form, result.Form);
            var final = new LegalityAnalysis(result);
            Assert.True(final.Valid, final.Report());
            Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
            accepted++;
        }
        Assert.Equal(before, source.Data.ToArray());
        Assert.Equal(8, accepted + rejected);
        // Independently enumerate exact-IV joint attribute outcomes. Include
        // known possible targets from the oracle and explicit toggle requests.
        var targets = new HashSet<(bool Shiny, Nature Nature, int Gender)>
        {
            (!source.IsShiny, source.Nature, source.Gender),
            (source.IsShiny, (Nature)(((int)source.Nature + 1) % 25), source.Gender),
            (source.IsShiny, source.Nature, source.Gender == 0 ? 1 : 0),
        };
        var validPids = new Dictionary<uint, (bool Shiny, Nature Nature, int Gender)>();
        foreach (uint pid in pids)
        {
            var probe = (PK3)source.Clone();
            probe.PID = pid;
            probe.RefreshChecksum();
            if (probe.Form != source.Form || probe.Ability != source.Ability ||
                (pid & 1) != (source.PID & 1) || MethodFinder.Analyze(probe).Type != method)
                continue;
            var check = new LegalityAnalysis(probe);
            if (!check.Valid || !Equals(check.EncounterOriginal, original.EncounterOriginal))
                continue;
            var target = (probe.IsShiny, probe.Nature, (int)probe.Gender);
            validPids.Add(pid, target);
            targets.Add(target);
        }
        Assert.Contains(source.PID, validPids.Keys);
        targets.Remove((source.IsShiny, source.Nature, source.Gender));
        int attributeAccepted = 0;
        foreach (var target in targets)
        {
            var expected = new HashSet<uint>();
            foreach (var entry in validPids)
                if (entry.Value == target)
                    expected.Add(entry.Key);
            var candidate = APILegality.TryChangeNativeGen3Attributes(source,
                target.Shiny, target.Nature, target.Gender, out int searched);
            Assert.InRange(searched, 1, 32);
            Assert.Equal(expected.Count != 0, candidate is not null);
            if (candidate is null)
                continue;
            Assert.Contains(candidate.PID, expected);
            Assert.Equal(source.IV32, ((PK3)candidate).IV32);
            Assert.Equal(source.ID32, candidate.ID32);
            Assert.Equal(target.Shiny, candidate.IsShiny);
            Assert.Equal(target.Nature, candidate.Nature);
            Assert.Equal(target.Gender, (int)candidate.Gender);
            var final = new LegalityAnalysis(candidate);
            Assert.True(final.Valid, final.Report());
            Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
            attributeAccepted++;
        }
        Assert.Equal(before, source.Data.ToArray());
        output.WriteLine($"CT-012 wild attributes={name} method={method} accepted={attributeAccepted}/{targets.Count}");
        // Independent exhaustive comparison for exact or distance-one
        // single-stat candidates. Do not use the production reversal APIs.
        var nearest = new Dictionary<(bool Shiny, Nature Nature, int Gender), int>();
        foreach (var target in validPids.Values)
            nearest[target] = 0;
        uint originalIV = source.IV32;
        for (int stat = 0; stat < 6; stat++)
        {
            int shift = stat * 5;
            int current = (int)((originalIV >> shift) & 31);
            if (current == 0)
                continue;
            foreach (int delta in new[] { -1, 1 })
            {
                int value = current + delta;
                if ((uint)value > 31)
                    continue;
                var template = (PK3)source.Clone();
                template.IV32 = (originalIV & ~(31u << shift)) | ((uint)value << shift);
                foreach (uint pid in IndependentGen3IVPidOracle(template, method))
                {
                    if ((pid & 1) != (source.PID & 1))
                        continue;
                    var probe = (PK3)template.Clone();
                    probe.PID = pid;
                    probe.ResetPartyStats();
                    probe.RefreshChecksum();
                    if (probe.Form != source.Form || probe.Ability != source.Ability ||
                        MethodFinder.Analyze(probe).Type != method)
                        continue;
                    var check = new LegalityAnalysis(probe);
                    if (!check.Valid || !Equals(check.EncounterOriginal, original.EncounterOriginal))
                        continue;
                    var target = (probe.IsShiny, probe.Nature, (int)probe.Gender);
                    nearest.TryAdd(target, 1);
                }
            }
        }
        nearest.Remove((source.IsShiny, source.Nature, source.Gender));
        var closestTargets = new HashSet<(bool Shiny, Nature Nature, int Gender)>(targets);
        closestTargets.UnionWith(nearest.Keys);
        int adjusted = 0, exactCount = 0;
        foreach (var target in closestTargets)
        {
            bool expected = nearest.TryGetValue(target, out int distance);
            var result = APILegality.TryChangeNativeGen3AttributesClosest(source,
                target.Shiny, target.Nature, target.Gender, 1, out int patterns, out int searched);
            Assert.InRange(patterns, 1, 13);
            Assert.InRange(searched, 0, patterns * 32);
            Assert.Equal(expected, result is not null);
            var strict = CustomTools.GetHistoricalAttributeCandidate(source, target.Shiny, target.Nature,
                target.Gender, CustomTools.HistoricalAttributeMode.Exact);
            Assert.Equal(nearest.TryGetValue(target, out int strictDistance) && strictDistance == 0, strict is not null);
            var menuNearest = CustomTools.GetHistoricalAttributeCandidate(source, target.Shiny, target.Nature,
                target.Gender, CustomTools.HistoricalAttributeMode.NearestSingleIV);
            if (result is not null)
            {
                Assert.NotNull(menuNearest);
                Assert.Equal(result.PID, menuNearest!.PID);
                Assert.Equal(((PK3)result).IV32, ((PK3)menuNearest).IV32);
            }
            if (result is null)
                continue;
            var pk = (PK3)result;
            int changes = 0, actualDistance = 0;
            for (int stat = 0; stat < 6; stat++)
            {
                int oldIV = (int)((originalIV >> (stat * 5)) & 31);
                int newIV = (int)((pk.IV32 >> (stat * 5)) & 31);
                if (oldIV == 0)
                    Assert.Equal(0, newIV);
                if (oldIV != newIV)
                    changes++;
                actualDistance += Math.Abs(oldIV - newIV);
            }
            Assert.InRange(changes, 0, 1);
            Assert.Equal(distance, actualDistance);
            Assert.Equal(originalIV & 0xC0000000u, pk.IV32 & 0xC0000000u);
            Assert.Equal(source.ID32, pk.ID32);
            Assert.Equal(target.Shiny, pk.IsShiny);
            Assert.Equal(target.Nature, pk.Nature);
            Assert.Equal(target.Gender, (int)pk.Gender);
            Assert.Equal(source.Ability, pk.Ability);
            var final = new LegalityAnalysis(pk);
            Assert.True(final.Valid, final.Report());
            Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
            if (distance == 1)
                adjusted++;
            else
                exactCount++;
        }
        Assert.Equal(before, source.Data.ToArray());
        Assert.Null(APILegality.TryChangeNativeGen3AttributesClosest(source,
            !source.IsShiny, source.Nature, source.Gender, 32, out int invalidPatterns, out _));
        Assert.Equal(0, invalidPatterns);
        output.WriteLine($"CT-015 nearest Gen3 fixture={name} exact={exactCount} adjusted={adjusted} total={closestTargets.Count}");
        AssertWildShinyOptimum(source, method, name);


        output.WriteLine($"CT-006 wild fixture={name} method={method} accepted={accepted}/8 rejected={rejected} directEligible={directEligible} maxStates={maxStates} elapsedMs={watch.Elapsed.TotalMilliseconds:F3}");
    }

    [Theory]
    [InlineData(GameVersion.Pt, 399)]
    [InlineData(GameVersion.HG, 16)]
    public void NativeGen4GrassJointAttributesMatchIndependentOracle(GameVersion version, int species)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 15;
        bool hgss = version == GameVersion.HG;
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        var search = new PK4 { Species = (ushort)species, Version = version, CurrentLevel = 100 };
        var enc = EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
            .OfType<EncounterSlot4>().First(e => e.Species == species && e.Version == version && e.Type == SlotType4.Grass &&
                e.LevelMin == e.LevelMax && e.FixedBall == Ball.None && !e.IsRerollMinimum31 &&
                e.Form == 0 && (hgss ? !MethodK.IsLevelRand(e) : !MethodJ.IsLevelRand(e)));
        var pi = PersonalTable.HGSS[species];
        int accepted = 0, cases = 0;
        for (uint i = 0; i < 8; i++)
        {
            var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
            uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + (uint)species);
            if (hgss)
                enc.SetRandomK(source, pi, EncounterCriteria.Unrestricted, seed);
            else
                enc.SetRandomJ(source, pi, EncounterCriteria.Unrestricted, seed);
            source.ResetPartyStats();
            source.RefreshChecksum();
            var original = new LegalityAnalysis(source);
            Assert.True(original.Valid, original.Report());
            Assert.IsType<EncounterSlot4>(original.EncounterOriginal);
            var before = source.Data.ToArray();
            var targets = new HashSet<(bool Shiny, Nature Nature, int Gender)>
            {
                (!source.IsShiny, source.Nature, source.Gender),
                (source.IsShiny, (Nature)(((int)source.Nature + 1) % 25), source.Gender),
                (source.IsShiny, source.Nature, source.Gender == 0 ? 1 : 0),
            };
            var valid = new Dictionary<uint, (bool Shiny, Nature Nature, int Gender)>();
            uint first = source.IV32 & 0x7FFF, second = (source.IV32 >> 15) & 0x7FFF;
            for (uint highBit = 0; highBit <= 1; highBit++)
            for (uint low = 0; low < 0x10000; low++)
            {
                uint firstState = ((first | (highBit << 15)) << 16) | low;
                if (((LCRNG.Next(firstState) >> 16) & 0x7FFF) != second)
                    continue;
                uint origin = LCRNG.Prev3(firstState);
                uint state = origin;
                uint pid = ClassicEraRNG.GetSequentialPID(ref state);
                if ((pid & 1) != (source.PID & 1))
                    continue;
                var probe = (PK4)source.Clone();
                probe.PID = pid;
                probe.Gender = EntityGender.GetFromPIDAndRatio(pid, pi.Gender);
                probe.RefreshAbility((int)(pid & 1));
                probe.ResetPartyStats();
                probe.RefreshChecksum();
                if (probe.Ability != source.Ability || probe.Form != source.Form ||
                    MethodFinder.Analyze(probe).Type != PIDType.Method_1)
                    continue;
                var check = new LegalityAnalysis(probe);
                if (!check.Valid || !Equals(check.EncounterOriginal, original.EncounterOriginal))
                    continue;
                var target = (probe.IsShiny, probe.Nature, (int)probe.Gender);
                valid[pid] = target;
                targets.Add(target);
            }
            Assert.Contains(source.PID, valid.Keys);
            targets.Remove((source.IsShiny, source.Nature, source.Gender));
            foreach (var target in targets)
            {
                var expected = valid.Where(e => e.Value == target).Select(e => e.Key).ToHashSet();
                var result = APILegality.TryChangeNativeGen4GrassAttributes(source,
                    target.Shiny, target.Nature, target.Gender, out int searched);
                Assert.InRange(searched, 1, 6);
                Assert.Equal(expected.Count != 0, result is not null);
                cases++;
                if (result is null)
                    continue;
                accepted++;
                Assert.Contains(result.PID, expected);
                Assert.Equal(source.IV32, ((PK4)result).IV32);
                Assert.Equal(source.ID32, result.ID32);
                Assert.Equal(source.MetLevel, result.MetLevel);
                Assert.Equal(source.CurrentLevel, result.CurrentLevel);
                var final = new LegalityAnalysis(result);
                Assert.True(final.Valid, final.Report());
                Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
            }
            Assert.Equal(before, source.Data.ToArray());
            if (i == 0)
            {
                AssertWildShinyOptimum(source, PIDType.Method_1, version.ToString());
                AssertGen4NearestIV(source);
            }
        }
        output.WriteLine($"CT-014 native Gen4 grass version={version} accepted={accepted}/{cases}");
    }

    // CT-015K3 inventory: all Gen4 species at base form, direct native
    // encounter slots exposed by the Core generator. Distinct slot objects,
    // not a claim to enumerate every raw ROM table row or time-of-day variant.
    [Theory]
    [InlineData(GameVersion.D)]
    [InlineData(GameVersion.P)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.SS)]
    public void Gen4AllSpeciesNativeWildCoverageAudit(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 30;
        bool hgss = version is GameVersion.HG or GameVersion.SS;
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        var slots = new HashSet<EncounterSlot4>();
        for (ushort species = 1; species <= 493; species++)
        {
            var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
            foreach (var enc in EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
                         .OfType<EncounterSlot4>())
            {
                if (enc.Version == version && enc.Species == species && enc.Form == 0)
                    slots.Add(enc);
            }
        }
        string Classify(EncounterSlot4 enc)
        {
            bool grass = enc.Type == SlotType4.Grass;
            bool surf = enc.Type == SlotType4.Surf;
            bool fishing = enc.Type is SlotType4.Old_Rod or SlotType4.Good_Rod or SlotType4.Super_Rod;
            if (!grass && !surf && !fishing)
                return "OtherType";
            if (enc.Parent.IsCoronetFeebasArea)
                return "SpecialFeebasArea";
            if (enc.FixedBall != Ball.None || enc.IsRerollMinimum31 || enc.Species == (ushort)Species.Unown ||
                PersonalTable.HGSS[enc.Species].FormCount != 1)
                return "SpecialMetadata";
            bool random = hgss ? MethodK.IsLevelRand(enc) : MethodJ.IsLevelRand(enc);
            bool activation = hgss ? MethodK.IsEncounterCheckApplicable(enc.Type) : MethodJ.IsEncounterCheckApplicable(enc.Type);
            if (enc.LevelMin > enc.LevelMax || grass && (random || activation || enc.LevelMin != enc.LevelMax) ||
                surf && (!random || activation || enc.LevelMin >= enc.LevelMax) ||
                fishing && (!random || !activation))
                return "UnsupportedRngShape";
            return "OrdinaryCandidate";
        }
        int eligible = 0, verified = 0, noFixture = 0, misses = 0;
        foreach (var type in new[] { SlotType4.Grass, SlotType4.Surf, SlotType4.Old_Rod, SlotType4.Good_Rod, SlotType4.Super_Rod })
        {
            var all = slots.Where(e => e.Type == type).ToArray();
            var ordinary = all.Where(e => Classify(e) == "OrdinaryCandidate").ToArray();
            int pilot = ordinary.Count(e => type == SlotType4.Grass ||
                (type == SlotType4.Surf ? APILegality.IsVerifiedGen4SurfSlot(e) : APILegality.IsVerifiedGen4FishingSlot(e)));
            int typeVerified = 0, typeNoFixture = 0, typeMiss = 0, groups = 0;
            foreach (var group in ordinary.GroupBy(e => e.Species).OrderBy(g => g.Key))
            {
                groups++;
                PK4? fixture = null;
                EncounterSlot4? matched = null;
                foreach (var enc in group.OrderBy(e => e.Location).ThenBy(e => e.SlotNumber).Take(4))
                {
                    var pi = PersonalTable.HGSS[enc.Species];
                    for (uint i = 0; i < 8 && fixture is null; i++)
                    {
                        var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                        uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + enc.Species);
                        if (hgss)
                            enc.SetRandomK(source, pi, EncounterCriteria.Unrestricted, seed);
                        else
                            enc.SetRandomJ(source, pi, EncounterCriteria.Unrestricted, seed);
                        source.ResetPartyStats();
                        source.RefreshChecksum();
                        var original = new LegalityAnalysis(source);
                        if (original.Valid && Equals(original.EncounterOriginal, enc) &&
                            MethodFinder.Analyze(source).Type == PIDType.Method_1)
                        {
                            fixture = source;
                            matched = enc;
                        }
                    }
                    if (fixture is not null)
                        break;
                }
                if (fixture is null || matched is null)
                {
                    typeNoFixture++;
                    output.WriteLine($"CT-015K3 missingFixture version={version} type={type} species={group.Key}");
                    continue;
                }
                var before = fixture.Data.ToArray();
                byte level = fixture.MetLevel;
                var request = EncounterCriteria.Unrestricted with
                {
                    Shiny = fixture.IsShiny ? Shiny.Always : Shiny.Never,
                    Nature = fixture.Nature, Gender = (Gender)fixture.Gender,
                    Ability = (fixture.PID & 1) == 0 ? AbilityPermission.OnlyFirst : AbilityPermission.OnlySecond,
                    LevelMin = level, LevelMax = level, Mutations = 0,
                    IV_HP = (sbyte)fixture.IV_HP, IV_ATK = (sbyte)fixture.IV_ATK, IV_DEF = (sbyte)fixture.IV_DEF,
                    IV_SPE = (sbyte)fixture.IV_SPE, IV_SPA = (sbyte)fixture.IV_SPA, IV_SPD = (sbyte)fixture.IV_SPD,
                };
                int states;
                var result = type switch
                {
                    SlotType4.Grass => APILegality.TryGenerateGen4GrassMethodJKExact(matched, trainer, request, out states, fixture),
                    SlotType4.Surf => APILegality.TryGenerateGen4SurfMethodJKExact(matched, trainer, request, level, out states, fixture),
                    _ => APILegality.TryGenerateGen4FishingMethodJKExact(matched, trainer, request, level, out states, fixture),
                };
                Assert.InRange(states, 0, 6);
                Assert.Equal(before, fixture.Data.ToArray());
                if (result is null)
                {
                    typeMiss++;
                    output.WriteLine($"CT-015K3 reverseMiss version={version} type={type} species={group.Key} location={matched.Location} slot={matched.SlotNumber} level={level}");
                    continue;
                }
                Assert.Equal(fixture.IV32, result.IV32);
                Assert.Equal(fixture.ID32, result.ID32);
                Assert.Equal(fixture.MetLevel, result.MetLevel);
                Assert.Equal(fixture.CurrentLevel, result.CurrentLevel);
                Assert.Equal(fixture.Nature, result.Nature);
                Assert.Equal(fixture.Gender, result.Gender);
                Assert.Equal(fixture.Ability, result.Ability);
                Assert.Equal(fixture.IsShiny, result.IsShiny);
                var final = new LegalityAnalysis(result);
                Assert.True(final.Valid, final.Report());
                Assert.Equal(matched, final.EncounterOriginal);
                typeVerified++;
            }
            Assert.Equal(groups, typeVerified + typeNoFixture + typeMiss);
            eligible += groups;
            verified += typeVerified;
            noFixture += typeNoFixture;
            misses += typeMiss;
            output.WriteLine($"CT-015K3 inventory version={version} type={type} slots={all.Length} species={all.Select(e => e.Species).Distinct().Count()} ordinarySlots={ordinary.Length} baselineFullShinyEligibleSlots={pilot} groups={groups} verified={typeVerified} noFixture={typeNoFixture} reverseMiss={typeMiss}");
        }
        foreach (var category in slots.GroupBy(Classify).OrderBy(g => g.Key))
            output.WriteLine($"CT-015K3 category version={version} reason={category.Key} slots={category.Count()}");
        Assert.NotEmpty(slots);
        Assert.True(eligible > 0 && verified > 0);
        Assert.Equal(eligible, verified + noFixture + misses);
        output.WriteLine($"CT-015K3 total version={version} searchedSpecies=493 nativeSlots={slots.Count} nativeSpecies={slots.Select(e => e.Species).Distinct().Count()} groups={eligible} verified={verified} noFixture={noFixture} reverseMiss={misses}");
    }

    // CT-015K4: distinguish native object counts from projected slot keys,
    // and identify actual unsupported RNG shapes before widening dispatch.
    [Theory]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.SS)]
    public void Gen4HGSSWaterSlotProjectionDiagnostics(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        var slots = new HashSet<EncounterSlot4>();
        for (ushort species = 1; species <= 493; species++)
        {
            var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
            foreach (var enc in EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
                         .OfType<EncounterSlot4>())
                if (enc.Version == version && enc.Species == species && enc.Form == 0)
                    slots.Add(enc);
        }
        foreach (var type in new[] { SlotType4.Grass, SlotType4.Surf, SlotType4.Old_Rod, SlotType4.Good_Rod, SlotType4.Super_Rod })
        {
            var all = slots.Where(e => e.Type == type).ToArray();
            var groups = all.GroupBy(e => (e.Species, e.Location, e.SlotNumber, e.LevelMin, e.LevelMax,
                e.FixedBall, e.IsRerollMinimum31, e.Parent.IsCoronetFeebasArea)).ToArray();
            Assert.Equal(all.Length, groups.Sum(g => g.Count()));
            output.WriteLine($"CT-015K4 projection version={version} type={type} objects={all.Length} keys={groups.Length} duplicateObjects={all.Length - groups.Length}");
            foreach (var shape in all.GroupBy(e => (Random: MethodK.IsLevelRand(e), Activation: MethodK.IsEncounterCheckApplicable(e.Type),
                         FixedLevel: e.LevelMin == e.LevelMax, e.FixedBall, e.IsRerollMinimum31)))
            {
                var k = shape.Key;
                output.WriteLine($"CT-015K4 shape version={version} type={type} random={k.Random} activation={k.Activation} fixedLevel={k.FixedLevel} fixedBall={k.FixedBall} reroll={k.IsRerollMinimum31} objects={shape.Count()} species={shape.Select(e => e.Species).Distinct().Count()}");
            }
            foreach (var g in groups.Where(g => g.Count() > 1).OrderByDescending(g => g.Count()).Take(8))
                output.WriteLine($"CT-015K4 projectedDuplicate version={version} type={type} species={g.Key.Species} location={g.Key.Location} slot={g.Key.SlotNumber} min={g.Key.LevelMin} max={g.Key.LevelMax} objects={g.Count()}");
        }
        Assert.NotEmpty(slots);
    }

    // The two missing species/type/version groups in CT-015K3 are
    // native D/P Gengar. Exhaust a wider but bounded forward sample;
    // log candidate validity and actual matched encounter independently.
    [Theory]
    [InlineData(GameVersion.D)]
    [InlineData(GameVersion.P)]
    public void Gen4GengarNativeGrassFixtureGapDiagnostics(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 30;
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        var slots = EncounterMovesetGenerator.GenerateEncounters(
                new PK4 { Species = 94, Version = version, CurrentLevel = 100 },
                trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>()
            .Where(e => e.Species == 94 && e.Version == version && e.Type == SlotType4.Grass && e.Form == 0)
            .Distinct().ToArray();
        Assert.NotEmpty(slots);
        int total = 0, invalid = 0, wrongEncounter = 0, wrongMethod = 0, exact = 0, misses = 0;
        foreach (var enc in slots)
        {
            var pi = PersonalTable.HGSS[enc.Species];
            int[] counts = new int[5];
            var reasons = new Dictionary<string, int>();
            for (uint i = 0; i < 64; i++)
            {
                var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + enc.Species);
                enc.SetRandomJ(source, pi, EncounterCriteria.Unrestricted, seed);
                source.ResetPartyStats();
                source.RefreshChecksum();
                var la = new LegalityAnalysis(source);
                var method = MethodFinder.Analyze(source).Type;
                total++;
                if (!la.Valid)
                {
                    invalid++;
                    counts[0]++;
                    if (counts[0] == 1)
                        output.WriteLine($"CT-015K4 gengarInvalid version={version} location={enc.Location} slot={enc.SlotNumber} report={la.Report().Replace("\\r", " ").Replace("\\n", " ")}");
                    continue;
                }
                if (!Equals(la.EncounterOriginal, enc))
                {
                    wrongEncounter++;
                    counts[1]++;
                    string key = la.EncounterOriginal is EncounterSlot4 actual
                        ? $"{actual.Species}/{actual.Location}/{actual.SlotNumber}/{actual.Type}/{actual.LevelMin}-{actual.LevelMax}"
                        : la.EncounterOriginal.GetType().Name;
                    reasons[key] = reasons.GetValueOrDefault(key) + 1;
                    continue;
                }
                if (method != PIDType.Method_1)
                {
                    wrongMethod++;
                    counts[2]++;
                    continue;
                }
                var request = EncounterCriteria.Unrestricted with
                {
                    Shiny = source.IsShiny ? Shiny.Always : Shiny.Never, Nature = source.Nature,
                    Gender = (Gender)source.Gender,
                    Ability = (source.PID & 1) == 0 ? AbilityPermission.OnlyFirst : AbilityPermission.OnlySecond,
                    IV_HP = (sbyte)source.IV_HP, IV_ATK = (sbyte)source.IV_ATK, IV_DEF = (sbyte)source.IV_DEF,
                    IV_SPE = (sbyte)source.IV_SPE, IV_SPA = (sbyte)source.IV_SPA, IV_SPD = (sbyte)source.IV_SPD,
                };
                var before = source.Data.ToArray();
                var result = APILegality.TryGenerateGen4GrassMethodJKExact(enc, trainer, request, out int searched, source);
                Assert.InRange(searched, 0, 6);
                Assert.Equal(before, source.Data.ToArray());
                if (result is null)
                {
                    misses++;
                    counts[4]++;
                    continue;
                }
                Assert.Equal(source.IV32, result.IV32);
                var final = new LegalityAnalysis(result);
                Assert.True(final.Valid, final.Report());
                Assert.Equal(enc, final.EncounterOriginal);
                exact++;
                counts[3]++;
            }
            Assert.Equal(64, counts.Sum());
            output.WriteLine($"CT-015K4 gengarSlot version={version} location={enc.Location} slot={enc.SlotNumber} min={enc.LevelMin} max={enc.LevelMax} invalid={counts[0]} wrongEncounter={counts[1]} wrongMethod={counts[2]} verified={counts[3]} reverseMiss={counts[4]}");
            foreach (var reason in reasons.OrderByDescending(x => x.Value).Take(8))
                output.WriteLine($"CT-015K4 gengarMatched version={version} expectedLocation={enc.Location} expectedSlot={enc.SlotNumber} actual={reason.Key} count={reason.Value}");
        }
        Assert.Equal(slots.Length * 64, total);
        Assert.Equal(total, invalid + wrongEncounter + wrongMethod + exact + misses);
        output.WriteLine($"CT-015K4 gengarTotal version={version} slots={slots.Length} samples={total} invalid={invalid} wrongEncounter={wrongEncounter} wrongMethod={wrongMethod} verified={exact} reverseMiss={misses}");
    }

    // CT-015J research: verify source-preserving exact reversal beyond
    // the existing public pilot allowlists, without changing dispatch.
    [Theory]
    [InlineData(GameVersion.D)]
    [InlineData(GameVersion.P)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.SS)]
    public void ExpandedGen4OrdinaryWaterNativeExactAudit(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 30;
        bool hgss = version is GameVersion.HG or GameVersion.SS;
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        int total = 0, maxStates = 0;
        foreach (var type in new[] { SlotType4.Surf, SlotType4.Old_Rod, SlotType4.Good_Rod, SlotType4.Super_Rod })
        {
            bool surf = type == SlotType4.Surf;
            var candidates = new ushort[] { 118, 60, 54, 339, 223, 90, 116, 170, 211, 130, 119, 318, 366, 72, 129, 120, 41, 74, 194, 79 }
                .Where(species => PersonalTable.HGSS[species].FormCount == 1)
                .SelectMany(species => EncounterMovesetGenerator.GenerateEncounters(
                    new PK4 { Species = species, Version = version, CurrentLevel = 100 },
                    trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>()
                    .Where(e => e.Species == species))
                .Where(e => e.Version == version && e.Type == type && e.Form == 0 &&
                    e.FixedBall == Ball.None && !e.IsRerollMinimum31 && !e.Parent.IsCoronetFeebasArea &&
                    e.LevelMin >= 2 && e.LevelMin <= e.LevelMax &&
                    (surf ? e.LevelMin < e.LevelMax && e.Species != 72 : !APILegality.IsVerifiedGen4FishingSlot(e)) &&
                    (hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e)) &&
                    (hgss ? MethodK.IsEncounterCheckApplicable(e.Type) : MethodJ.IsEncounterCheckApplicable(e.Type)) != surf)
                .GroupBy(e => (e.Species, e.Location, e.SlotNumber, e.LevelMin, e.LevelMax))
                .Select(g => g.First()).ToArray();
            int slots = 0;
            foreach (var enc in candidates)
            {
                if (slots == 2)
                    break;
                var pi = PersonalTable.HGSS[enc.Species];
                var fixtures = new List<PK4>(2);
                for (uint i = 0; i < 24 && fixtures.Count < 2; i++)
                {
                    var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                    uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + enc.Species);
                    if (hgss)
                        enc.SetRandomK(source, pi, EncounterCriteria.Unrestricted, seed);
                    else
                        enc.SetRandomJ(source, pi, EncounterCriteria.Unrestricted, seed);
                    source.ResetPartyStats();
                    source.RefreshChecksum();
                    var original = new LegalityAnalysis(source);
                    if (original.Valid && Equals(original.EncounterOriginal, enc) &&
                        MethodFinder.Analyze(source).Type == PIDType.Method_1)
                        fixtures.Add(source);
                }
                if (fixtures.Count != 2)
                    continue;
                foreach (var source in fixtures)
                {
                    var before = source.Data.ToArray();
                    byte level = source.MetLevel;
                    var request = EncounterCriteria.Unrestricted with
                    {
                        Shiny = source.IsShiny ? Shiny.Always : Shiny.Never,
                        Nature = source.Nature, Gender = (Gender)source.Gender,
                        Ability = (source.PID & 1) == 0 ? AbilityPermission.OnlyFirst : AbilityPermission.OnlySecond,
                        LevelMin = level, LevelMax = level, Mutations = 0,
                        IV_HP = (sbyte)source.IV_HP, IV_ATK = (sbyte)source.IV_ATK, IV_DEF = (sbyte)source.IV_DEF,
                        IV_SPE = (sbyte)source.IV_SPE, IV_SPA = (sbyte)source.IV_SPA, IV_SPD = (sbyte)source.IV_SPD,
                    };
                    PK4? Solve(byte requestedLevel, out int states) => surf
                        ? APILegality.TryGenerateGen4SurfMethodJKExact(enc, trainer, request, requestedLevel, out states, source)
                        : APILegality.TryGenerateGen4FishingMethodJKExact(enc, trainer, request, requestedLevel, out states, source);
                    var result = Solve(level, out int searched);
                    Assert.NotNull(result);
                    Assert.InRange(searched, 1, 6);
                    maxStates = Math.Max(maxStates, searched);
                    Assert.Equal(source.IV32, result!.IV32);
                    Assert.Equal(source.ID32, result.ID32);
                    Assert.Equal(source.OriginalTrainerName, result.OriginalTrainerName);
                    Assert.Equal(source.MetLevel, result.MetLevel);
                    Assert.Equal(source.CurrentLevel, result.CurrentLevel);
                    Assert.Equal(source.Nature, result.Nature);
                    Assert.Equal(source.Gender, result.Gender);
                    Assert.Equal(source.Ability, result.Ability);
                    Assert.Equal(source.IsShiny, result.IsShiny);
                    Assert.Equal(PIDType.Method_1, MethodFinder.Analyze(result).Type);
                    var final = new LegalityAnalysis(result);
                    Assert.True(final.Valid, final.Report());
                    Assert.Equal(enc, final.EncounterOriginal);
                    Assert.Null(Solve((byte)(enc.LevelMax + 1), out int rejected));
                    Assert.Equal(0, rejected);
                    Assert.Equal(before, source.Data.ToArray());
                    total++;
                }
                slots++;
                output.WriteLine($"CT-015J expanded version={version} type={type} species={enc.Species} location={enc.Location} slot={enc.SlotNumber} min={enc.LevelMin} max={enc.LevelMax} cases=2");
            }
            Assert.Equal(2, slots);
        }
        Assert.Equal(16, total);
        output.WriteLine($"CT-015J expanded version={version} slots=8 cases={total} maxStates={maxStates}");
    }

    [Theory]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.HG)]
    public void NativeSurfAttributesPreserveExactCaptureLevel(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 15;
        bool hgss = version == GameVersion.HG;
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        var enc = new ushort[] { 41, 74, 72, 54, 60, 129, 118, 194, 79, 92, 66, 95 }
            .SelectMany(species => EncounterMovesetGenerator.GenerateEncounters(
                new PK4 { Species = species, Version = version, CurrentLevel = 100 },
                trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>())
            .First(e => e.Version == version && e.Type == SlotType4.Surf && e.LevelMin < e.LevelMax &&
                e.FixedBall == Ball.None && !e.IsRerollMinimum31 && e.Form == 0 &&
                PersonalTable.HGSS[e.Species].FormCount == 1 &&
                (hgss ? MethodK.IsLevelRand(e) && !MethodK.IsEncounterCheckApplicable(e.Type)
                    : MethodJ.IsLevelRand(e) && !MethodJ.IsEncounterCheckApplicable(e.Type)));
        int positive = 0, exactPositive = 0, total = 0;
        var levels = new HashSet<byte>();
        for (uint i = 0; i < 8; i++)
        {
            var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
            var pi = PersonalTable.HGSS[enc.Species];
            uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + enc.Species);
            if (hgss)
                enc.SetRandomK(source, pi, EncounterCriteria.Unrestricted, seed);
            else
                enc.SetRandomJ(source, pi, EncounterCriteria.Unrestricted, seed);
            source.ResetPartyStats();
            source.RefreshChecksum();
            var original = new LegalityAnalysis(source);
            Assert.True(original.Valid, original.Report());
            Assert.IsType<EncounterSlot4>(original.EncounterOriginal);
            levels.Add(source.MetLevel);
            var before = source.Data.ToArray();
            for (int n = 0; n < 25; n++)
            {
                var nature = (Nature)n;
                if (nature == source.Nature)
                    continue;
                var exact = APILegality.TryChangeNativeGen4WildAttributesClosest(source,
                    source.IsShiny, nature, source.Gender, 0, out _, out _);
                var near = APILegality.TryChangeNativeGen4WildAttributesClosest(source,
                    source.IsShiny, nature, source.Gender, 1, out int patterns, out int states);
                total++;
                Assert.InRange(patterns, 1, 13);
                Assert.InRange(states, 0, patterns * 6);
                if (exact is not null)
                {
                    exactPositive++;
                    Assert.NotNull(near);
                    Assert.Equal(exact.Data.ToArray(), near!.Data.ToArray());
                }
                if (near is not PK4 pk)
                    continue;
                positive++;
                Assert.Equal(source.MetLevel, pk.MetLevel);
                Assert.Equal(source.CurrentLevel, pk.CurrentLevel);
                Assert.Equal(source.ID32, pk.ID32);
                Assert.Equal(source.Gender, pk.Gender);
                Assert.Equal(source.Ability, pk.Ability);
                Assert.Equal(source.IsShiny, pk.IsShiny);
                Assert.Equal(nature, pk.Nature);
                int distance = 0;
                for (int stat = 0; stat < 6; stat++)
                {
                    int a = (int)((source.IV32 >> (stat * 5)) & 31);
                    int b = (int)((pk.IV32 >> (stat * 5)) & 31);
                    if (a == 0)
                        Assert.Equal(0, b);
                    distance += Math.Abs(a - b);
                }
                Assert.Equal(exact is null ? 1 : 0, distance);
                var final = new LegalityAnalysis(pk);
                Assert.True(final.Valid, final.Report());
                Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
            }
            Assert.Equal(before, source.Data.ToArray());
        }
        Assert.True(positive > exactPositive);
        Assert.True(levels.Count > 1);
        output.WriteLine($"CT-015F Surf version={version} levels={levels.Count} exact={exactPositive} nearest={positive} total={total}");
    }

    [Theory]
    [InlineData(GameVersion.D)]
    [InlineData(GameVersion.P)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.SS)]
    public void NativeFishingAttributesPreserveOriginalCapture(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 15;
        bool hgss = version is GameVersion.HG or GameVersion.SS;
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        int exactCount = 0, nearestCount = 0, total = 0;
        foreach (var rod in new[] { SlotType4.Old_Rod, SlotType4.Good_Rod, SlotType4.Super_Rod })
        {
            var enc = new ushort[] { 129, 120 }
                .SelectMany(species => EncounterMovesetGenerator.GenerateEncounters(
                    new PK4 { Species = species, Version = version, CurrentLevel = 100 },
                    trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>())
                .First(e => e.Version == version && e.Type == rod && APILegality.IsVerifiedGen4FishingSlot(e));
            var pi = PersonalTable.HGSS[enc.Species];
            int tested = 0;
            for (uint i = 0; i < 32 && tested < 4; i++)
            {
                var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + enc.Species);
                if (hgss)
                    enc.SetRandomK(source, pi, EncounterCriteria.Unrestricted, seed);
                else
                    enc.SetRandomJ(source, pi, EncounterCriteria.Unrestricted, seed);
                source.ResetPartyStats();
                source.RefreshChecksum();
                var original = new LegalityAnalysis(source);
                if (!original.Valid || !Equals(original.EncounterOriginal, enc))
                    continue;
                tested++;
                var before = source.Data.ToArray();
                for (int n = 0; n < 25; n++)
                {
                    var nature = (Nature)n;
                    if (nature == source.Nature)
                        continue;
                    var exact = CustomTools.GetHistoricalAttributeCandidate(source, source.IsShiny, nature,
                        source.Gender, CustomTools.HistoricalAttributeMode.Exact);
                    var near = APILegality.TryChangeNativeGen4WildAttributesClosest(source,
                        source.IsShiny, nature, source.Gender, 1, out int patterns, out int states);
                    total++;
                    Assert.InRange(patterns, 1, 13);
                    Assert.InRange(states, 0, patterns * 6);
                    if (exact is not null)
                    {
                        exactCount++;
                        Assert.NotNull(near);
                        Assert.Equal(exact.Data.ToArray(), near!.Data.ToArray());
                    }
                    if (near is not PK4 pk)
                        continue;
                    nearestCount++;
                    var menu = CustomTools.GetHistoricalAttributeCandidate(source, source.IsShiny, nature,
                        source.Gender, CustomTools.HistoricalAttributeMode.NearestSingleIV);
                    Assert.NotNull(menu);
                    Assert.Equal(pk.Data.ToArray(), menu!.Data.ToArray());
                    Assert.Equal(source.MetLevel, pk.MetLevel);
                    Assert.Equal(source.CurrentLevel, pk.CurrentLevel);
                    Assert.Equal(source.ID32, pk.ID32);
                    Assert.Equal(source.OriginalTrainerName, pk.OriginalTrainerName);
                    Assert.Equal(source.Gender, pk.Gender);
                    Assert.Equal(source.Ability, pk.Ability);
                    Assert.Equal(source.IsShiny, pk.IsShiny);
                    Assert.Equal(nature, pk.Nature);
                    int distance = 0;
                    for (int stat = 0; stat < 6; stat++)
                    {
                        int a = (int)((source.IV32 >> (stat * 5)) & 31);
                        int b = (int)((pk.IV32 >> (stat * 5)) & 31);
                        if (a == 0)
                            Assert.Equal(0, b);
                        distance += Math.Abs(a - b);
                    }
                    Assert.Equal(exact is null ? 1 : 0, distance);
                    var final = new LegalityAnalysis(pk);
                    Assert.True(final.Valid, final.Report());
                    Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
                }
                Assert.Equal(before, source.Data.ToArray());
            }
            Assert.Equal(4, tested);
        }
        Assert.Equal(288, total);
        Assert.True(nearestCount > 0);
        output.WriteLine($"CT-015G fishing version={version} exact={exactCount} nearest={nearestCount} total={total}");
    }

    [Theory]
    [InlineData(GameVersion.B)]
    [InlineData(GameVersion.W)]
    [InlineData(GameVersion.B2)]
    [InlineData(GameVersion.W2)]
    public void NativeGen5OrdinaryPIDJointAttributes(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        var enc = EncounterMovesetGenerator.GenerateEncounters(
            new PK5 { Species = 504, Version = version, CurrentLevel = 100 },
            trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot5>()
            .First(e => e.Species == 504 && !e.IsHiddenGrotto);
        int count = 0;
        for (int i = 0; i < 4; i++)
        {
            var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
            var original = new LegalityAnalysis(source);
            Assert.True(original.Valid, original.Report());
            var before = source.Data.ToArray();
            var nature = (Nature)(((int)source.Nature + 1) % 25);
            byte gender = (byte)(source.Gender == 0 ? 1 : 0);
            foreach (bool shiny in new[] { false, true })
            {
                var result = CustomTools.GetHistoricalAttributeCandidate(source, shiny, nature, gender);
                Assert.NotNull(result);
                Assert.Equal(shiny, result!.IsShiny);
                Assert.Equal(nature, result.Nature);
                Assert.Equal(gender, result.Gender);
                Assert.Equal(source.Ability, result.Ability);
                Assert.Equal(source.AbilityNumber, result.AbilityNumber);
                Assert.Equal(source.ID32, result.ID32);
                Assert.Equal(source.IV32, ((PK5)result).IV32);
                Assert.Equal(0u, MonochromeRNG.GetBitXor(result, result.PID));
                var final = new LegalityAnalysis(result);
                Assert.True(final.Valid, final.Report());
                Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
                var inverse = CustomTools.GetShinyCandidate(result, !shiny);
                Assert.NotNull(inverse);
                Assert.Equal(!shiny, inverse!.IsShiny);
                Assert.Equal(result.Nature, inverse.Nature);
                Assert.Equal(result.Gender, inverse.Gender);
                Assert.Equal(source.IV32, ((PK5)inverse).IV32);
                Assert.True(new LegalityAnalysis(inverse).Valid);
                count++;
            }
            Assert.Equal(before, source.Data.ToArray());
        }
        output.WriteLine($"CT-016A native Gen5 version={version} jointCases={count}");
    }

    [Theory]
    [InlineData(GameVersion.B2)]
    [InlineData(GameVersion.W2)]
    public void NativeGen5GrottoNaturePreservesHiddenAbilityAndLockedShiny(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        int count = 0;
        foreach (ushort sid in new ushort[] { 0, 1 })
        {
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = sid, Language = 2 };
            var slots = new ushort[] { 510, 507, 572, 590, 42 }
                .SelectMany(species => EncounterMovesetGenerator.GenerateEncounters(
                    new PK5 { Species = species, Version = version, CurrentLevel = 100 },
                    trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot5>())
                .Where(e => e.IsHiddenGrotto && e.Form == 0 && e.Version == version)
                .GroupBy(e => e.Species).Select(g => g.First()).Take(2).ToArray();
            Assert.Equal(2, slots.Length);
            foreach (var enc in slots)
            {
                var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                var original = new LegalityAnalysis(source);
                Assert.True(original.Valid, original.Report());
                Assert.True(Assert.IsType<EncounterSlot5>(original.EncounterOriginal).IsHiddenGrotto);
                Assert.Equal(4, source.AbilityNumber);
                Assert.False(source.IsShiny);
                Assert.Equal(0u, MonochromeRNG.GetBitXor(source, source.PID));
                var before = source.Data.ToArray();
                for (int n = 0; n < 25; n++)
                {
                    var nature = (Nature)n;
                    var result = CustomTools.GetHistoricalAttributeCandidate(source, false, nature, source.Gender);
                    if (nature == source.Nature)
                    {
                        Assert.Null(result);
                        continue;
                    }
                    Assert.NotNull(result);
                    Assert.Equal(nature, result!.Nature);
                    Assert.Equal(source.PID, result.PID);
                    Assert.Equal(source.ID32, result.ID32);
                    Assert.Equal(source.IV32, ((PK5)result).IV32);
                    Assert.Equal(source.Ability, result.Ability);
                    Assert.Equal(4, result.AbilityNumber);
                    Assert.Equal(source.Gender, result.Gender);
                    Assert.False(result.IsShiny);
                    var final = new LegalityAnalysis(result);
                    Assert.True(final.Valid, final.Report());
                    Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
                    count++;
                }
                Assert.Null(CustomTools.GetShinyCandidate(source, true));
                Assert.Null(CustomTools.GetNativeGen5AttributeCandidate(source, false, source.Nature, source.Gender == 0 ? 1 : 0));
                Assert.Null(CustomTools.GetAbilityCandidate(source, 0));
                Assert.Null(CustomTools.GetAbilityCandidate(source, 1));
                Assert.Equal(before, source.Data.ToArray());
            }
        }
        Assert.Equal(96, count);
        output.WriteLine($"CT-016C native grotto version={version} natureCases={count} shiny/gender/normalAbilityRejected=True");
    }

    [Theory]
    [InlineData(GameVersion.B)]
    [InlineData(GameVersion.W)]
    [InlineData(GameVersion.B2)]
    [InlineData(GameVersion.W2)]
    public void NativeGen5AbilitySwitchRetainsShinyAndIVs(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        int count = 0;
        foreach (ushort sid in new ushort[] { 0, 1, 0x8000, 0x8001 })
        {
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = sid, Language = 2 };
            var enc = EncounterMovesetGenerator.GenerateEncounters(
                new PK5 { Species = 504, Version = version, CurrentLevel = 100 },
                trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot5>()
                .First(e => e.Species == 504 && !e.IsHiddenGrotto);
            var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
            var original = new LegalityAnalysis(source);
            Assert.True(original.Valid, original.Report());
            var before = source.Data.ToArray();
            for (int ability = 0; ability < 2; ability++)
            foreach (bool shiny in new[] { false, true })
            {
                var target = source.IsShiny == shiny && source.AbilityNumber == 1 << ability
                    ? source.Clone()
                    : CustomTools.GetNativeGen5AttributeCandidate(source, shiny, source.Nature, source.Gender, ability);
                Assert.NotNull(target);
                int opposite = 1 - ability;
                var changed = CustomTools.GetAbilityCandidate(target!, opposite);
                Assert.NotNull(changed);
                Assert.Equal(1 << opposite, changed!.AbilityNumber);
                Assert.Equal(source.PersonalInfo.GetAbilityAtIndex(opposite), changed.Ability);
                Assert.Equal(shiny, changed.IsShiny);
                Assert.Equal(source.Nature, changed.Nature);
                Assert.Equal(source.Gender, changed.Gender);
                Assert.Equal(source.ID32, changed.ID32);
                Assert.Equal(source.IV32, ((PK5)changed).IV32);
                Assert.Equal(0u, MonochromeRNG.GetBitXor(changed, changed.PID));
                var final = new LegalityAnalysis(changed);
                Assert.True(final.Valid, final.Report());
                Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
                Assert.Null(CustomTools.GetAbilityCandidate(changed, 2));
                count++;
            }
            Assert.Equal(before, source.Data.ToArray());
        }
        output.WriteLine($"CT-016B native Gen5 version={version} abilityCases={count}");
    }

    private void AssertGen4NearestIV(PKM source)
    {
        var before = source.Data.ToArray();
        var original = new LegalityAnalysis(source);
        var target = (Nature)(((int)source.Nature + 1) % 25);
        var exact = APILegality.TryChangeNativeGen4WildAttributesClosest(source, source.IsShiny,
            target, source.Gender, 0, out int exactPatterns, out _);
        Assert.Equal(1, exactPatterns);
        var nearest = APILegality.TryChangeNativeGen4WildAttributesClosest(source, source.IsShiny,
            target, source.Gender, 1, out int patterns, out int searched);
        Assert.InRange(patterns, 1, 13);
        Assert.InRange(searched, 0, patterns * 6);
        if (exact is not null)
        {
            Assert.NotNull(nearest);
            Assert.Equal(exact.Data.ToArray(), nearest!.Data.ToArray());
        }
        if (nearest is PK4 pk)
        {
            uint old = ((PK4)source).IV32;
            uint actual = pk.IV32;
            int distance = 0;
            for (int stat = 0; stat < 6; stat++)
            {
                int oldIV = (int)((old >> (5 * stat)) & 31);
                int newIV = (int)((actual >> (5 * stat)) & 31);
                if (oldIV == 0)
                    Assert.Equal(0, newIV);
                distance += Math.Abs(oldIV - newIV);
            }
            Assert.Equal(exact is null ? 1 : 0, distance);
            Assert.Equal(old & 0xC0000000u, actual & 0xC0000000u);
            Assert.Equal(source.ID32, pk.ID32);
            Assert.Equal(source.MetLevel, pk.MetLevel);
            Assert.Equal(source.CurrentLevel, pk.CurrentLevel);
            Assert.Equal(target, pk.Nature);
            Assert.Equal(source.IsShiny, pk.IsShiny);
            Assert.Equal(source.Gender, pk.Gender);
            Assert.Equal(source.Ability, pk.Ability);
            var final = new LegalityAnalysis(pk);
            Assert.True(final.Valid, final.Report());
            Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
        }
        Assert.Equal(before, source.Data.ToArray());
        output.WriteLine($"CT-015B native Gen4 version={source.Version} exact={exact is not null} nearest={nearest is not null} patterns={patterns} states={searched}");
    }

    private readonly record struct FishingOracleLevel(byte LevelMin, byte LevelMax) : ILevelRange;

    [Theory]
    [InlineData(GameVersion.D)]
    [InlineData(GameVersion.P)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.SS)]
    public void NativeFishingFullShinyDomainMatchesIndependentOracle(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 30;
        bool hgss = version is GameVersion.HG or GameVersion.SS;
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        foreach (var rod in new[] { SlotType4.Old_Rod, SlotType4.Good_Rod, SlotType4.Super_Rod })
        {
            var enc = new ushort[] { 129, 120 }
                .SelectMany(species => EncounterMovesetGenerator.GenerateEncounters(
                    new PK4 { Species = species, Version = version, CurrentLevel = 100 },
                    trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>())
                .First(e => e.Version == version && e.Type == rod && APILegality.IsVerifiedGen4FishingSlot(e));
            var pi = PersonalTable.HGSS[enc.Species];
            PKM? fixture = null;
            for (uint i = 0; i < 64 && fixture is null; i++)
            {
                var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + enc.Species);
                if (hgss)
                    enc.SetRandomK(source, pi, EncounterCriteria.Unrestricted, seed);
                else
                    enc.SetRandomJ(source, pi, EncounterCriteria.Unrestricted, seed);
                source.ResetPartyStats();
                source.RefreshChecksum();
                var analysis = new LegalityAnalysis(source);
                if (analysis.Valid && Equals(analysis.EncounterOriginal, enc) && !source.IsShiny)
                    fixture = source;
            }
            Assert.NotNull(fixture);
            AssertWildShinyOptimum(fixture!, PIDType.Method_1, $"CT-015H {version}/{rod}");
        }
    }

    [Theory]
    [InlineData(GameVersion.D)]
    [InlineData(GameVersion.P)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.SS)]
    public void NativeSurfFullShinyDomainMatchesIndependentOracle(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 30;
        bool hgss = version is GameVersion.HG or GameVersion.SS;
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        var enc = EncounterMovesetGenerator.GenerateEncounters(
                new PK4 { Species = 72, Version = version, CurrentLevel = 100 },
                trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>()
            .First(e => e.Version == version && APILegality.IsVerifiedGen4SurfSlot(e));
        var pi = PersonalTable.HGSS[enc.Species];
        var levels = new HashSet<byte>();
        for (uint i = 0; i < 64 && levels.Count < 2; i++)
        {
            var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
            uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + enc.Species);
            if (hgss)
                enc.SetRandomK(source, pi, EncounterCriteria.Unrestricted, seed);
            else
                enc.SetRandomJ(source, pi, EncounterCriteria.Unrestricted, seed);
            source.ResetPartyStats();
            source.RefreshChecksum();
            var analysis = new LegalityAnalysis(source);
            if (!analysis.Valid || !Equals(analysis.EncounterOriginal, enc) || source.IsShiny ||
                !levels.Add(source.MetLevel))
                continue;
            AssertWildShinyOptimum(source, PIDType.Method_1, $"CT-015I {version}/Surf/{source.MetLevel}");
        }
        Assert.Equal(2, levels.Count);
    }

    [Theory]
    [InlineData(GameVersion.D)]
    [InlineData(GameVersion.P)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.SS)]
    public void ExpandedGen4WaterAttributesMatchFullShinyOracle(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 30;
        bool hgss = version is GameVersion.HG or GameVersion.SS;
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        var slots = new ushort[] { 60, 129, 118, 90 }
            .SelectMany(species => EncounterMovesetGenerator.GenerateEncounters(
                new PK4 { Species = species, Version = version, CurrentLevel = 100 },
                trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>())
            .Where(e => e.Version == version && APILegality.IsAuditedGen4WaterAttributeSlot(e))
            .GroupBy(e => (e.Species, e.Type, e.Location, e.SlotNumber, e.LevelMin, e.LevelMax))
            .Select(g => g.First()).ToArray();
        Assert.Equal(8, slots.Length);
        foreach (var type in new[] { SlotType4.Surf, SlotType4.Old_Rod, SlotType4.Good_Rod, SlotType4.Super_Rod })
            Assert.Equal(2, slots.Count(e => e.Type == type));
        foreach (var enc in slots)
        {
            var pi = PersonalTable.HGSS[enc.Species];
            PKM? fixture = null;
            for (uint i = 0; i < 64 && fixture is null; i++)
            {
                var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + enc.Species);
                if (hgss)
                    enc.SetRandomK(source, pi, EncounterCriteria.Unrestricted, seed);
                else
                    enc.SetRandomJ(source, pi, EncounterCriteria.Unrestricted, seed);
                source.ResetPartyStats();
                source.RefreshChecksum();
                var analysis = new LegalityAnalysis(source);
                if (analysis.Valid && Equals(analysis.EncounterOriginal, enc) && !source.IsShiny &&
                    MethodFinder.Analyze(source).Type == PIDType.Method_1)
                    fixture = source;
            }
            Assert.NotNull(fixture);
            AssertWildShinyOptimum(fixture!, PIDType.Method_1,
                $"CT-015J2 {version}/{enc.Type}/{enc.Species}/{enc.Location}/{enc.SlotNumber}");
        }
    }

    // CT-015K5: exercise every ordinary water species/type/version
    // group, with an independent full-domain scoring oracle. Do not
    // assume every attribute request has a valid solution.
    [Theory]
    [InlineData(GameVersion.D)]
    [InlineData(GameVersion.P)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.SS)]
    public void Gen4OrdinaryWaterStructuralEligibilityFullShinyAudit(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 30;
        bool hgss = version is GameVersion.HG or GameVersion.SS;
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        var all = new HashSet<EncounterSlot4>();
        for (ushort species = 1; species <= 493; species++)
        {
            var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
            foreach (var enc in EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
                         .OfType<EncounterSlot4>())
                if (enc.Version == version && enc.Species == species && enc.Form == 0)
                    all.Add(enc);
        }
        var water = all.Where(e => e.Type is SlotType4.Surf or SlotType4.Old_Rod or SlotType4.Good_Rod or SlotType4.Super_Rod).ToArray();
        // Retain the original CT-015K5 cohort; fixed-level Surf is tested separately.
        var eligible = water.Where(e => APILegality.IsOrdinaryGen4WaterAttributeSlot(e) &&
            (e.Type != SlotType4.Surf || e.LevelMin < e.LevelMax)).ToArray();
        Assert.All(eligible, e =>
        {
            Assert.Equal(Ball.None, e.FixedBall);
            Assert.False(e.IsRerollMinimum31);
            Assert.False(e.Parent.IsCoronetFeebasArea);
            Assert.True(hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e));
            Assert.Equal(e.Type != SlotType4.Surf, hgss ? MethodK.IsEncounterCheckApplicable(e.Type) : MethodJ.IsEncounterCheckApplicable(e.Type));
            if (e.Type == SlotType4.Surf)
                Assert.True(e.LevelMin < e.LevelMax);
        });
        foreach (var type in new[] { SlotType4.Surf, SlotType4.Old_Rod, SlotType4.Good_Rod, SlotType4.Super_Rod })
        {
            int tested = 0, newlyEligible = 0;
            var groups = eligible.Where(e => e.Type == type).GroupBy(e => e.Species).OrderBy(g => g.Key).ToArray();
            Assert.NotEmpty(groups);
            foreach (var group in groups)
            {
                PK4? fixture = null;
                EncounterSlot4? selected = null;
                foreach (var enc in group.OrderBy(e => APILegality.IsVerifiedGen4SurfSlot(e) ||
                    APILegality.IsVerifiedGen4FishingSlot(e) || APILegality.IsAuditedGen4WaterAttributeSlot(e))
                    .ThenBy(e => e.Location).ThenBy(e => e.SlotNumber).Take(8))
                {
                    var pi = PersonalTable.HGSS[enc.Species];
                    for (uint i = 0; i < 16 && fixture is null; i++)
                    {
                        var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                        uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + enc.Species);
                        if (hgss)
                            enc.SetRandomK(source, pi, EncounterCriteria.Unrestricted, seed);
                        else
                            enc.SetRandomJ(source, pi, EncounterCriteria.Unrestricted, seed);
                        source.ResetPartyStats();
                        source.RefreshChecksum();
                        var original = new LegalityAnalysis(source);
                        if (original.Valid && Equals(original.EncounterOriginal, enc) && !source.IsShiny &&
                            MethodFinder.Analyze(source).Type == PIDType.Method_1)
                        {
                            fixture = source;
                            selected = enc;
                        }
                    }
                    if (fixture is not null)
                        break;
                }
                Assert.NotNull(fixture);
                Assert.NotNull(selected);
                if (!APILegality.IsVerifiedGen4SurfSlot(selected!) && !APILegality.IsVerifiedGen4FishingSlot(selected!) &&
                    !APILegality.IsAuditedGen4WaterAttributeSlot(selected!))
                    newlyEligible++;
                AssertWildShinyOptimum(fixture!, PIDType.Method_1, $"CT-015K5 {version}/{type}/{group.Key}");
                tested++;
            }
            Assert.Equal(groups.Length, tested);
            output.WriteLine($"CT-015K5 coverage version={version} type={type} eligibleSlots={eligible.Count(e => e.Type == type)} groups={groups.Length} tested={tested} newlyEligible={newlyEligible}");
        }
        output.WriteLine($"CT-015K5 inventory version={version} allWater={water.Length} eligible={eligible.Length} excluded={water.Length - eligible.Length}");
    }

    [Theory]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.SS)]
    public void Gen4FixedLevelSurfNativeAttributeAudit(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 30;
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        var slots = new HashSet<EncounterSlot4>();
        for (ushort species = 1; species <= 493; species++)
        {
            var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
            foreach (var enc in EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
                         .OfType<EncounterSlot4>())
                if (enc.Version == version && enc.Species == species && enc.Type == SlotType4.Surf &&
                    enc.Form == 0 && enc.LevelMin == enc.LevelMax && enc.FixedBall == Ball.None &&
                    !enc.IsRerollMinimum31 && PersonalTable.HGSS[species].FormCount == 1 &&
                    !enc.Parent.IsCoronetFeebasArea && MethodK.IsLevelRand(enc) &&
                    !MethodK.IsEncounterCheckApplicable(enc.Type))
                    slots.Add(enc);
        }
        Assert.NotEmpty(slots);
        int verified = 0, noFixture = 0, fullGroups = 0, maxStates = 0;
        foreach (var group in slots.GroupBy(e => e.Species).OrderBy(g => g.Key))
        {
            PK4? groupFixture = null;
            foreach (var enc in group.OrderBy(e => e.Location).ThenBy(e => e.SlotNumber))
            {
                Assert.True(APILegality.IsOrdinaryGen4WaterAttributeSlot(enc));
                var pi = PersonalTable.HGSS[enc.Species];
                PK4? fixture = null;
                for (uint i = 0; i < 32 && fixture is null; i++)
                {
                    var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                    uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + enc.Species);
                    enc.SetRandomK(source, pi, EncounterCriteria.Unrestricted, seed);
                    source.ResetPartyStats();
                    source.RefreshChecksum();
                    var original = new LegalityAnalysis(source);
                    if (original.Valid && Equals(original.EncounterOriginal, enc) && !source.IsShiny &&
                        MethodFinder.Analyze(source).Type == PIDType.Method_1)
                        fixture = source;
                }
                if (fixture is null)
                {
                    noFixture++;
                    output.WriteLine($"CT-015K7 missingFixture version={version} species={enc.Species} location={enc.Location} slot={enc.SlotNumber} level={enc.LevelMin}");
                    continue;
                }
                byte level = fixture.MetLevel;
                Assert.Equal(enc.LevelMin, level);
                var before = fixture.Data.ToArray();
                var request = EncounterCriteria.Unrestricted with
                {
                    Shiny = Shiny.Never, Nature = fixture.Nature, Gender = (Gender)fixture.Gender,
                    Ability = (fixture.PID & 1) == 0 ? AbilityPermission.OnlyFirst : AbilityPermission.OnlySecond,
                    LevelMin = level, LevelMax = level, Mutations = 0,
                    IV_HP = (sbyte)fixture.IV_HP, IV_ATK = (sbyte)fixture.IV_ATK, IV_DEF = (sbyte)fixture.IV_DEF,
                    IV_SPE = (sbyte)fixture.IV_SPE, IV_SPA = (sbyte)fixture.IV_SPA, IV_SPD = (sbyte)fixture.IV_SPD,
                };
                var result = APILegality.TryGenerateGen4SurfMethodJKExact(enc, trainer, request, level, out int states, fixture);
                Assert.NotNull(result);
                Assert.InRange(states, 1, 6);
                maxStates = Math.Max(maxStates, states);
                Assert.Equal(fixture.IV32, result!.IV32);
                Assert.Equal(fixture.ID32, result.ID32);
                Assert.Equal(fixture.MetLevel, result.MetLevel);
                Assert.Equal(fixture.CurrentLevel, result.CurrentLevel);
                Assert.Equal(fixture.Nature, result.Nature);
                Assert.Equal(fixture.Gender, result.Gender);
                Assert.Equal(fixture.Ability, result.Ability);
                Assert.Equal(fixture.IsShiny, result.IsShiny);
                var final = new LegalityAnalysis(result);
                Assert.True(final.Valid, final.Report());
                Assert.Equal(enc, final.EncounterOriginal);
                Assert.Null(APILegality.TryGenerateGen4SurfMethodJKExact(enc, trainer, request,
                    (byte)(level + 1), out int rejected, fixture));
                Assert.Equal(0, rejected);
                Assert.Equal(before, fixture.Data.ToArray());
                groupFixture ??= fixture;
                verified++;
            }
            Assert.NotNull(groupFixture);
            AssertWildShinyOptimum(groupFixture!, PIDType.Method_1, $"CT-015K7 {version}/Surf/{group.Key}");
            fullGroups++;
        }
        Assert.Equal(slots.Count, verified + noFixture);
        Assert.Equal(slots.Select(e => e.Species).Distinct().Count(), fullGroups);
        output.WriteLine($"CT-015K7 coverage version={version} slots={slots.Count} verified={verified} noFixture={noFixture} fullGroups={fullGroups} maxStates={maxStates}");
    }

    [Theory]
    [InlineData(GameVersion.D, 94, 93)]
    [InlineData(GameVersion.P, 94, 93)]
    [InlineData(GameVersion.D, 130, 129)]
    [InlineData(GameVersion.P, 130, 129)]
    [InlineData(GameVersion.Pt, 130, 129)]
    [InlineData(GameVersion.HG, 130, 129)]
    [InlineData(GameVersion.SS, 130, 129)]
    public void Gen4EvolvedNativeHistoricalAttributesPreserveOriginalEncounter(GameVersion version, int currentSpecies, int caughtSpecies)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 30;
        bool hgss = version is GameVersion.HG or GameVersion.SS;
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        // CT-015K4 established that the D/P Gengar native slot converts
        // to a valid PK4 whose actual legality match is Haunter. Reproduce
        // that audited fixture rather than synthesizing a trade evolution
        // from a Haunter template (whose encounter metadata may differ).
        ushort fixtureSpecies = (ushort)(caughtSpecies == 93 ? currentSpecies : caughtSpecies);
        var slots = EncounterMovesetGenerator.GenerateEncounters(
                new PK4 { Species = fixtureSpecies, Version = version, CurrentLevel = 100 },
                trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>()
            .Where(e => e.Version == version && e.Species == fixtureSpecies && e.Form == 0 &&
                (caughtSpecies == 93 ? e.Type == SlotType4.Grass && e.Location == 70 :
                    e.Type == SlotType4.Old_Rod && APILegality.IsVerifiedGen4FishingSlot(e)))
            .ToArray();
        Assert.NotEmpty(slots);
        PK4? fixture = null;
        foreach (var enc in slots)
        {
            var pi = PersonalTable.HGSS[enc.Species];
            for (uint i = 0; i < 64 && fixture is null; i++)
            {
                var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + enc.Species);
                if (hgss)
                    enc.SetRandomK(source, pi, EncounterCriteria.Unrestricted, seed);
                else
                    enc.SetRandomJ(source, pi, EncounterCriteria.Unrestricted, seed);
                if (caughtSpecies != 93)
                {
                    source.Species = (ushort)currentSpecies;
                    source.CurrentLevel = 50;
                    source.RefreshAbility((int)(source.PID & 1));
                    source.Nickname = "ALMUT";
                    source.IsNicknamed = true;
                }
                source.ResetPartyStats();
                source.RefreshChecksum();
                var original = new LegalityAnalysis(source);
                if (original.Valid && original.EncounterOriginal is EncounterSlot4 matched &&
                    matched.Species == caughtSpecies && matched.Type == enc.Type &&
                    (caughtSpecies == 93
                        ? matched.Location == enc.Location && matched.SlotNumber == enc.SlotNumber &&
                          matched.LevelMin == enc.LevelMin && matched.LevelMax == enc.LevelMax
                        : Equals(matched, enc)) &&
                    !source.IsShiny && MethodFinder.Analyze(source).Type == PIDType.Method_1)
                    fixture = source;
            }
            if (fixture is not null)
                break;
        }
        Assert.NotNull(fixture);
        var pk = fixture!;
        var before = pk.Data.ToArray();
        var encounter = Assert.IsType<EncounterSlot4>(new LegalityAnalysis(pk).EncounterOriginal);
        Assert.Equal((ushort)caughtSpecies, encounter.Species);
        Assert.True(APILegality.IsNativeGen4HistoricalSpeciesCompatible(pk, encounter));
        int exactCount = 0, nearCount = 0;
        for (int n = 0; n < 25; n++)
        {
            if (n == (int)pk.Nature)
                continue;
            var nature = (Nature)n;
            var exact = CustomTools.GetHistoricalAttributeCandidate(pk, false, nature, pk.Gender);
            var near = CustomTools.GetHistoricalAttributeCandidate(pk, false, nature, pk.Gender, CustomTools.HistoricalAttributeMode.NearestSingleIV);
            if (exact is not null)
            {
                exactCount++;
                Assert.NotNull(near);
                Assert.Equal(pk.IV32, Assert.IsType<PK4>(exact).IV32);
                Assert.Equal(exact.Data.ToArray(), near!.Data.ToArray());
            }
            if (near is not PK4 result)
                continue;
            nearCount++;
            Assert.Equal(pk.Species, result.Species);
            Assert.Equal(pk.Form, result.Form);
            Assert.Equal(pk.Ability, result.Ability);
            Assert.Equal(pk.AbilityNumber, result.AbilityNumber);
            Assert.Equal(pk.Gender, result.Gender);
            Assert.Equal(pk.ID32, result.ID32);
            Assert.Equal(pk.MetLevel, result.MetLevel);
            Assert.Equal(pk.CurrentLevel, result.CurrentLevel);
            Assert.Equal(nature, result.Nature);
            Assert.False(result.IsShiny);
            var la = new LegalityAnalysis(result);
            Assert.True(la.Valid, la.Report());
            Assert.Equal(encounter, la.EncounterOriginal);
        }
        AssertWildShinyOptimum(pk, PIDType.Method_1, $"CT-015K8 {version}/{caughtSpecies}->{currentSpecies}");
        Assert.Equal(before, pk.Data.ToArray());
        output.WriteLine($"CT-015K8 evolved version={version} caught={caughtSpecies} current={currentSpecies} requests=24 exact={exactCount} nearest={nearCount}");
    }

    [Theory]
    [InlineData(GameVersion.D, 298, 183)]
    [InlineData(GameVersion.P, 298, 183)]
    [InlineData(GameVersion.Pt, 298, 183)]
    [InlineData(GameVersion.D, 298, 184)]
    [InlineData(GameVersion.P, 298, 184)]
    [InlineData(GameVersion.Pt, 298, 184)]
    [InlineData(GameVersion.D, 361, 478)]
    [InlineData(GameVersion.P, 361, 478)]
    [InlineData(GameVersion.Pt, 361, 478)]
    [InlineData(GameVersion.D, 280, 475)]
    [InlineData(GameVersion.P, 280, 475)]
    [InlineData(GameVersion.Pt, 280, 475)]
    [InlineData(GameVersion.HG, 280, 475)]
    [InlineData(GameVersion.SS, 280, 475)]
    [InlineData(GameVersion.D, 281, 475)]
    [InlineData(GameVersion.P, 281, 475)]
    [InlineData(GameVersion.Pt, 281, 475)]
    public void Gen4DifferentRatioEvolvedHistoricalAttributesAudit(GameVersion version, int caught, int current)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 30;
        bool hgss = version is GameVersion.HG or GameVersion.SS;
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        var caughtInfo = PersonalTable.HGSS[caught];
        var currentInfo = PersonalTable.HGSS[current];
        var slots = EncounterMovesetGenerator.GenerateEncounters(
                new PK4 { Species = (ushort)caught, Version = version, CurrentLevel = 100 },
                trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>()
            .Where(e => e.Version == version && e.Species == caught && e.Form == 0 &&
                e.FixedBall == Ball.None && !e.IsRerollMinimum31 && !e.Parent.IsCoronetFeebasArea &&
                (e.Type == SlotType4.Grass && e.LevelMin == e.LevelMax &&
                    !(hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e)) ||
                 APILegality.IsOrdinaryGen4WaterAttributeSlot(e)))
            .OrderBy(e => e.Location).ThenBy(e => e.SlotNumber).ToArray();
        Assert.NotEmpty(slots);
        PK4? fixture = null;
        foreach (var enc in slots.Take(8))
        {
            for (uint i = 0; i < 64 && fixture is null; i++)
            {
                var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + (uint)caught);
                if (hgss)
                    enc.SetRandomK(source, caughtInfo, EncounterCriteria.Unrestricted, seed);
                else
                    enc.SetRandomJ(source, caughtInfo, EncounterCriteria.Unrestricted, seed);
                source.ResetPartyStats();
                source.RefreshChecksum();
                var original = new LegalityAnalysis(source);
                if (!original.Valid || !Equals(original.EncounterOriginal, enc) || source.IsShiny ||
                    MethodFinder.Analyze(source).Type != PIDType.Method_1 ||
                    current == 478 && source.Gender != 1 || current == 475 && source.Gender != 0)
                    continue;
                var evolved = (PK4)source.Clone();
                evolved.Species = (ushort)current;
                evolved.CurrentLevel = 100;
                evolved.Gender = EntityGender.GetFromPIDAndRatio(source.PID, currentInfo.Gender);
                evolved.RefreshAbility((int)(source.PID & 1));
                evolved.Nickname = "ALMUT";
                evolved.IsNicknamed = true;
                evolved.ResetPartyStats();
                evolved.RefreshChecksum();
                var final = new LegalityAnalysis(evolved);
                if (final.Valid && Equals(final.EncounterOriginal, enc))
                    fixture = evolved;
            }
            if (fixture is not null)
                break;
        }
        Assert.NotNull(fixture);
        var pk = fixture!;
        var before = pk.Data.ToArray();
        var encounter = Assert.IsType<EncounterSlot4>(new LegalityAnalysis(pk).EncounterOriginal);
        Assert.True(APILegality.IsNativeGen4HistoricalSpeciesCompatible(pk, encounter));
        byte caughtGender = EntityGender.GetFromPIDAndRatio(pk.PID, caughtInfo.Gender);
        int exactCount = 0, nearCount = 0;
        for (int n = 0; n < 25; n++)
        {
            if (n == (int)pk.Nature)
                continue;
            var nature = (Nature)n;
            var exact = CustomTools.GetHistoricalAttributeCandidate(pk, false, nature, pk.Gender);
            var near = CustomTools.GetHistoricalAttributeCandidate(pk, false, nature, pk.Gender, CustomTools.HistoricalAttributeMode.NearestSingleIV);
            if (exact is not null)
            {
                exactCount++;
                Assert.NotNull(near);
                Assert.Equal(pk.IV32, Assert.IsType<PK4>(exact).IV32);
                Assert.Equal(exact.Data.ToArray(), near!.Data.ToArray());
            }
            if (near is not PK4 result)
                continue;
            nearCount++;
            Assert.Equal(caughtGender, EntityGender.GetFromPIDAndRatio(result.PID, caughtInfo.Gender));
            Assert.Equal(pk.Gender, result.Gender);
            Assert.Equal(pk.Species, result.Species);
            Assert.Equal(pk.Ability, result.Ability);
            Assert.Equal(pk.AbilityNumber, result.AbilityNumber);
            Assert.Equal(pk.ID32, result.ID32);
            Assert.Equal(pk.MetLevel, result.MetLevel);
            Assert.Equal(pk.CurrentLevel, result.CurrentLevel);
            Assert.Equal(nature, result.Nature);
            Assert.False(result.IsShiny);
            var la = new LegalityAnalysis(result);
            Assert.True(la.Valid, la.Report());
            Assert.Equal(encounter, la.EncounterOriginal);
        }
        AssertWildShinyOptimum(pk, PIDType.Method_1, $"CT-015K12 {version}/{caught}->{current}");
        Assert.Equal(before, pk.Data.ToArray());
        output.WriteLine($"CT-015K12 evolved version={version} caught={caught} current={current} caughtGender={caughtGender} currentGender={pk.Gender} exact={exactCount} nearest={nearCount}");
    }

    // CT-015K10/K16: inventory candidate native wild evolution relationships
    // from the encounter generator, not numeric species adjacency. This is
    // a base-form discovery audit, not proof that every pair is legal.
    [Theory]
    [InlineData(GameVersion.D)]
    [InlineData(GameVersion.P)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.SS)]
    public void Gen4EvolutionAbilitySlotCoverageAudit(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 30;
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        bool hgss = version is GameVersion.HG or GameVersion.SS;
        var pairs = new HashSet<(int Caught, int Form, int Current, bool Ordinary)>();
        var ordinarySlots = new Dictionary<(int Caught, int Form, int Current), HashSet<EncounterSlot4>>();
        var slots = new (int First, int Second, int FirstNumber, int SecondNumber)[494];
        for (ushort species = 1; species <= 493; species++)
        {
            var probe = new PK4 { Species = species, Version = version, PID = 0 };
            probe.RefreshAbility(0);
            int first = probe.Ability, firstNumber = probe.AbilityNumber;
            probe.PID = 1;
            probe.RefreshAbility(1);
            slots[species] = (first, probe.Ability, firstNumber, probe.AbilityNumber);
            // A default male probe omits female-only evolution branches.
            // Probe each PID-derived gender admitted by the current base form.
            var ratio = PersonalTable.HGSS[species].Gender;
            byte lowGender = EntityGender.GetFromPIDAndRatio(0u, ratio);
            byte highGender = EntityGender.GetFromPIDAndRatio(255u, ratio);
            foreach (uint representativePID in lowGender == highGender ? new uint[] { 0u } : new uint[] { 0u, 255u })
            {
                var target = new PK4 { Species = species, Version = version, CurrentLevel = 100,
                    PID = representativePID, Gender = EntityGender.GetFromPIDAndRatio(representativePID, ratio) };
                foreach (var enc in EncounterMovesetGenerator.GenerateEncounters(
                    target, trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>())
                {
                    if (enc.Version != version || enc.Species == species)
                        continue;
                    bool ordinary = enc.FixedBall == Ball.None && !enc.IsRerollMinimum31 &&
                        !enc.Parent.IsCoronetFeebasArea &&
                        (enc.Type == SlotType4.Grass && enc.LevelMin == enc.LevelMax &&
                            !(hgss ? MethodK.IsLevelRand(enc) : MethodJ.IsLevelRand(enc)) ||
                         APILegality.IsOrdinaryGen4WaterAttributeSlot(enc));
                    pairs.Add((enc.Species, enc.Form, species, ordinary));
                    if (ordinary)
                    {
                        var key = ((int)enc.Species, (int)enc.Form, (int)species);
                        if (!ordinarySlots.TryGetValue(key, out var choices))
                            ordinarySlots.Add(key, choices = new HashSet<EncounterSlot4>());
                        choices.Add(enc);
                    }
                }
            }
        }

        Assert.NotEmpty(pairs);
        // The K12 native witnesses independently establish this female-only
        // pair in D/P/Pt, so it must be visible in the candidate inventory.
        if (!hgss)
            Assert.Contains(pairs, p => p.Caught == 361 && p.Current == 478 && p.Ordinary);
        int singleToDual = 0, dualToSingle = 0, changedSlots = 0, differentRatio = 0, formDependent = 0;
        var grouped = pairs.GroupBy(p => (p.Caught, p.Form, p.Current))
            .OrderBy(g => g.Key.Caught).ThenBy(g => g.Key.Form).ThenBy(g => g.Key.Current);
        int pairCount = 0, ordinaryCount = 0;
        foreach (var group in grouped)
        {
            var (caught, form, current) = group.Key;
            Assert.InRange(caught, 1, 493);
            bool ordinary = group.Any(p => p.Ordinary);
            pairCount++;
            if (ordinary)
                ordinaryCount++;
            var before = slots[caught];
            var after = slots[current];
            var caughtInfo = PersonalTable.HGSS[caught];
            var currentInfo = PersonalTable.HGSS[current];
            bool formRisk = form != 0 || caughtInfo.FormCount != 1 || currentInfo.FormCount != 1;
            if (formRisk)
                formDependent++;
            else
            {
                if (before.First == before.Second && after.First != after.Second) singleToDual++;
                if (before.First != before.Second && after.First == after.Second) dualToSingle++;
                if (before.First != after.First || before.Second != after.Second) changedSlots++;
            }
            if (caughtInfo.Gender != currentInfo.Gender) differentRatio++;
            output.WriteLine($"CT-015K16 candidate version={version} caught={caught}:{form} current={current}:0 ordinary={ordinary} formRisk={formRisk} ability={before.First}/{before.Second}->{after.First}/{after.Second} abilityNumber={before.FirstNumber}/{before.SecondNumber}->{after.FirstNumber}/{after.SecondNumber} genderRatio={caughtInfo.Gender}->{currentInfo.Gender}");
        }
        Assert.InRange(ordinaryCount, 1, pairCount);
        output.WriteLine($"CT-015K10 coverage version={version} currentBaseSpecies=493 candidatePairs={pairCount} ordinaryPairs={ordinaryCount} singleToDual={singleToDual} dualToSingle={dualToSingle} changedSlots={changedSlots} differentRatio={differentRatio} formDependent={formDependent}");

        // CT-015K16F: separately account for every ordinary candidate,
        // without equating bounded witness/solver misses with impossibility.
        Assert.Equal(ordinaryCount, ordinarySlots.Count);
        int formExcluded = 0, noWitness = 0, domainExcluded = 0, noEdit = 0, solved = 0;
        int solvedAtOne = 0, solvedBeyondOne = 0;
        int natureRequests = 0, natureExact = 0, natureNearest = 0, natureMiss = 0, fullyCovered = 0;
        int twoRequests = 0, twoSolved = 0, twoMiss = 0, twoFullyCovered = 0;
        var twoDistanceHistogram = new int[63];
        long twoPatterns = 0, twoStates = 0, twoElapsedTicks = 0;
        int twoMaxPatterns = 0, independentChecks = 0;
        var perNatureRequests = new int[25];
        var perNatureSolved = new int[25];
        foreach (var item in ordinarySlots.OrderBy(p => p.Key.Caught).ThenBy(p => p.Key.Form).ThenBy(p => p.Key.Current))
        {
            var (caught, form, current) = item.Key;
            var caughtInfo = PersonalTable.HGSS[caught];
            var currentInfo = PersonalTable.HGSS[current];
            string status;
            if (form != 0 || caughtInfo.FormCount != 1 || currentInfo.FormCount != 1)
            {
                formExcluded++;
                status = "form-excluded";
            }
            else
            {
                var witness = FindGen4EvolutionCoverageWitness(item.Value, trainer, caught, current, hgss);
                if (witness is null)
                {
                    noWitness++;
                    status = "no-bounded-witness";
                }
                else
                {
                    var enc = Assert.IsType<EncounterSlot4>(new LegalityAnalysis(witness).EncounterOriginal);
                    Assert.Equal((ushort)caught, enc.Species);
                    if (!APILegality.IsNativeGen4HistoricalSpeciesCompatible(witness, enc))
                    {
                        domainExcluded++;
                        status = "domain-excluded";
                    }
                    else
                    {
                        var before = witness.Data.ToArray();
                        var nature = (Nature)(((int)witness.Nature + 1) % 25);
                        var exact = APILegality.TryChangeNativeGen4WildAttributesClosest(witness, witness.IsShiny, nature, witness.Gender, 0, out _, out _);
                        var nearest = APILegality.TryChangeNativeGen4WildAttributesClosest(witness, witness.IsShiny, nature, witness.Gender, 1, out _, out _);
                        bool withinOne = nearest is not null;
                        if (!withinOne)
                            nearest = APILegality.TryChangeNativeGen4WildAttributesClosest(witness, witness.IsShiny, nature, witness.Gender, 31, out _, out _);
                        Assert.Equal(before, witness.Data.ToArray());
                        if (exact is not null)
                        {
                            Assert.NotNull(nearest);
                            Assert.Equal(exact.Data.ToArray(), nearest!.Data.ToArray());
                        }
                        if (nearest is null)
                        {
                            noEdit++;
                            status = "no-bounded-edit";
                        }
                        else
                        {
                            var edited = Assert.IsType<PK4>(nearest);
                            Assert.True(APILegality.IsNativeGen4HistoricalAbilityPreserved(witness, edited));
                            Assert.Equal(witness.ID32, edited.ID32);
                            Assert.Equal(witness.Gender, edited.Gender);
                            Assert.Equal(witness.IsShiny, edited.IsShiny);
                            Assert.Equal(witness.MetLevel, edited.MetLevel);
                            Assert.Equal(witness.CurrentLevel, edited.CurrentLevel);
                            Assert.Equal(nature, edited.Nature);
                            Assert.Equal(PIDType.Method_1, MethodFinder.Analyze(edited).Type);
                            var final = new LegalityAnalysis(edited);
                            Assert.True(final.Valid, final.Report());
                            Assert.Equal(enc, final.EncounterOriginal);
                            int distance = 0, changedStats = 0;
                            for (int stat = 0; stat < 6; stat++)
                            {
                                int originalIV = (int)((witness.IV32 >> (stat * 5)) & 31);
                                int editedIV = (int)((edited.IV32 >> (stat * 5)) & 31);
                                if (originalIV == 0) Assert.Equal(0, editedIV);
                                distance += Math.Abs(originalIV - editedIV);
                                if (originalIV != editedIV) changedStats++;
                            }
                            Assert.InRange(changedStats, 0, 1);
                            Assert.InRange(distance, withinOne ? 0 : 2, withinOne ? 1 : 31);
                            solved++;
                            if (withinOne) solvedAtOne++; else solvedBeyondOne++;
                            status = exact is not null ? "exact" : withinOne ? "nearest-one-iv" : $"nearest-one-stat-distance-{distance}";
                        }

                        // CT-015K16H: all alternative natures on the same immutable witness.
                        // Reuse the K16G result for its original request; no change to the UI default.
                        int pairExact = 0, pairNearest = 0, pairMiss = 0, pairTwo = 0;
                        for (int n = 0; n < 25; n++)
                        {
                            var requested = (Nature)n;
                            if (requested == witness.Nature) continue;
                            natureRequests++;
                            perNatureRequests[n]++;
                            var result = requested == nature ? nearest :
                                APILegality.TryChangeNativeGen4WildAttributesClosest(witness, witness.IsShiny, requested, witness.Gender, 31, out _, out _);
                            Assert.Equal(before, witness.Data.ToArray());
                            if (result is null)
                            {
                                pairMiss++;
                                twoRequests++;
                                var watch = System.Diagnostics.Stopwatch.StartNew();
                                var recovered = APILegality.TryChangeNativeGen4WildAttributesTwoIV(
                                    witness, witness.IsShiny, requested, witness.Gender, 62, out int patterns, out int states);
                                watch.Stop();
                                twoElapsedTicks += watch.ElapsedTicks;
                                twoPatterns += patterns;
                                twoStates += states;
                                twoMaxPatterns = Math.Max(twoMaxPatterns, patterns);
                                Assert.Equal(before, witness.Data.ToArray());
                                if (recovered is null)
                                {
                                    twoMiss++;
                                    continue;
                                }
                                var two = Assert.IsType<PK4>(recovered);
                                Assert.True(APILegality.IsNativeGen4HistoricalAbilityPreserved(witness, two));
                                Assert.Equal(witness.ID32, two.ID32);
                                Assert.Equal(witness.Gender, two.Gender);
                                Assert.Equal(witness.IsShiny, two.IsShiny);
                                Assert.Equal(witness.MetLevel, two.MetLevel);
                                Assert.Equal(witness.CurrentLevel, two.CurrentLevel);
                                Assert.Equal(requested, two.Nature);
                                Assert.Equal(PIDType.Method_1, MethodFinder.Analyze(two).Type);
                                var twoFinal = new LegalityAnalysis(two);
                                Assert.True(twoFinal.Valid, twoFinal.Report());
                                Assert.Equal(enc, twoFinal.EncounterOriginal);
                                int twoChanged = 0, twoDistance = 0;
                                for (int stat = 0; stat < 6; stat++)
                                {
                                    int a = (int)((witness.IV32 >> (stat * 5)) & 31);
                                    int b = (int)((two.IV32 >> (stat * 5)) & 31);
                                    if (a == 0) Assert.Equal(0, b);
                                    if (a != b) twoChanged++;
                                    twoDistance += Math.Abs(a - b);
                                }
                                Assert.Equal(2, twoChanged);
                                Assert.InRange(twoDistance, 2, 62);
                                // A second search below the first successful distance must fail.
                                Assert.Null(APILegality.TryChangeNativeGen4WildAttributesTwoIV(
                                    witness, witness.IsShiny, requested, witness.Gender, twoDistance - 1, out _, out _));
                                Assert.Equal(before, witness.Data.ToArray());
                                // Independently enumerate all value pairs below the winning distance.
                                // Limit to one witness per encounter class per version.
                                int classBit = enc.Type == SlotType4.Grass ? 1 : enc.Type == SlotType4.Surf ? 2 : 4;
                                if ((independentChecks & classBit) == 0)
                                {
                                    AssertNoCloserGen4TwoIVCandidate(witness, enc, trainer, requested, twoDistance);
                                    independentChecks |= classBit;
                                }
                                twoDistanceHistogram[twoDistance]++;
                                pairTwo++;
                                twoSolved++;
                                continue;
                            }
                            var edited = Assert.IsType<PK4>(result);
                            Assert.True(APILegality.IsNativeGen4HistoricalAbilityPreserved(witness, edited));
                            Assert.Equal(witness.ID32, edited.ID32);
                            Assert.Equal(witness.Gender, edited.Gender);
                            Assert.Equal(witness.IsShiny, edited.IsShiny);
                            Assert.Equal(witness.MetLevel, edited.MetLevel);
                            Assert.Equal(witness.CurrentLevel, edited.CurrentLevel);
                            Assert.Equal(requested, edited.Nature);
                            Assert.Equal(PIDType.Method_1, MethodFinder.Analyze(edited).Type);
                            var final = new LegalityAnalysis(edited);
                            Assert.True(final.Valid, final.Report());
                            Assert.Equal(enc, final.EncounterOriginal);
                            int changed = 0, distance = 0;
                            for (int stat = 0; stat < 6; stat++)
                            {
                                int a = (int)((witness.IV32 >> (stat * 5)) & 31);
                                int b = (int)((edited.IV32 >> (stat * 5)) & 31);
                                if (a == 0) Assert.Equal(0, b);
                                if (a != b) changed++;
                                distance += Math.Abs(a - b);
                            }
                            Assert.InRange(changed, 0, 1);
                            Assert.InRange(distance, 0, 31);
                            if (distance == 0) pairExact++; else pairNearest++;
                            perNatureSolved[n]++;
                        }
                        Assert.Equal(24, pairExact + pairNearest + pairMiss);
                        natureExact += pairExact;
                        natureNearest += pairNearest;
                        natureMiss += pairMiss;
                        if (pairMiss == 0) fullyCovered++;
                        if (pairMiss == pairTwo) twoFullyCovered++;
                        output.WriteLine($"CT-015K16J pair version={version} caught={caught}:{form} current={current}:0 requested={pairMiss} recovered={pairTwo} remaining={pairMiss - pairTwo}");
                        output.WriteLine($"CT-015K16H pair version={version} caught={caught}:{form} current={current}:0 exact={pairExact} nearest={pairNearest} miss={pairMiss}");
                    }
                }
            }
            output.WriteLine($"CT-015K16F pair version={version} caught={caught}:{form} current={current}:0 status={status}");
        }
        Assert.Equal(ordinaryCount, formExcluded + noWitness + domainExcluded + noEdit + solved);
        Assert.True(solved > 0, $"No legal edits in {version}");
        Assert.Equal(solved, solvedAtOne + solvedBeyondOne);
        Assert.Equal(24 * (ordinaryCount - formExcluded - noWitness - domainExcluded), natureRequests);
        Assert.Equal(natureRequests, natureExact + natureNearest + natureMiss);
        Assert.Equal(natureMiss, twoRequests);
        Assert.Equal(twoRequests, twoSolved + twoMiss);
        Assert.Equal(twoSolved, twoDistanceHistogram.Sum());
        Assert.InRange(twoFullyCovered, fullyCovered, ordinaryCount - formExcluded - noWitness - domainExcluded);
        output.WriteLine($"CT-015K16J coverage version={version} requested={twoRequests} recovered={twoSolved} remaining={twoMiss} fullyCoveredPairs={twoFullyCovered}");
        output.WriteLine($"CT-015K16J distances version={version} histogram={string.Join(",", twoDistanceHistogram)}");
        output.WriteLine($"CT-015K16K telemetry version={version} requests={twoRequests} patterns={twoPatterns} states={twoStates} maxPatterns={twoMaxPatterns} elapsedTicks={twoElapsedTicks} frequency={System.Diagnostics.Stopwatch.Frequency} oracleClassMask={independentChecks}");
        Assert.Equal(natureRequests, perNatureRequests.Sum());
        Assert.Equal(natureExact + natureNearest, perNatureSolved.Sum());
        for (int n = 0; n < 25; n++)
            output.WriteLine($"CT-015K16H nature version={version} nature={(Nature)n} requests={perNatureRequests[n]} solved={perNatureSolved[n]}");
        output.WriteLine($"CT-015K16H coverage version={version} requests={natureRequests} exact={natureExact} nearest={natureNearest} miss={natureMiss} fullyCoveredPairs={fullyCovered}");
        output.WriteLine($"CT-015K16G coverage version={version} solvedAtOne={solvedAtOne} solvedBeyondOne={solvedBeyondOne} exhaustedOneStat={noEdit}");
        output.WriteLine($"CT-015K16F coverage version={version} ordinary={ordinaryCount} formExcluded={formExcluded} noWitness={noWitness} domainExcluded={domainExcluded} noEdit={noEdit} solved={solved}");
    }

    // Independent Cartesian product over replacement values, not the
    // production distance/signed-delta traversal. The exact RNG backend is
    // shared; this checks neighborhood enumeration rather than RNG itself.
    private static void AssertNoCloserGen4TwoIVCandidate(PK4 witness, EncounterSlot4 enc,
        ITrainerInfo trainer, Nature nature, int winnerDistance)
    {
        var values = new[] { witness.IV_HP, witness.IV_ATK, witness.IV_DEF, witness.IV_SPE, witness.IV_SPA, witness.IV_SPD };
        for (int i = 0; i < values.Length; i++)
        for (int j = i + 1; j < values.Length; j++)
        {
            if (values[i] == 0 || values[j] == 0) continue;
            for (int a = 0; a <= 31; a++)
            for (int b = 0; b <= 31; b++)
            {
                if (a == values[i] || b == values[j] ||
                    Math.Abs(a - values[i]) + Math.Abs(b - values[j]) >= winnerDistance)
                    continue;
                var candidate = (int[])values.Clone();
                candidate[i] = a;
                candidate[j] = b;
                var criteria = EncounterCriteria.Unrestricted with
                {
                    Shiny = witness.IsShiny ? Shiny.Always : Shiny.Never,
                    Nature = nature,
                    Gender = (Gender)witness.Gender,
                    Ability = (witness.PID & 1) == 0 ? AbilityPermission.OnlyFirst : AbilityPermission.OnlySecond,
                    IV_HP = (sbyte)candidate[0], IV_ATK = (sbyte)candidate[1],
                    IV_DEF = (sbyte)candidate[2], IV_SPE = (sbyte)candidate[3],
                    IV_SPA = (sbyte)candidate[4], IV_SPD = (sbyte)candidate[5],
                };
                var result = enc.Type switch
                {
                    SlotType4.Grass => APILegality.TryGenerateGen4GrassMethodJKExact(enc, trainer, criteria, out _, witness),
                    SlotType4.Surf => APILegality.TryGenerateGen4SurfMethodJKExact(enc, trainer, criteria, witness.MetLevel, out _, witness),
                    _ => APILegality.TryGenerateGen4FishingMethodJKExact(enc, trainer, criteria, witness.MetLevel, out _, witness),
                };
                Assert.Null(result);
            }
        }
    }

    private static PK4? FindGen4EvolutionCoverageWitness(IEnumerable<EncounterSlot4> slots, ITrainerInfo trainer,
        int caught, int current, bool hgss)
    {
        var caughtInfo = PersonalTable.HGSS[caught];
        var currentInfo = PersonalTable.HGSS[current];
        foreach (var enc in slots.OrderBy(e => e.Location).ThenBy(e => e.SlotNumber).ThenBy(e => e.Type)
                     .ThenBy(e => e.LevelMin).ThenBy(e => e.LevelMax).Take(8))
        {
            for (uint i = 0; i < 16; i++)
            {
                var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + (uint)caught);
                if (hgss) enc.SetRandomK(source, caughtInfo, EncounterCriteria.Unrestricted, seed);
                else enc.SetRandomJ(source, caughtInfo, EncounterCriteria.Unrestricted, seed);
                source.ResetPartyStats();
                source.RefreshChecksum();
                var original = new LegalityAnalysis(source);
                if (!original.Valid || !Equals(original.EncounterOriginal, enc) ||
                    MethodFinder.Analyze(source).Type != PIDType.Method_1)
                    continue;
                var evolved = (PK4)source.Clone();
                evolved.Species = (ushort)current;
                evolved.CurrentLevel = 100;
                evolved.Gender = EntityGender.GetFromPIDAndRatio(source.PID, currentInfo.Gender);
                evolved.RefreshAbility((int)(source.PID & 1));
                evolved.Nickname = "ALMUT";
                evolved.IsNicknamed = true;
                evolved.ResetPartyStats();
                evolved.RefreshChecksum();
                var final = new LegalityAnalysis(evolved);
                if (final.Valid && Equals(final.EncounterOriginal, enc) &&
                    MethodFinder.Analyze(evolved).Type == PIDType.Method_1)
                    return evolved;
            }
        }
        return null;
    }


    // CT-015K16B: bounded, real native capture/evolution witnesses.
    // The source and evolved legality analyses must both identify the exact
    // same encounter. A missing witness is a gap, not an impossible pair.
    [Theory]
    [InlineData(GameVersion.D, 129, 130)]
    [InlineData(GameVersion.P, 129, 130)]
    [InlineData(GameVersion.Pt, 129, 130)]
    [InlineData(GameVersion.HG, 129, 130)]
    [InlineData(GameVersion.SS, 129, 130)]
    [InlineData(GameVersion.D, 361, 478)]
    [InlineData(GameVersion.P, 361, 478)]
    [InlineData(GameVersion.Pt, 361, 478)]
    [InlineData(GameVersion.Pt, 111, 464)]
    [InlineData(GameVersion.Pt, 322, 323)]
    public void Gen4EvolutionAbilityNativeWitnessAudit(GameVersion version, int caught, int current)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 30;
        bool hgss = version is GameVersion.HG or GameVersion.SS;
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        var caughtInfo = PersonalTable.HGSS[caught];
        var currentInfo = PersonalTable.HGSS[current];
        var slots = EncounterMovesetGenerator.GenerateEncounters(
                new PK4 { Species = (ushort)caught, Version = version, CurrentLevel = 100 },
                trainer, ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot4>()
            .Where(e => e.Version == version && e.Species == caught && e.Form == 0 &&
                e.FixedBall == Ball.None && !e.IsRerollMinimum31 && !e.Parent.IsCoronetFeebasArea &&
                (e.Type == SlotType4.Grass && e.LevelMin == e.LevelMax &&
                    !(hgss ? MethodK.IsLevelRand(e) : MethodJ.IsLevelRand(e)) ||
                 APILegality.IsOrdinaryGen4WaterAttributeSlot(e)))
            .OrderBy(e => e.Location).ThenBy(e => e.SlotNumber).ToArray();
        Assert.NotEmpty(slots);
        var witnesses = new HashSet<int>();
        int attempts = 0;
        foreach (var enc in slots.Take(8))
        {
            for (uint i = 0; i < 64 && witnesses.Count < 2; i++)
            {
                attempts++;
                var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                uint seed = unchecked(0x9E3779B9u * i + 0x12345678u + (uint)caught);
                if (hgss)
                    enc.SetRandomK(source, caughtInfo, EncounterCriteria.Unrestricted, seed);
                else
                    enc.SetRandomJ(source, caughtInfo, EncounterCriteria.Unrestricted, seed);
                source.ResetPartyStats();
                source.RefreshChecksum();
                var original = new LegalityAnalysis(source);
                int parity = (int)(source.PID & 1);
                if (witnesses.Contains(parity) || !original.Valid || !Equals(original.EncounterOriginal, enc) ||
                    MethodFinder.Analyze(source).Type != PIDType.Method_1 ||
                    current == 478 && source.Gender != 1)
                    continue;
                var evolved = (PK4)source.Clone();
                evolved.Species = (ushort)current;
                evolved.CurrentLevel = 100;
                evolved.Gender = EntityGender.GetFromPIDAndRatio(source.PID, currentInfo.Gender);
                evolved.RefreshAbility(parity);
                evolved.Nickname = "ALMUT";
                evolved.IsNicknamed = true;
                evolved.ResetPartyStats();
                evolved.RefreshChecksum();
                var final = new LegalityAnalysis(evolved);
                if (!final.Valid || !Equals(final.EncounterOriginal, enc))
                    continue;
                Assert.Equal(source.PID, evolved.PID);
                // PK4 packs IsEgg and IsNicknamed into bits 30/31.
                // Evolution fixture deliberately sets a nickname; compare
                // only the six IV fields and validate metadata separately.
                Assert.Equal(source.IV32 & 0x3FFFFFFFu, evolved.IV32 & 0x3FFFFFFFu);
                Assert.Equal(source.IsEgg, evolved.IsEgg);
                Assert.True(evolved.IsNicknamed);
                Assert.Equal(source.MetLevel, evolved.MetLevel);
                Assert.Equal(source.ID32, evolved.ID32);
                Assert.Equal(PIDType.Method_1, MethodFinder.Analyze(evolved).Type);
                Assert.True(APILegality.IsNativeGen4HistoricalAbilityPreserved(evolved, evolved));
                var oppositeSlot = (PK4)evolved.Clone();
                oppositeSlot.PID ^= 1u;
                oppositeSlot.RefreshAbility(parity ^ 1);
                Assert.False(APILegality.IsNativeGen4HistoricalAbilityPreserved(evolved, oppositeSlot));
                var wrongAbility = (PK4)evolved.Clone();
                wrongAbility.Ability = evolved.Ability == 1 ? 2 : 1;
                Assert.False(APILegality.IsNativeGen4HistoricalAbilityPreserved(evolved, wrongAbility));
                // A same-slot PID change must pass this guard; the remaining
                // RNG and encounter checks are the caller's responsibility.
                var sameSlot = (PK4)evolved.Clone();
                sameSlot.PID ^= 2u;
                Assert.True(APILegality.IsNativeGen4HistoricalAbilityPreserved(evolved, sameSlot));
                witnesses.Add(parity);
                output.WriteLine($"CT-015K16B witness version={version} caught={caught} current={current} parity={parity} ability={source.Ability}->{evolved.Ability} abilityNumber={source.AbilityNumber}->{evolved.AbilityNumber} pid={source.PID:X8}");
            }
            if (witnesses.Count == 2)
                break;
        }
        Assert.Equal(2, witnesses.Count);
        output.WriteLine($"CT-015K16B coverage version={version} caught={caught} current={current} witnessedParities={string.Join(",", witnesses.OrderBy(x => x))} missingParities={2 - witnesses.Count} attempts={attempts}");
    }

    // Reference full PID-domain scan without the production cache or
    // bucket index. Core lattice reversal is shared; frame replay and
    // scoring are independently expressed here.
    private void AssertWildShinyOptimum(PKM source, PIDType method, string label)
    {
        var original = new LegalityAnalysis(source);
        var before = source.Data.ToArray();
        var nature = source.IsShiny ? (Nature)(((int)source.Nature + 1) % 25) : source.Nature;
        int gender = source.Gender;
        uint iv = (source is PK3 p3 ? p3.IV32 : ((PK4)source).IV32);
        int Score(uint value)
        {
            int distance = 0, sum = 0;
            for (int stat = 0; stat < 6; stat++)
            {
                int oldIV = (int)((iv >> (stat * 5)) & 31);
                int newIV = (int)((value >> (stat * 5)) & 31);
                if (oldIV == 0 && newIV != 0)
                    return int.MaxValue;
                distance += Math.Abs(oldIV - newIV);
                sum += newIV;
            }
            return distance * 256 + 186 - sum;
        }
        int best = int.MaxValue;
        uint xor = (uint)(source.TID16 ^ source.SID16);
        Span<uint> seeds = stackalloc uint[32];
        for (uint low = 0; low <= ushort.MaxValue; low++)
        {
            if ((low & 1) != (source.PID & 1))
                continue;
            for (uint shiny = 0; shiny < 8; shiny++)
            {
                uint high = low ^ xor ^ shiny;
                uint pid = (high << 16) | low;
                if (pid % 25 != (uint)nature || EntityGender.GetFromPID(source.Species, pid) != gender)
                    continue;
                // Independently constrain the low byte to the original
                // capture gender for the audited ratio-changing pairs.
                if (source is PK4 && original.EncounterOriginal is EncounterSlot4 caughtSlot &&
                    (caughtSlot.Species, source.Species) is ((298, 183) or (298, 184) or (361, 478) or (280, 475) or (281, 475)))
                {
                    byte ratio = PersonalTable.HGSS[caughtSlot.Species].Gender;
                    byte oldGender = EntityGender.GetFromPIDAndRatio(source.PID, ratio);
                    byte newGender = EntityGender.GetFromPIDAndRatio(pid, ratio);
                    if (oldGender != newGender || source.Species == 478 && newGender != 1 ||
                        source.Species == 475 && newGender != 0)
                        continue;
                }
                int count = method == PIDType.Method_3
                    ? LCRNGReversalSkip.GetSeeds(seeds, low << 16, high << 16)
                    : LCRNGReversal.GetSeeds(seeds, low << 16, high << 16);
                foreach (uint origin in seeds[..count])
                {
                    uint first = method is PIDType.Method_2 or PIDType.Method_3
                        ? LCRNG.Next(LCRNG.Next(LCRNG.Next(LCRNG.Next(origin))))
                        : LCRNG.Next(LCRNG.Next(LCRNG.Next(origin)));
                    uint second = method == PIDType.Method_4 ? LCRNG.Next(LCRNG.Next(first)) : LCRNG.Next(first);
                    uint value = ((first >> 16) & 0x7FFF) | (((second >> 16) & 0x7FFF) << 15);
                    int score = Score(value);
                    if (score >= best)
                        continue;
                    if (original.EncounterOriginal is EncounterSlot4 grass)
                    {
                        bool hgss = grass.Version is GameVersion.HG or GameVersion.SS;
                        if (grass.Type == SlotType4.Grass)
                        {
                            if (!(hgss ? MethodK.GetSeed(grass, origin) : MethodJ.GetSeed(grass, origin)).IsValid)
                                continue;
                        }
                        else
                        {
                            var range = new FishingOracleLevel(source.MetLevel, source.MetLevel);
                            var lead = hgss ? MethodK.GetSeed(grass, origin, range) : MethodJ.GetSeed(grass, origin, range);
                            if (!lead.IsValid)
                                continue;
                            // Fishing has an extra activation call. Surf uses the
                            // native level replay (shared with production), while
                            // the PID enumeration and scoring remain independent.
                            uint levelState = grass.Type == SlotType4.Surf
                                ? (hgss ? MethodK.SkipToLevelRand(grass, lead.Seed, lead.Lead)
                                    : MethodJ.SkipToLevelRand(grass, lead.Seed))
                                : LCRNG.Next3(lead.Seed);
                            uint roll = levelState >> 16;
                            uint actual = hgss ? MethodK.GetRandomLevel(grass, roll, lead.Lead)
                                : MethodJ.GetRandomLevel(grass, roll, lead.Lead);
                            if (actual != source.MetLevel)
                                continue;
                        }
                    }
                    var probe = source.Clone();
                    probe.PID = pid;
                    if (probe is PK3 pk3)
                        pk3.IV32 = (iv & 0xC0000000u) | value;
                    else if (probe is PK4 pk4)
                        pk4.IV32 = (iv & 0xC0000000u) | value;
                    probe.ResetPartyStats();
                    probe.RefreshChecksum();
                    if (!probe.IsShiny || probe.Nature != nature || probe.Gender != gender ||
                        probe.Ability != source.Ability || probe.Form != source.Form ||
                        MethodFinder.Analyze(probe).Type != method)
                        continue;
                    var analysis = new LegalityAnalysis(probe);
                    if (analysis.Valid && Equals(analysis.EncounterOriginal, original.EncounterOriginal))
                        best = score;
                }
            }
        }
        APILegality.ResetHistoricalIVIndex();
        var result = APILegality.TryChangeNativeWildShinyClosestIV(source, nature, gender, out int keys, out int states);
        Assert.Equal(1 << 19, keys);
        Assert.Equal(best != int.MaxValue, result is not null);
        if (result is not null)
        {
            uint actual = result is PK3 p ? p.IV32 : ((PK4)result).IV32;
            Assert.Equal(best, Score(actual));
            Assert.Equal(source.ID32, result.ID32);
            Assert.Equal(source.MetLevel, result.MetLevel);
            Assert.Equal(source.CurrentLevel, result.CurrentLevel);
            Assert.Equal(source.Ability, result.Ability);
            Assert.Equal(source.Form, result.Form);
            Assert.True(result.IsShiny);
            Assert.Equal(nature, result.Nature);
            Assert.Equal(gender, (int)result.Gender);
            var final = new LegalityAnalysis(result);
            Assert.True(final.Valid, final.Report());
            Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
        }
        var warm = APILegality.TryChangeNativeWildShinyClosestIV(source, nature, gender, out int warmKeys, out int warmStates);
        Assert.Equal(0, warmKeys);
        Assert.Equal(states, warmStates);
        Assert.Equal(result is null, warm is null);
        if (result is not null)
            Assert.Equal(result.Data.ToArray(), warm!.Data.ToArray());
        var menuFull = CustomTools.GetHistoricalAttributeCandidate(source, true, nature, gender,
            CustomTools.HistoricalAttributeMode.FullShinyDomain);
        Assert.Equal(result is null, menuFull is null);
        if (menuFull is not null)
        {
            uint actual = menuFull is PK3 p ? p.IV32 : ((PK4)menuFull).IV32;
            Assert.Equal(best, Score(actual));
            Assert.Equal(source.ID32, menuFull.ID32);
        }
        Assert.Equal(before, source.Data.ToArray());
        output.WriteLine($"CT-015DE wild optimum label={label} method={method} found={result is not null} score={best} coldKeys={keys} warmKeys={warmKeys} states={states}");
    }

    // Independent exhaustive 16-bit lower-half oracle. It does not call the
    // lattice reversal APIs used by the production solver.
    private static HashSet<uint> IndependentGen3IVPidOracle(PK3 source, PIDType method)
    {
        uint first = source.IV32 & 0x7FFF;
        uint second = (source.IV32 >> 15) & 0x7FFF;
        var pids = new HashSet<uint>();
        for (uint highBit = 0; highBit <= 1; highBit++)
        {
            for (uint low = 0; low < 0x10000; low++)
            {
                uint firstState = ((first | (highBit << 15)) << 16) | low;
                uint secondState = method == PIDType.Method_4 ? LCRNG.Next2(firstState) : LCRNG.Next(firstState);
                if (((secondState >> 16) & 0x7FFF) != second)
                    continue;
                uint state = LCRNG.Prev(firstState);
                state = method is PIDType.Method_2 or PIDType.Method_3 ? LCRNG.Prev3(state) : LCRNG.Prev2(state);
                uint a = LCRNG.Next16(ref state);
                if (method == PIDType.Method_3)
                    state = LCRNG.Next(state);
                uint b = LCRNG.Next16(ref state);
                pids.Add((b << 16) | a);
            }
        }
        return pids;
    }

    [Theory]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.FR)]
    [InlineData(GameVersion.HG)]
    public void NativeStaticClosestIVIsExplicitAndPreservesIdentityConstraints(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 15;
        uint state = 0x12345678;
        uint pid = ClassicEraRNG.GetSequentialPID(ref state);
        uint iv = ClassicEraRNG.GetSequentialIVs(ref state);
        const ushort tid = 12345;
        ushort xor = (ushort)((pid >> 16) ^ (pid & 0xFFFF));
        var oldTrainer = new SimpleTrainerInfo(version)
        {
            OT = "ALMUT", TID16 = tid, SID16 = (ushort)(tid ^ xor), Language = 2
        };
        PKM source;
        if (version == GameVersion.HG)
        {
            var enc = new EncounterStatic4(GameVersion.HGSS)
            {
                Species = 150, Level = 70, Location = 199, GroundTile = GroundTileAllowed.Cave
            };
            var criteria = EncounterCriteria.Unrestricted with
            {
                Nature = (Nature)(pid % 25), Shiny = Shiny.Always,
                IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
            };
            source = APILegality.TryGenerateGen4StaticMethod1Exact(enc, oldTrainer, criteria, out _)!;
            Assert.NotNull(source);
        }
        else
        {
            var enc = version == GameVersion.E
                ? new EncounterStatic3(384, 70, GameVersion.RSE) { Location = 85 }
                : new EncounterStatic3(150, 70, GameVersion.FRLG) { Location = 141 };
            var native = enc.ConvertToPKM(oldTrainer, EncounterCriteria.Unrestricted);
            native.PID = pid;
            native.IV32 = iv;
            native.RefreshAbility((int)(pid & 1));
            native.ResetPartyStats();
            native.RefreshChecksum();
            source = native;
        }
        var original = new LegalityAnalysis(source);
        Assert.True(original.Valid, original.Report());
        var before = source.Data.ToArray();
        var target = new SimpleTrainerInfo(version)
        {
            OT = "Alice", TID16 = 13579, SID16 = (ushort)(13579 ^ xor ^ 8),
            Gender = source.OriginalTrainerGender, Language = source.Language
        };
        var candidate = source.Clone();
        candidate.OriginalTrainerName = target.OT;
        candidate.TID16 = target.TID16;
        candidate.SID16 = target.SID16;
        candidate.RefreshChecksum();

        Assert.Null(APILegality.TryRepairNativeHistoricalOT(source, candidate, target, out _));
        APILegality.ResetHistoricalIVIndex();
        var watch = Stopwatch.StartNew();
        var result = APILegality.TryRepairNativeHistoricalOTClosestIV(source, candidate, target,
            out int pidKeys, out int states);
        Assert.NotNull(result);
        Assert.Equal(1 << 19, pidKeys);
        Assert.True(states > 0);
        var final = new LegalityAnalysis(result!);
        Assert.True(final.Valid, final.Report());
        Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
        Assert.Equal(target.ID32, result!.ID32);
        Assert.Equal(target.OT, result.OriginalTrainerName);
        Assert.True(result.IsShiny);
        Assert.Equal(source.Nature, result.Nature);
        Assert.Equal(source.Gender, result.Gender);
        Assert.Equal(source.Ability, result.Ability);
        Assert.Equal(source.Moves, result.Moves);
        Assert.Equal(source.Version, result.Version);
        Assert.Equal(PIDType.Method_1, MethodFinder.Analyze(result).Type);
        Assert.Equal(before, source.Data.ToArray());
        int[] originalIVs = [source.IV_HP, source.IV_ATK, source.IV_DEF, source.IV_SPE, source.IV_SPA, source.IV_SPD];
        int[] newIVs = [result.IV_HP, result.IV_ATK, result.IV_DEF, result.IV_SPE, result.IV_SPA, result.IV_SPD];
        int distance = 0;
        for (int i = 0; i < 6; i++)
        {
            if (originalIVs[i] == 0)
                Assert.Equal(0, newIVs[i]);
            distance += Math.Abs(originalIVs[i] - newIVs[i]);
        }
        output.WriteLine($"CT-006 closest-IV version={version} before={string.Join(",", originalIVs)} after={string.Join(",", newIVs)} distance={distance} keys={pidKeys} states={states} elapsedMs={watch.Elapsed.TotalMilliseconds:F3}");
        var coldElapsed = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        var warm = APILegality.TryRepairNativeHistoricalOTClosestIV(source, candidate, target,
            out int warmKeys, out int warmStates);
        Assert.NotNull(warm);
        Assert.Equal(0, warmKeys);
        Assert.Equal(states, warmStates);
        Assert.Equal(result.Data.ToArray(), warm!.Data.ToArray());
        output.WriteLine($"CT-006 index version={version} coldKeys={pidKeys} warmKeys={warmKeys} bucketStates={warmStates} coldMs={coldElapsed:F3} warmMs={watch.Elapsed.TotalMilliseconds:F3}");
        // A changed XOR must rebuild; returning to the original XOR must also
        // rebuild because the cache has only one retained index.
        var other = new SimpleTrainerInfo(version)
        {
            OT = target.OT, TID16 = target.TID16, SID16 = (ushort)(target.SID16 ^ 16),
            Gender = target.Gender, Language = target.Language
        };
        var otherCandidate = candidate.Clone();
        otherCandidate.SID16 = other.SID16;
        otherCandidate.RefreshChecksum();
        var otherResult = APILegality.TryRepairNativeHistoricalOTClosestIV(source, otherCandidate, other,
            out int otherKeys, out _);
        Assert.Equal(1 << 19, otherKeys);
        if (otherResult is not null)
            Assert.Equal(other.ID32, otherResult.ID32);
        var rebuilt = APILegality.TryRepairNativeHistoricalOTClosestIV(source, candidate, target,
            out int rebuiltKeys, out _);
        Assert.Equal(1 << 19, rebuiltKeys);
        Assert.NotNull(rebuilt);
        Assert.Equal(result.Data.ToArray(), rebuilt!.Data.ToArray());

        // The same fixed-XOR index must yield the same optimal PID/IV
        // when a native nonshiny source already owns the target identity.
        var nativeNonshiny = candidate.Clone();
        Assert.False(nativeNonshiny.IsShiny);
        var nativeOriginal = new LegalityAnalysis(nativeNonshiny);
        Assert.True(nativeOriginal.Valid, nativeOriginal.Report());
        Assert.Equal(original.EncounterOriginal, nativeOriginal.EncounterOriginal);
        var nativeBefore = nativeNonshiny.Data.ToArray();
        var joint = APILegality.TryChangeNativeStaticShinyClosestIV(nativeNonshiny,
            source.Nature, source.Gender, out int jointKeys, out int jointStates);
        Assert.NotNull(joint);
        Assert.Equal(0, jointKeys);
        Assert.Equal(states, jointStates);
        Assert.Equal(result.PID, joint!.PID);
        Assert.Equal(result.IV_HP, joint.IV_HP);
        Assert.Equal(result.IV_ATK, joint.IV_ATK);
        Assert.Equal(result.IV_DEF, joint.IV_DEF);
        Assert.Equal(result.IV_SPE, joint.IV_SPE);
        Assert.Equal(result.IV_SPA, joint.IV_SPA);
        Assert.Equal(result.IV_SPD, joint.IV_SPD);
        Assert.Equal(nativeNonshiny.ID32, joint.ID32);
        Assert.Equal(nativeNonshiny.OriginalTrainerName, joint.OriginalTrainerName);
        Assert.True(joint.IsShiny);
        var jointAnalysis = new LegalityAnalysis(joint);
        Assert.True(jointAnalysis.Valid, jointAnalysis.Report());
        Assert.Equal(nativeOriginal.EncounterOriginal, jointAnalysis.EncounterOriginal);
        var nextNature = (Nature)(((int)source.Nature + 1) % 25);
        var changedNature = APILegality.TryChangeNativeStaticShinyClosestIV(nativeNonshiny,
            nextNature, source.Gender, out int natureKeys, out _);
        Assert.Equal(0, natureKeys);
        Assert.NotNull(changedNature);
        Assert.Equal(nextNature, changedNature!.Nature);
        Assert.Equal(nativeNonshiny.ID32, changedNature.ID32);
        Assert.True(changedNature.IsShiny);
        var natureAnalysis = new LegalityAnalysis(changedNature);
        Assert.True(natureAnalysis.Valid, natureAnalysis.Report());
        Assert.Equal(nativeOriginal.EncounterOriginal, natureAnalysis.EncounterOriginal);
        Assert.Equal(nativeBefore, nativeNonshiny.Data.ToArray());
        output.WriteLine($"CT-015C static fixed identity version={version} cachedKeys={jointKeys} states={jointStates} targetNature={nextNature}");

        // Exercise the same mode flag used by the WinForms batch action.
        var save = BlankSaveFile.Get(version, "ALM");
        var targetData = new CustomTools.TrainerData
        {
            OT = target.OT, TID16 = target.TID16, SID16 = target.SID16,
            Gender = target.Gender, Language = target.Language
        };
        Assert.Null(CustomTools.TryReplaceOT(source, targetData, save));
        var optIn = CustomTools.TryReplaceOT(source, targetData, save, allowClosestIV: true);
        Assert.NotNull(optIn);
        Assert.Equal(result.PID, optIn!.PID);
        Assert.True(new LegalityAnalysis(optIn).Valid);
        save.SetBoxSlotAtIndex(source, 0);
        var strictBatch = CustomTools.ReplaceAllPokemonOT(save, targetData, false, out int strictChanges);
        Assert.Equal(0, strictBatch.successCount);
        Assert.Equal(0, strictChanges);
        var relaxedBatch = CustomTools.ReplaceAllPokemonOT(save, targetData, true, out int relaxedChanges);
        Assert.Equal(1, relaxedBatch.successCount);
        Assert.Equal(1, relaxedChanges);
        var written = save.GetBoxSlotAtIndex(0);
        Assert.Equal(target.ID32, written.ID32);
        Assert.Equal(optIn.PID, written.PID);
        Assert.True(new LegalityAnalysis(written).Valid);
        APILegality.Timeout = 0;
        Assert.Null(APILegality.TryRepairNativeHistoricalOTClosestIV(source, candidate, target, out _, out _));
    }

    // Synthetic repeated workload, not a full Pokédex completeness test.
    // Use different native PID/IV seeds and two ordinary static encounters.
    [Fact]
    public void HistoricalIdentityBatchThroughputMatrix()
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 15;
        var version = GameVersion.HG;
        var save = BlankSaveFile.Get(version, "ALM");
        var target = new CustomTools.TrainerData
        {
            OT = "Alice", TID16 = 13579, SID16 = 24680, Gender = 0, Language = 2
        };
        var encounters = new[]
        {
            new EncounterStatic4(GameVersion.HGSS) { Species = 150, Level = 70, Location = 199, GroundTile = GroundTileAllowed.Cave },
            new EncounterStatic4(GameVersion.HG) { Species = 250, Level = 45, Location = 205, GroundTile = GroundTileAllowed.Building }
        };
        var pool = new List<PKM>();
        for (uint i = 0; i < 64; i++)
        {
            uint state = unchecked(0x12345678u + 0x9E3779B9u * i);
            uint pid = ClassicEraRNG.GetSequentialPID(ref state);
            uint iv = ClassicEraRNG.GetSequentialIVs(ref state);
            ushort xor = (ushort)((pid >> 16) ^ (pid & 0xFFFF));
            var oldTrainer = new SimpleTrainerInfo(version)
            {
                OT = "ALMUT", TID16 = 12345, SID16 = (ushort)(12345 ^ xor), Gender = 0, Language = 2
            };
            var criteria = EncounterCriteria.Unrestricted with
            {
                Nature = (Nature)(pid % 25), Shiny = Shiny.Always,
                IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
            };
            var source = APILegality.TryGenerateGen4StaticMethod1Exact(encounters[(int)(i % 2)], oldTrainer, criteria, out _);
            Assert.NotNull(source);
            Assert.True(new LegalityAnalysis(source!).Valid);
            pool.Add(source!);
        }
        var baseline = new List<PKM?>();
        APILegality.ResetHistoricalIVIndex();
        foreach (var source in pool)
            baseline.Add(CustomTools.TryReplaceOT(source, target, save, allowClosestIV: true));
        Assert.Contains(baseline, x => x is not null);
        foreach (int count in new[] { 30, 386, 493, 960 })
        {
            APILegality.ResetHistoricalIVIndex();
            var input = new PKM[count];
            var result = new PKM?[count];
            for (int i = 0; i < count; i++)
                input[i] = pool[i % pool.Count].Clone();
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < count; i++)
                result[i] = CustomTools.TryReplaceOT(input[i], target, save, allowClosestIV: true);
            watch.Stop();
            double elapsed = watch.Elapsed.TotalMilliseconds;
            int success = 0, adjusted = 0;
            for (int i = 0; i < count; i++)
            {
                var expected = baseline[i % pool.Count];
                Assert.Equal(expected is not null, result[i] is not null);
                Assert.Equal(pool[i % pool.Count].Data.ToArray(), input[i].Data.ToArray());
                if (result[i] is not { } candidate)
                    continue;
                Assert.Equal(expected!.Data.ToArray(), candidate.Data.ToArray());
                Assert.True(new LegalityAnalysis(candidate).Valid);
                Assert.True(candidate.IsShiny);
                Assert.Equal(target.TID16, candidate.TID16);
                Assert.Equal(target.SID16, candidate.SID16);
                success++;
                if (((PK4)candidate).IV32 != ((PK4)input[i]).IV32)
                    adjusted++;
            }
            output.WriteLine($"CT-016 historical logical count={count} pool={pool.Count} success={success} adjusted={adjusted} rejected={count-success} elapsedMs={elapsed:F3} perEntityMs={elapsed/count:F4}");
        }
        // Actual save path uses chunks limited by the native game's box capacity.
        int capacity = save.BoxCount * save.BoxSlotCount;
        int remaining = 960, total = 0, written = 0, ivChanges = 0;
        double batchMs = 0;
        APILegality.ResetHistoricalIVIndex();
        while (remaining > 0)
        {
            var page = BlankSaveFile.Get(version, "ALM");
            int count = Math.Min(remaining, capacity);
            for (int i = 0; i < count; i++)
                page.SetBoxSlotAtIndex(pool[(total+i) % pool.Count].Clone(), i);
            var watch = Stopwatch.StartNew();
            var report = CustomTools.ReplaceAllPokemonOT(page, target, true, out int changed);
            watch.Stop();
            batchMs += watch.Elapsed.TotalMilliseconds;
            Assert.Equal(count, report.totalCount);
            for (int i = 0; i < count; i++)
            {
                var expected = baseline[(total+i) % pool.Count];
                var actual = page.GetBoxSlotAtIndex(i);
                Assert.True(new LegalityAnalysis(actual).Valid);
                Assert.Equal(expected?.ID32 ?? pool[(total+i) % pool.Count].ID32, actual.ID32);
                Assert.Equal(expected?.PID ?? pool[(total+i) % pool.Count].PID, actual.PID);
            }
            total += count;
            remaining -= count;
            written += report.successCount;
            ivChanges += changed;
        }
        output.WriteLine($"CT-016 historical actual-save count={total} nativeCapacity={capacity} written={written} adjusted={ivChanges} elapsedMs={batchMs:F3}");
    }

    [Fact]
    public void HistoricalIdentityStagedBatchCancellationAndStaleSlotGuard()
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 15;
        // BlankSaveFile's SAV3 has no serialized flash backing buffer.
        // Create a native 128 KiB layout with all 14 sector IDs per slot.
        var raw = new byte[0x20000];
        for (int group = 0; group < 2; group++)
            for (int sector = 0; sector < 14; sector++)
                raw[(group * 14 + sector) * 0x1000 + 0xFF4] = (byte)sector;
        raw[6] = raw[7] = raw[0xE000 + 6] = raw[0xE000 + 7] = 0xFF;
        var save = new SAV3E(raw) { OT = "ALM", Language = 2 };
        var originalTrainer = new SimpleTrainerInfo(GameVersion.E)
        {
            OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2
        };
        var enc = new EncounterStatic3(384, 70, GameVersion.RSE) { Location = 85 };
        var source = enc.ConvertToPKM(originalTrainer, EncounterCriteria.Unrestricted with { Shiny = Shiny.Never });
        Assert.True(new LegalityAnalysis(source).Valid);
        var target = new CustomTools.TrainerData
        {
            OT = "Alice", TID16 = source.TID16, SID16 = source.SID16,
            Gender = source.OriginalTrainerGender, Language = source.Language
        };
        save.SetBoxSlotAtIndex(source.Clone(), 0);
        save.SetBoxSlotAtIndex(source.Clone(), 1);
        byte[] before0 = save.GetBoxSlotAtIndex(0).Data.ToArray();
        byte[] before1 = save.GetBoxSlotAtIndex(1).Data.ToArray();
        using var cancellation = new System.Threading.CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => CustomTools.PrepareOTBatch(
            save.Clone(), target, false, cancellation.Token));
        Assert.Equal(before0, save.GetBoxSlotAtIndex(0).Data.ToArray());

        var noChanges = CustomTools.PrepareCandidateBatch(save.Clone(), (source, _) => source,
            System.Threading.CancellationToken.None);
        Assert.Empty(noChanges.Changes);
        Assert.Equal(2, noChanges.IdenticalCount);
        var rejected = CustomTools.PrepareCandidateBatch(save.Clone(), (_, _) => null,
            System.Threading.CancellationToken.None);
        Assert.Equal(2, rejected.NoCandidateCount);
        var plan = CustomTools.PrepareOTBatch(save.Clone(), target, false, System.Threading.CancellationToken.None);
        Assert.Equal(2, plan.Changes.Count);
        Assert.Equal(before0, save.GetBoxSlotAtIndex(0).Data.ToArray());
        Assert.Equal(before1, save.GetBoxSlotAtIndex(1).Data.ToArray());
        save.SetBoxSlotAtIndex(save.BlankPKM, 1);
        Assert.False(CustomTools.TryCommitOTBatch(save, plan));
        Assert.Equal(before0, save.GetBoxSlotAtIndex(0).Data.ToArray());
        Assert.Equal((ushort)0, save.GetBoxSlotAtIndex(1).Species);
        save.SetBoxSlotAtIndex(source.Clone(), 1);
        int writes = 0;
        var rollback = CustomTools.CommitCandidateBatch(save, plan, out string? detail, (active, candidate, index) =>
        {
            active.SetBoxSlotAtIndex(candidate, index);
            if (++writes == 2)
                throw new InvalidOperationException("injected writer failure");
        });
        Assert.Equal(CustomTools.BatchCommitStatus.SlotRollbackVerified, rollback);
        Assert.Contains("injected writer failure", detail!);
        Assert.Equal(2, writes);
        Assert.Equal(before0, save.GetBoxSlotAtIndex(0).Data.ToArray());
        Assert.Equal(before1, save.GetBoxSlotAtIndex(1).Data.ToArray());

        Assert.True(CustomTools.TryCommitOTBatch(save, plan));
        for (int i = 0; i < 2; i++)
        {
            var written = save.GetBoxSlotAtIndex(i);
            Assert.Equal(target.OT, written.OriginalTrainerName);
            Assert.True(new LegalityAnalysis(written).Valid);
        }
    }

    [Fact]
    public void NativeSmartStatAndGenderCandidatesPreserveHistoricalPID()
    {
        var source = new PK3(Convert.FromBase64String("IdYM7GQrkUnCyc/IvsnJx/8AAgLBv8nMwb//ABFDAADlAAAAVPcAAAApAAB7AC4AuQA8ARQUFCgCAAACAAAAAAAAAAAAOaQpcOb8lwAAAAA="));
        Assert.True(new LegalityAnalysis(source).Valid);
        var before = source.Data.ToArray();
        var stats = CustomTools.GetSmartStatCandidate(source);
        Assert.NotNull(stats);
        Assert.True(new LegalityAnalysis(stats!).Valid);
        Assert.Equal(source.PID, stats!.PID);
        Assert.Equal(source.Nature, stats.Nature);
        Assert.Equal(source.Gender, stats.Gender);
        Assert.Equal(source.IsShiny, stats.IsShiny);
        Assert.Equal(508, stats.EV_HP + stats.EV_ATK + stats.EV_DEF + stats.EV_SPE + stats.EV_SPA + stats.EV_SPD);
        Assert.Null(CustomTools.GetGenderCandidate(source, (byte)(source.Gender == 0 ? 1 : 0)));
        Assert.False(CustomTools.TrySetGender(source, (byte)(source.Gender == 0 ? 1 : 0)));
        Assert.Equal(before, source.Data.ToArray());
        var optimized = CustomTools.GetSmartStatCandidate(source, recommendIVs: true);
        Assert.NotNull(optimized);
        Assert.True(new LegalityAnalysis(optimized!).Valid);
        Assert.Equal(source.IV32, ((PK3)optimized!).IV32);
        Assert.Equal(source.PID, optimized.PID);
        Assert.Equal(before, source.Data.ToArray());
        Assert.Null(CustomTools.GetSmartStatCandidate(new PB7 { Species = 25 }));
        Assert.Null(CustomTools.GetSmartStatCandidate(new PA8 { Species = 25 }));
    }

    [Fact]
    public void ModernSmartStatPreservesOriginalNatureAndIdentity()
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        APILegality.UseTrainerData = false;
        var save = BlankSaveFile.Get(GameVersion.SL, "ALM");
        TrainerSettings.Register(save);
        var source = save.GetLegalFromSet(new ShowdownSet("Pikachu")).Created;
        Assert.True(new LegalityAnalysis(source).Valid);
        var before = source.Data.ToArray();
        var stats = CustomTools.GetSmartStatCandidate(source);
        Assert.NotNull(stats);
        Assert.True(new LegalityAnalysis(stats!).Valid);
        Assert.Equal(source.Nature, stats!.Nature);
        Assert.Equal(source.ID32, stats.ID32);
        Assert.Equal(source.PID, stats.PID);
        Assert.Equal(source.EncryptionConstant, stats.EncryptionConstant);
        Assert.Equal(508, stats.EV_HP + stats.EV_ATK + stats.EV_DEF + stats.EV_SPE + stats.EV_SPA + stats.EV_SPD);
        var profile = LivingDexRecommendedBuild.GetProfile(source);
        Assert.Equal(new[] { profile.HP, profile.Atk, profile.Def, profile.Spe, profile.SpA, profile.SpD },
            new[] { stats.EV_HP, stats.EV_ATK, stats.EV_DEF, stats.EV_SPE, stats.EV_SPA, stats.EV_SPD });
        var optimized = CustomTools.GetSmartStatCandidate(source, recommendIVs: true);
        Assert.NotNull(optimized);
        Assert.True(new LegalityAnalysis(optimized!).Valid);
        Assert.Equal(source.PID, optimized!.PID);
        Assert.Equal(source.ID32, optimized.ID32);
        var actual = new[] { optimized.IV_HP, optimized.IV_ATK, optimized.IV_DEF, optimized.IV_SPE, optimized.IV_SPA, optimized.IV_SPD };
        Span<int> requested = stackalloc int[6];
        profile.CopyIVs(requested);
        var defaultIVs = new[] { stats.IV_HP, stats.IV_ATK, stats.IV_DEF, stats.IV_SPE, stats.IV_SPA, stats.IV_SPD };
        Assert.True(requested.SequenceEqual(actual) || actual.AsSpan().SequenceEqual(defaultIVs));
        var gender = CustomTools.GetGenderCandidate(source, (byte)(source.Gender == 0 ? 1 : 0));
        if (gender is not null)
        {
            Assert.NotEqual(source.Gender, gender.Gender);
            Assert.Equal(source.PID, gender.PID);
            Assert.True(new LegalityAnalysis(gender).Valid);
        }
        Assert.Equal(before, source.Data.ToArray());
    }

    [Fact]
    public void ModernAttributeCandidatesMaintainIdentityAndOriginalEncounter()
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        APILegality.UseTrainerData = false;
        var save = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(save);
        TrainerSettings.Register(save);
        var generated = save.GetLegalFromSet(new ShowdownSet("Pikachu\nAbility: Static"));
        Assert.Equal(LegalizationResult.Regenerated, generated.Status);
        var source = generated.Created;
        var original = new LegalityAnalysis(source);
        Assert.True(original.Valid, original.Report());
        var before = source.Data.ToArray();
        Assert.Null(CustomTools.GetShinyCandidate(source, source.IsShiny));
        Assert.Null(CustomTools.GetAbilityCandidate(source, -1));
        Assert.Null(CustomTools.GetAbilityCandidate(source, 3));
        var shiny = CustomTools.GetShinyCandidate(source, !source.IsShiny);
        if (shiny is not null)
        {
            Assert.NotEqual(source.IsShiny, shiny.IsShiny);
            Assert.Equal(source.ID32, shiny.ID32);
            Assert.Equal(source.EncryptionConstant, shiny.EncryptionConstant);
            var final = new LegalityAnalysis(shiny);
            Assert.True(final.Valid, final.Report());
            Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
        }
        var hidden = CustomTools.GetAbilityCandidate(source, 2);
        Assert.NotNull(hidden);
        Assert.Equal(4, hidden!.AbilityNumber);
        Assert.Equal(source.PID, hidden.PID);
        Assert.Equal(source.ID32, hidden.ID32);
        var hiddenAnalysis = new LegalityAnalysis(hidden);
        Assert.True(hiddenAnalysis.Valid, hiddenAnalysis.Report());
        Assert.Equal(original.EncounterOriginal, hiddenAnalysis.EncounterOriginal);
        Assert.Equal(before, source.Data.ToArray());
        output.WriteLine($"CT-011 modern shinyToggle={shiny is not null} hiddenAbility={hidden.AbilityNumber}");
    }

    [Theory]
    [InlineData(GameVersion.SL, 50)]
    [InlineData(GameVersion.US, 100)]
    [InlineData(GameVersion.SW, 100)]
    [InlineData(GameVersion.BD, 100)]
    public void LegalHyperTrainingPreservesNativeIVsAndLevel(GameVersion version, int level)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        APILegality.UseTrainerData = false;
        var save = BlankSaveFile.Get(version, "ALM");
        RecentTrainerCache.SetRecentTrainer(save);
        TrainerSettings.Register(save);
        var generated = save.GetLegalFromSet(new ShowdownSet($"Pikachu\nAbility: Static\nLevel: {level}\nIVs: 20 HP / 0 Atk / 20 Def / 20 SpA / 20 SpD / 0 Spe"));
        Assert.Equal(LegalizationResult.Regenerated, generated.Status);
        var source = generated.Created;
        var ht = Assert.IsAssignableFrom<IHyperTrain>(source);
        ht.HyperTrainFlags = 0;
        // ALM may promote requested levels to 100 during generation. Set the
        // fixture's level explicitly before exercising the independent HT path.
        Assert.True(source.MetLevel <= level);
        source.CurrentLevel = (byte)level;
        source.ResetPartyStats();
        source.RefreshChecksum();
        var original = new LegalityAnalysis(source);
        Assert.True(original.Valid, original.Report());
        Assert.Equal(level, (int)source.CurrentLevel);
        Assert.Equal(0, source.IV_ATK);
        Assert.Equal(0, source.IV_SPE);
        Assert.True(source.IsHyperTrainingAvailable(original.Info.EvoChainsAllGens));
        var before = source.Data.ToArray();
        foreach (bool protect in new[] { true, false })
        {
            var result = CustomTools.GetHyperTrainingCandidate(source, protect);
            Assert.NotNull(result);
            var flags = Assert.IsAssignableFrom<IHyperTrain>(result);
            for (int stat = 0; stat < 6; stat++)
            {
                Assert.Equal(source.GetIV(stat), result!.GetIV(stat));
                bool expected = source.GetIV(stat) != 31 && !(protect && stat is 1 or 3 && source.GetIV(stat) <= 2);
                Assert.Equal(expected, flags.IsHyperTrained(stat));
            }
            Assert.Equal(source.CurrentLevel, result!.CurrentLevel);
            Assert.Equal(source.MetLevel, result.MetLevel);
            Assert.Equal(source.PID, result.PID);
            Assert.Equal(source.EncryptionConstant, result.EncryptionConstant);
            Assert.Equal(source.ID32, result.ID32);
            var final = new LegalityAnalysis(result);
            Assert.True(final.Valid, final.Report());
            Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
            Assert.Null(CustomTools.GetHyperTrainingCandidate(result, protect));
        }
        var below = source.Clone();
        if (below.MetLevel < level)
        {
            below.CurrentLevel = (byte)(level - 1);
            below.ResetPartyStats();
            below.RefreshChecksum();
            var belowAnalysis = new LegalityAnalysis(below);
            Assert.True(belowAnalysis.Valid, belowAnalysis.Report());
            if (!below.IsHyperTrainingAvailable(belowAnalysis.Info.EvoChainsAllGens))
                Assert.Null(CustomTools.GetHyperTrainingCandidate(below));
        }
        Assert.Equal(before, source.Data.ToArray());
        Assert.Null(CustomTools.GetHyperTrainingCandidate(new PK5 { Species = 25 }));
        output.WriteLine($"CT-018 legal HT version={version} level={level} protected=True full=True");
    }

    [Theory]
    [InlineData(GameVersion.GP, 100)]
    [InlineData(GameVersion.GE, 100)]
    [InlineData(GameVersion.ZA, 50)]
    public void NativeHyperTrainingBoundaryForLetsGoAndZA(GameVersion version, int threshold)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        PKM search = version == GameVersion.ZA ? new PA9() : new PB7();
        search.Species = 25;
        search.Version = version;
        search.CurrentLevel = 100;
        var encounter = EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
            .First(e => e.Species == 25 && e.Form == 0 && e.LevelMin < threshold &&
                (e is EncounterSlot7b || e is EncounterSlot9a { IsAlpha: false }));
        var source = encounter.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
        var ht = Assert.IsAssignableFrom<IHyperTrain>(source);
        Assert.Equal(search.GetType(), source.GetType());
        Assert.Equal(version, source.Version);
        ht.HyperTrainFlags = 0;
        LevelFixture(source, threshold);
        var original = new LegalityAnalysis(source);
        Assert.True(original.Valid, original.Report());
        Assert.True(source.IsHyperTrainingAvailable(original.Info.EvoChainsAllGens));
        Assert.Equal(threshold, ht.GetHyperTrainMinLevel(original.Info.EvoChainsAllGens, source.Context));

        var below = source.Clone();
        LevelFixture(below, threshold - 1);
        var belowAnalysis = new LegalityAnalysis(below);
        Assert.True(belowAnalysis.Valid, belowAnalysis.Report());
        Assert.False(below.IsHyperTrainingAvailable(belowAnalysis.Info.EvoChainsAllGens));
        Assert.Null(CustomTools.GetHyperTrainingCandidate(below, false));

        // Native RNG fields are never fabricated for this fixture.
        // Retry the native encounter if an exceptionally rare all-perfect roll occurs.
        for (int retry = 0; source.IVTotal == 186 && retry < 16; retry++)
        {
            source = encounter.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
            LevelFixture(source, threshold);
        }
        Assert.NotEqual(186, source.IVTotal);
        original = new LegalityAnalysis(source);
        Assert.True(original.Valid, original.Report());
        var before = source.Data.ToArray();
        var candidate = CustomTools.GetHyperTrainingCandidate(source, false);
        Assert.NotNull(candidate);
        var flags = Assert.IsAssignableFrom<IHyperTrain>(candidate);
        for (int stat = 0; stat < 6; stat++)
        {
            Assert.Equal(source.GetIV(stat), candidate!.GetIV(stat));
            Assert.Equal(source.GetIV(stat) < 31, flags.IsHyperTrained(stat));
        }
        Assert.Equal(source.PID, candidate!.PID);
        Assert.Equal(source.EncryptionConstant, candidate.EncryptionConstant);
        Assert.Equal(source.ID32, candidate.ID32);
        Assert.Equal(source.CurrentLevel, candidate.CurrentLevel);
        Assert.Equal(source.MetLevel, candidate.MetLevel);
        var final = new LegalityAnalysis(candidate);
        Assert.True(final.Valid, final.Report());
        Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
        Assert.Null(CustomTools.GetHyperTrainingCandidate(candidate, false));
        Assert.Equal(before, source.Data.ToArray());
        output.WriteLine($"CT-018D native HT version={version} minimum={threshold} belowRejected=True");

        // Leveling changes game-specific progression fields, independently
        // of Hyper Training. Construct a legal level-up fixture first.
        static void LevelFixture(PKM pk, int level)
        {
            pk.CurrentLevel = (byte)level;
            if (pk is PB7 pb)
                pb.AwakeningMinimum();
            if (pk is PA9 pa)
            {
                var (_, plus) = LearnSource9ZA.GetLearnsetAndPlus(pa.Species, pa.Form);
                pa.SetPlusFlagsEncounter(PersonalTable.ZA[pa.Species, pa.Form], plus, (byte)level);
            }
            pk.ResetPartyStats();
            if (pk is ICombatPower cp)
                cp.ResetCP();
            pk.RefreshChecksum();
        }
    }

    [Fact]
    public void CachedSmogonBuildKeepsIdentityAndRejectsIncompatibleProfiles()
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        APILegality.UseTrainerData = false;
        var save = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(save);
        TrainerSettings.Register(save);
        var generated = save.GetLegalFromSet(new ShowdownSet("Pikachu\nAbility: Static"));
        Assert.Equal(LegalizationResult.Regenerated, generated.Status);
        var source = generated.Created;
        source.EV_HP = source.EV_ATK = source.EV_DEF = source.EV_SPE = source.EV_SPA = source.EV_SPD = 0;
        source.RefreshChecksum();
        var original = new LegalityAnalysis(source);
        Assert.True(original.Valid, original.Report());
        var before = source.Data.ToArray();
        var good = new ShowdownSet("Pikachu\nAbility: Static\nEVs: 252 HP / 252 Def / 4 SpD\nBold Nature\n- Thunderbolt");
        var wrongSpecies = new ShowdownSet("Raichu\nEVs: 252 Atk / 252 Spe\nJolly Nature");
        var wrongAbility = new ShowdownSet("Pikachu\nAbility: Lightning Rod\nEVs: 252 Atk / 252 Spe\nJolly Nature");
        foreach (bool moves in new[] { false, true })
        {
            var result = CustomTools.GetCachedSmogonBuildCandidate(source, [wrongSpecies, wrongAbility, good], moves);
            Assert.NotNull(result);
            Assert.Equal(252, result!.EV_HP);
            Assert.Equal(252, result.EV_DEF);
            Assert.Equal(4, result.EV_SPD);
            Assert.Equal(Nature.Bold, result.StatAlignment);
            for (int stat = 0; stat < 6; stat++)
                Assert.Equal(source.GetIV(stat), result.GetIV(stat));
            Assert.Equal(source.PID, result.PID);
            Assert.Equal(source.EncryptionConstant, result.EncryptionConstant);
            Assert.Equal(source.ID32, result.ID32);
            Assert.Equal(source.Ability, result.Ability);
            Assert.Equal(source.HeldItem, result.HeldItem);
            if (moves)
                Assert.Equal(good.Moves, result.Moves);
            else
                Assert.Equal(source.Moves, result.Moves);
            var final = new LegalityAnalysis(result);
            Assert.True(final.Valid, final.Report());
            Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
            Assert.Null(CustomTools.GetCachedSmogonBuildCandidate(result, [good], moves));
        }
        var fallback = CustomTools.GetCachedSmogonBuildCandidate(source, [], false);
        var rejected = CustomTools.GetCachedSmogonBuildCandidate(source, [wrongSpecies, wrongAbility], false);
        Assert.Equal(fallback is null, rejected is null);
        if (fallback is not null)
            Assert.Equal(fallback.Data.ToArray(), rejected!.Data.ToArray());
        Assert.Equal(before, source.Data.ToArray());
        output.WriteLine("CT-019C cached Smogon profile stats moves identity fallback idempotence");
    }

    [Fact]
    public void HistoricalStaticShinyTogglePreservesExactIVsOrRejects()
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 15;
        var trainer = new SimpleTrainerInfo(GameVersion.E) { OT = "ALMUT", TID16 = 12345, SID16 = 54321, Language = 2 };
        var enc = new EncounterStatic3(384, 70, GameVersion.RSE) { Location = 85 };
        var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted with { Shiny = Shiny.Never });
        var original = new LegalityAnalysis(source);
        Assert.True(original.Valid, original.Report());
        var before = source.Data.ToArray();
        var result = APILegality.TryToggleNativeStaticShiny(source, true, out int searched);
        Assert.InRange(searched, 1, 6);
        if (result is not null)
        {
            Assert.True(result.IsShiny);
            Assert.Equal(source.IV32, ((PK3)result).IV32);
            Assert.Equal(source.ID32, result.ID32);
            Assert.Equal(source.Nature, result.Nature);
            var final = new LegalityAnalysis(result);
            Assert.True(final.Valid);
            Assert.Equal(original.EncounterOriginal, final.EncounterOriginal);
        }
        Assert.Equal(before, source.Data.ToArray());
        Assert.Null(CustomTools.GetAbilityCandidate(source, 1));
        APILegality.Timeout = 0;
        Assert.Null(APILegality.TryToggleNativeStaticShiny(source, true, out _));
        output.WriteLine($"CT-011 native static exact shiny={result is not null} searched={searched}");
    }
}
