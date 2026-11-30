using System;
using System.IO;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public static class ProtectedSlotImportTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public static void BatchImportSkipsActualBattleTeamSlot(bool overwrite)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        APILegality.UseTrainerData = false;
        var save = (SAV8SWSH)BlankSaveFile.Get(GameVersion.SW, "ALM");
        RecentTrainerCache.SetRecentTrainer(save);
        TrainerSettings.Register(save);
        var existing = EntityBlank.GetBlank(save);
        existing.Species = (ushort)Species.Bulbasaur;
        save.SetBoxSlotAtIndex(existing, 0);
        save.TeamIndexes.ClearBattleTeams();
        save.TeamIndexes.TeamSlots[0] = 0;
        save.TeamIndexes.SetIsTeamLocked(0, true);
        Assert.True(save.IsBoxSlotOverwriteProtected(0));
        var before = FirstSlotBytes(save);
        var template = new RegenTemplate(new ShowdownSet("Pikachu"), save.Generation);
        var result = save.ImportToExisting(new[] { template }, save.BoxData, out var invalid, out var timeout, overwrite: overwrite);
        Assert.Equal(AutoModErrorCode.None, result);
        Assert.Empty(invalid);
        Assert.Empty(timeout);
        Assert.Equal(before, FirstSlotBytes(save));
        var written = save.GetBoxSlotAtIndex(1);
        Assert.Equal((ushort)Species.Pikachu, written.Species);
        Assert.True(new LegalityAnalysis(written).Valid);
    }
    [Theory]
    [InlineData(GameVersion.D, GameVersion.P, true)]
    [InlineData(GameVersion.HG, GameVersion.SS, true)]
    [InlineData(GameVersion.B, GameVersion.W, true)]
    [InlineData(GameVersion.B2, GameVersion.W2, true)]
    [InlineData(GameVersion.X, GameVersion.Y, true)]
    [InlineData(GameVersion.OR, GameVersion.AS, true)]
    [InlineData(GameVersion.SN, GameVersion.MN, true)]
    [InlineData(GameVersion.US, GameVersion.UM, true)]
    [InlineData(GameVersion.Pt, GameVersion.Pt, true)]
    [InlineData(GameVersion.B, GameVersion.B2, false)]
    [InlineData(GameVersion.SN, GameVersion.US, false)]
    [InlineData(GameVersion.Any, GameVersion.Any, false)]
    public static void CustomToolsRecognizesHistoricalPairs(GameVersion left, GameVersion right, bool expected)
    {
        Assert.Equal(expected, AutoModPlugins.CustomTools.IsSameVersionPair(left, right));
        Assert.Equal(expected, AutoModPlugins.CustomTools.IsSameVersionPair(right, left));
    }

    [Fact]
    public static void BoxRepairAndOTRespectLockedBattleTeamSlots()
    {
        var save = (SAV8SWSH)BlankSaveFile.Get(GameVersion.SW, "ALM");
        var existing = EntityBlank.GetBlank(save);
        existing.Species = (ushort)Species.Bulbasaur;
        existing.RefreshChecksum();
        save.SetBoxSlotAtIndex(existing, 0);
        save.TeamIndexes.ClearBattleTeams();
        save.TeamIndexes.TeamSlots[0] = 0;
        save.TeamIndexes.SetIsTeamLocked(0, true);
        Assert.True(save.IsBoxSlotOverwriteProtected(0));
        var before = FirstSlotBytes(save);

        Assert.Equal(0, save.LegalizeBox(0));
        var result = AutoModPlugins.CustomTools.ReplaceAllPokemonOT(save,
            new AutoModPlugins.CustomTools.TrainerData
            {
                OT = "Other", TID16 = 123, SID16 = 456, Language = save.Language, Gender = save.Gender
            });
        Assert.Equal(0, result.successCount);
        Assert.Equal(1, result.protectedCount);
        Assert.Equal(before, FirstSlotBytes(save));
    }

    [Fact]
    public static void CustomToolsTrainerFilesPreferExactVersionAndSkipCorruptNewest()
    {
        var save = BlankSaveFile.Get(GameVersion.SL, "Fallback");
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            void Write(string name, GameVersion version, string ot, int age)
            {
                var pk = save.BlankPKM;
                pk.Species = (ushort)Species.Pikachu;
                pk.Version = version;
                pk.Language = save.Language;
                pk.OriginalTrainerName = ot;
                pk.RefreshChecksum();
                var data = new byte[pk.SIZE_STORED];
                pk.WriteDecryptedDataStored(data);
                var path = Path.Combine(dir, name);
                File.WriteAllBytes(path, data);
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-age));
            }
            Write("exact.pk9", GameVersion.SL, "Exact", 30);
            Write("pair.pk9", GameVersion.VL, "Pair", 10);
            Write("other.pk9", GameVersion.SW, "Other", 5);
            File.WriteAllBytes(Path.Combine(dir, "corrupt.pk9"), [1, 2, 3]);
            var result = AutoModPlugins.CustomTools.GetTrainerDataFromFolder(save, dir);
            Assert.Equal("Exact", result.Data?.OT);
            Assert.Equal(Path.Combine(dir, "exact.pk9"), result.SourceFile);
            File.Delete(Path.Combine(dir, "exact.pk9"));
            result = AutoModPlugins.CustomTools.GetTrainerDataFromFolder(save, dir);
            Assert.Equal("Pair", result.Data?.OT);
            File.Delete(Path.Combine(dir, "pair.pk9"));
            result = AutoModPlugins.CustomTools.GetTrainerDataFromFolder(save, dir);
            Assert.Equal(save.OT, result.Data?.OT);
            Assert.Null(result.SourceFile);
            Assert.NotNull(result.Warning);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Theory]
    [InlineData(GameVersion.D)]
    [InlineData(GameVersion.B)]
    [InlineData(GameVersion.X)]
    public static void CustomToolsNativeOTEncodingRoundTrips(GameVersion version)
    {
        var save = BlankSaveFile.Get(version, "ALM");
        var pk = save.BlankPKM;
        pk.Language = 2;
        AutoModPlugins.CustomTools.ClearOTTrash(pk, "Alice");
        Assert.Equal("Alice", pk.OriginalTrainerName);
    }

    [Fact]
    public static void CustomToolsMoveRepairWorksWithGenerationBudgetZero()
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        APILegality.UseTrainerData = false;
        var save = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(save);
        TrainerSettings.Register(save);
        var generated = save.GetLegalFromSet(new ShowdownSet("Pikachu"));
        Assert.Equal(LegalizationResult.Regenerated, generated.Status);
        var original = generated.Created;
        Assert.True(new LegalityAnalysis(original).Valid);
        var broken = original.Clone();
        broken.SetMoves([0, 0, 0, 0]);
        broken.RefreshChecksum();
        Assert.False(new LegalityAnalysis(broken).Valid);
        APILegality.Timeout = 0;
        var repaired = save.LegalizeWithTrashAndTerminator(broken);
        Assert.True(new LegalityAnalysis(repaired).Valid);
        Assert.Equal(original.PID, repaired.PID);
        Assert.Equal(original.EncryptionConstant, repaired.EncryptionConstant);
        Assert.Equal(original.OriginalTrainerName, repaired.OriginalTrainerName);
        Assert.Equal(original.CurrentLevel, repaired.CurrentLevel);
        Assert.Equal((ushort)0, broken.Move1);
    }

    [Fact]
    public static void CustomToolsMoveActionsDoNotWriteProtectedSlots()
    {
        var save = (SAV8SWSH)BlankSaveFile.Get(GameVersion.SW, "ALM");
        var pk = save.BlankPKM;
        pk.Species = (ushort)Species.Pikachu;
        pk.RefreshChecksum();
        save.SetBoxSlotAtIndex(pk, 0);
        save.TeamIndexes.ClearBattleTeams();
        save.TeamIndexes.TeamSlots[0] = 0;
        save.TeamIndexes.SetIsTeamLocked(0, true);
        var before = FirstSlotBytes(save);
        Assert.Equal(0, AutoModPlugins.CustomTools.SetRecommendedMovesForBoxes(save));
        Assert.Equal(0, AutoModPlugins.CustomTools.SetAllRelearnMovesForBoxes(save));
        Assert.Equal(before, FirstSlotBytes(save));
    }

    [Fact]
    public static void CustomToolsRibbonProfileDoesNotWriteProtectedSlots()
    {
        var save = (SAV8SWSH)BlankSaveFile.Get(GameVersion.SW, "ALM");
        var pk = save.BlankPKM;
        pk.Species = (ushort)Species.Pikachu;
        pk.RefreshChecksum();
        save.SetBoxSlotAtIndex(pk, 0);
        save.TeamIndexes.ClearBattleTeams();
        save.TeamIndexes.TeamSlots[0] = 0;
        save.TeamIndexes.SetIsTeamLocked(0, true);
        Assert.True(save.IsBoxSlotOverwriteProtected(0));
        var before = FirstSlotBytes(save);
        Assert.Equal(0, AutoModPlugins.CustomTools.ApplyRibbonProfileToBoxes(save,
            new AutoModPlugins.CustomTools.RibbonBatchOptions(true, true, true)));
        Assert.Equal(before, FirstSlotBytes(save));
    }

    [Fact]
    public static void CustomToolsRibbonProfilePreservesInvalidSourceOnFailure()
    {
        var save = BlankSaveFile.Get(GameVersion.SW, "ALM");
        var pk = save.BlankPKM;
        pk.Species = (ushort)Species.Pikachu;
        pk.RefreshChecksum();
        Assert.False(new LegalityAnalysis(pk).Valid);
        var before = pk.Data.ToArray();
        var result = AutoModPlugins.CustomTools.ApplyRibbonBatchProfile(pk, save,
            new AutoModPlugins.CustomTools.RibbonBatchOptions(true, false, false));
        Assert.Equal(before, pk.Data.ToArray());
        Assert.True(ReferenceEquals(pk, result) || new LegalityAnalysis(result).Valid);
    }

    [Fact]
    public static void CustomToolsNativeGen4ExactIdentityRepairPreservesEncounterAndIVs()
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 15;
        var enc = new EncounterStatic4(GameVersion.HGSS)
        {
            Species = 150, Level = 70, Location = 199, GroundTile = GroundTileAllowed.Cave
        };
        uint state = 0x12345678;
        uint pid = ClassicEraRNG.GetSequentialPID(ref state);
        uint iv = ClassicEraRNG.GetSequentialIVs(ref state);
        const ushort tid = 12345;
        ushort sid = (ushort)(tid ^ (pid >> 16) ^ (pid & 0xFFFF));
        var oldTrainer = new SimpleTrainerInfo(GameVersion.HG) { OT = "ALMUT", TID16 = tid, SID16 = sid };
        var criteria = EncounterCriteria.Unrestricted with
        {
            Nature = (Nature)(pid % 25), Shiny = Shiny.Always,
            IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
            IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
            IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
        };
        var source = APILegality.TryGenerateGen4StaticMethod1Exact(enc, oldTrainer, criteria, out _);
        Assert.NotNull(source);
        var target = new SimpleTrainerInfo(GameVersion.HG)
        {
            OT = "Alice", TID16 = (ushort)(tid ^ 1), SID16 = (ushort)(sid ^ 1)
        };
        var candidate = source!.Clone();
        candidate.OriginalTrainerName = target.OT;
        candidate.TID16 = target.TID16;
        candidate.SID16 = target.SID16;
        candidate.RefreshChecksum();
        var original = source.Data.ToArray();
        var repaired = APILegality.TryRepairNativeHistoricalOT(source, candidate, target, out int searched);
        Assert.NotNull(repaired);
        Assert.InRange(searched, 1, 6);
        Assert.True(new LegalityAnalysis(repaired!).Valid);
        Assert.Equal(target.ID32, repaired!.ID32);
        Assert.Equal(target.OT, repaired.OriginalTrainerName);
        Assert.Equal(source.Nature, repaired.Nature);
        Assert.Equal(source.IsShiny, repaired.IsShiny);
        Assert.Equal(source.MetLocation, repaired.MetLocation);
        Assert.Equal(source.Moves, repaired.Moves);
        Assert.Equal(source.IV32, ((PK4)repaired).IV32);
        Assert.Equal(original, source.Data.ToArray());

        APILegality.Timeout = 0;
        Assert.Null(APILegality.TryRepairNativeHistoricalOT(source, candidate, target, out _));
    }

    [Theory]
    [InlineData(GameVersion.E, 384, 85)]
    [InlineData(GameVersion.FR, 150, 141)]
    public static void CustomToolsGen3NativeStaticDifferentXorAudit(GameVersion version, ushort species, byte location)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 15;
        var oldTrainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
        var enc = new EncounterStatic3(species, 70, version == GameVersion.E ? GameVersion.RSE : GameVersion.FRLG)
        {
            Location = location
        };
        var source = enc.ConvertToPKM(oldTrainer, EncounterCriteria.Unrestricted with { Shiny = Shiny.Never });
        Assert.True(new LegalityAnalysis(source).Valid);
        Assert.Equal(PIDType.Method_1, MethodFinder.Analyze(source).Type);
        var bytes = source.Data.ToArray();
        int accepted = 0, rejected = 0, distinctXor = 0, maxStates = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 64; i++)
        {
            ushort xor = (ushort)(i * 997);
            var target = new SimpleTrainerInfo(version)
            {
                OT = "Alice", TID16 = 13579, SID16 = (ushort)(13579 ^ xor), Language = source.Language
            };
            if (xor != (source.TID16 ^ source.SID16))
                distinctXor++;
            var candidate = source.Clone();
            candidate.OriginalTrainerName = target.OT;
            candidate.TID16 = target.TID16;
            candidate.SID16 = target.SID16;
            candidate.RefreshChecksum();
            var result = APILegality.TryRepairNativeHistoricalOT(source, candidate, target, out int searched);
            maxStates = Math.Max(maxStates, searched);
            Assert.InRange(searched, 1, 6);
            if (result is null)
            {
                rejected++;
                continue;
            }
            accepted++;
            Assert.True(new LegalityAnalysis(result).Valid);
            Assert.Equal(target.ID32, result.ID32);
            Assert.Equal(source.IV32, ((PK3)result).IV32);
            Assert.Equal(source.Nature, result.Nature);
            Assert.Equal(source.IsShiny, result.IsShiny);
            Assert.Equal(source.Moves, result.Moves);
            Assert.Equal(source.MetLocation, result.MetLocation);
            Assert.Equal(source.Version, result.Version);
        }
        Assert.Equal(64, accepted + rejected);
        Assert.True(accepted > 0);
        Assert.True(distinctXor >= 63);
        Assert.Equal(bytes, source.Data.ToArray());
        Console.WriteLine($"CT-006 Gen3 species={species} cases=64 differentXor={distinctXor} accepted={accepted} rejected={rejected} maxStates={maxStates} elapsedMs={watch.Elapsed.TotalMilliseconds:F3}");
    }

    private static byte[] FirstSlotBytes(SaveFile save)
    {
        byte[] box = save.GetBoxBinary(0);
        return box[..(box.Length / save.BoxSlotCount)];
    }
}
