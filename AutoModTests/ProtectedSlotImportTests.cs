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

    private static byte[] FirstSlotBytes(SaveFile save)
    {
        byte[] box = save.GetBoxBinary(0);
        return box[..(box.Length / save.BoxSlotCount)];
    }
}
