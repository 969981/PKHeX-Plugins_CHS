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

    private static byte[] FirstSlotBytes(SaveFile save)
    {
        byte[] box = save.GetBoxBinary(0);
        return box[..(box.Length / save.BoxSlotCount)];
    }
}
