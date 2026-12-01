using System.Linq;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationAbilityRepairTests
{
    [Fact]
    public void NativeAbilityIdRepairPreservesSlotAndIdentityWithoutRng()
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        APILegality.UseTrainerData = false;
        APILegality.MatchRequestedBuild = false;
        APILegality.GameVersionPriority = GameVersionPriorityType.NativeOnly;
        APILegality.Timeout = 30;
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);
        var original = NativeRepairFixture.Create(sav);
        Assert.True(new LegalityAnalysis(original).Valid);
        var input = original.Clone();
        input.Ability = 0;
        input.RefreshChecksum();
        var before = new LegalityAnalysis(input);
        Assert.False(before.Valid);
        var bytes = input.Data.ToArray();
        APILegality.Timeout = 0;
        var direct = AbilityMetadataRepair.TryRepair(input, before);
        Assert.True(direct is not null,
            $"Native local repair rejected: {input.GetType().Name} {input.Version}/{input.Context} slot={input.AbilityNumber} egg={input.IsEgg}/{input.WasEgg} fateful={input.FatefulEncounter} parsed={before.Parsed} encounter={before.EncounterMatch.GetType().Name} {before.Report()}");
        var repaired = sav.LegalizeWithTrashAndTerminator(input, before);
        Assert.True(new LegalityAnalysis(repaired).Valid, new LegalityAnalysis(repaired).Report());
        Assert.Equal(bytes, input.Data.ToArray());
        Assert.Equal(original.Ability, repaired.Ability);
        Assert.Equal(original.AbilityNumber, repaired.AbilityNumber);
        Assert.Equal(original.PID, repaired.PID);
        Assert.Equal(original.EncryptionConstant, repaired.EncryptionConstant);
        Assert.Equal(original.ID32, repaired.ID32);
        Assert.Equal(original.Version, repaired.Version);
        Assert.Equal(original.MetLocation, repaired.MetLocation);
        Assert.Equal(original.MetLevel, repaired.MetLevel);
        Assert.Equal(original.Moves, repaired.Moves);
        Assert.Same(original, sav.LegalizeWithTrashAndTerminator(original));
    }
}
