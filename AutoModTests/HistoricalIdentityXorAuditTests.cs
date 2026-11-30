using System;
using System.Diagnostics;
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
        int accepted = 0, maxStates = 0;
        var watch = Stopwatch.StartNew();
        uint pidXor = (source.PID >> 16) ^ (source.PID & 0xFFFF);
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
            var result = APILegality.TryRepairNativeHistoricalOT(source, candidate, trainer, out int searched);
            maxStates = Math.Max(maxStates, searched);
            Assert.NotNull(result);
            Assert.Equal(source.PID, result!.PID);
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
        output.WriteLine($"CT-006 wild fixture={name} method={method} accepted={accepted}/8 maxStates={maxStates} elapsedMs={watch.Elapsed.TotalMilliseconds:F3}");
    }
}
