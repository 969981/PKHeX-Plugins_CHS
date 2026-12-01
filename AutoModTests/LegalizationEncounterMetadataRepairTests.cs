using System.Linq;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationEncounterMetadataRepairTests
{
    [Fact]
    public void RepairTemplateOnlyOmitsLocationAndLevelWhenRequested()
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var pk = new PK9 { Species = (ushort)Species.Pikachu, Version = GameVersion.SL, MetLocation = 65535, MetLevel = 0 };
        var normal = new RegenSet(pk);
        var repair = new RegenSet(pk, preserveMetData: false);
        Assert.True(normal.TryGetBatchValue("MetLocation", out _));
        Assert.True(normal.TryGetBatchValue("MetLevel", out _));
        Assert.False(repair.TryGetBatchValue("MetLocation", out _));
        Assert.False(repair.TryGetBatchValue("MetLevel", out _));
        Assert.Equal(normal.VersionFilters.Select(x => x.PropertyValue), repair.VersionFilters.Select(x => x.PropertyValue));
        Assert.Equal(normal.Extra.Ball, repair.Extra.Ball);
        Assert.Equal(normal.Extra.ShinyType, repair.Extra.ShinyType);
        Assert.True(repair.TryGetBatchValue("MetDate", out _) == normal.TryGetBatchValue("MetDate", out _));
    }

    [Fact]
    public void MetadataRankingKeepsDetachedFallbackAndPrefersOneField()
    {
        var input = new PK9 { Species = (ushort)Species.Pikachu, Version = GameVersion.SL, MetLocation = 100, MetLevel = 5 };
        var ranking = new MetRepairCandidateRanking(input);
        var trial = RepairEntityClone.CopyDecoded(input);
        trial.MetLocation = 200;
        trial.MetLevel = 10;
        Assert.Null(ranking.ConsiderVerified(trial)); // two-field fallback, not terminal
        Assert.True(ranking.HasCandidate);
        trial.MetLocation = 300;
        Assert.Equal((ushort)200, ranking.GetBest()!.MetLocation);
        Assert.Null(ranking.ConsiderVerified(trial)); // tied cost, first wins
        trial.MetLevel = input.MetLevel;
        var winner = ranking.ConsiderVerified(trial);
        Assert.NotNull(winner);
        Assert.Equal((ushort)300, winner!.MetLocation);
        Assert.Equal(input.MetLevel, winner.MetLevel);
        winner.MetLocation = 400;
        Assert.Equal((ushort)300, ranking.GetBest()!.MetLocation);
        Assert.Equal((ushort)100, input.MetLocation);
    }

    [Theory]
    [InlineData("location")]
    [InlineData("level")]
    [InlineData("both")]
    public void LocalRepairPreservesNativeStaticIdentity(string fault)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        var sav = BlankSaveFile.Get(GameVersion.E, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var trainer = new SimpleTrainerInfo(GameVersion.E) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
        var encounter = new EncounterStatic3((ushort)Species.Rayquaza, 70, GameVersion.RSE) { Location = 85 };
        var original = encounter.ConvertToPKM(trainer, EncounterCriteria.Unrestricted with { Shiny = Shiny.Never });
        Assert.True(new LegalityAnalysis(original).Valid, new LegalityAnalysis(original).Report());
        var input = original.Clone();
        if (fault != "level") input.MetLocation = 255;
        if (fault != "location") input.MetLevel = 1;
        input.RefreshChecksum();
        var before = new LegalityAnalysis(input);
        Assert.False(before.Valid);
        var bytes = input.Data.ToArray();
        APILegality.Timeout = 0;
        var repaired = sav.LegalizeWithTrashAndTerminator(input, before);
        Assert.True(new LegalityAnalysis(repaired).Valid, new LegalityAnalysis(repaired).Report());
        Assert.Equal(bytes, input.Data.ToArray());
        Assert.Equal(original.PID, repaired.PID);
        Assert.Equal(original.EncryptionConstant, repaired.EncryptionConstant);
        Assert.Equal(original.ID32, repaired.ID32);
        Assert.Equal(original.Version, repaired.Version);
        Assert.Equal(original.MetLocation, repaired.MetLocation);
        Assert.Equal(original.MetLevel, repaired.MetLevel);
        Assert.Equal(original.Moves, repaired.Moves);
        Assert.Equal(original.IV_HP, repaired.IV_HP);
        Assert.Equal(original.IV_ATK, repaired.IV_ATK);
        Assert.Equal(original.IV_DEF, repaired.IV_DEF);
        Assert.Equal(original.IV_SPE, repaired.IV_SPE);
        Assert.Equal(original.IV_SPA, repaired.IV_SPA);
        Assert.Equal(original.IV_SPD, repaired.IV_SPD);
    }
}
