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
}
