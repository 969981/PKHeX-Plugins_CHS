using System;
using System.Threading;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public static class LegalizationHardeningTests
{
    private static SaveFile CreateSave()
    {
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        APILegality.UseTrainerData = false;
        APILegality.ForceLevel100for50 = false;
        var save = BlankSaveFile.Get(GameVersion.SW, "ALM");
        RecentTrainerCache.SetRecentTrainer(save);
        TrainerSettings.Register(save);
        return save;
    }

    [Theory]
    [InlineData("Pikachu", false)]
    [InlineData("Egg (Grookey) (M)\nAbility: Overgrow\nLax Nature\nBall: Poke Ball\nEgg: Yes\nShiny: No\n~=Version=SW\n- Scratch\n- Growl", true)]
    public static void SyncAndAsyncTemplateDispatchAgree(string text, bool egg)
    {
        using var scope = APILegality.EnterSettingsScope();
        var save = CreateSave();
        var set = new RegenTemplate(new ShowdownSet(text), save.Generation);
        var sync = save.GetLegalFromTemplateTimeout(EntityBlank.GetBlank(save), set);
        var asyncResult = save.GetLegalFromTemplateTimeoutAsync(EntityBlank.GetBlank(save),
            new RegenTemplate(new ShowdownSet(text), save.Generation)).GetAwaiter().GetResult();
        foreach (var r in new[] { sync, asyncResult })
        {
            Assert.Equal(LegalizationResult.Regenerated, r.Status);
            Assert.Null(r.Failure);
            Assert.Equal(set.Species, r.Created.Species);
            Assert.Equal(egg, r.Created.IsEgg);
            Assert.True(new LegalityAnalysis(r.Created).Valid);
        }
    }

    [Fact]
    public static void CancelledInvocationDoesNotStartGeneration()
    {
        using var scope = APILegality.EnterSettingsScope();
        var save = CreateSave();
        var set = new RegenTemplate(new ShowdownSet("Pikachu"), save.Generation);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => save.GetLegalFromSet(set, cts.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => save.GetLegalFromSetAsync(set, cts.Token).GetAwaiter().GetResult());
        // A cancelled call cannot poison a subsequent independent invocation.
        var next = save.GetLegalFromSet(set);
        Assert.Equal(LegalizationResult.Regenerated, next.Status);
        Assert.True(new LegalityAnalysis(next.Created).Valid);
    }

    [Theory]
    [InlineData("Pikachu")]
    [InlineData("Egg (Grookey)\nEgg: Yes")]
    public static void ZeroBudgetNeverReturnsRegenerated(string text)
    {
        using var scope = APILegality.EnterSettingsScope();
        var save = CreateSave();
        APILegality.Timeout = 0;
        var set = new RegenTemplate(new ShowdownSet(text), save.Generation);
        var result = save.GetLegalFromTemplateTimeout(EntityBlank.GetBlank(save), set);
        Assert.Equal(LegalizationResult.Timeout, result.Status);
        var other = save.GetLegalFromTemplateTimeoutAsync(EntityBlank.GetBlank(save), set).GetAwaiter().GetResult();
        Assert.Equal(LegalizationResult.Timeout, other.Status);
        Assert.Equal("DeadlineExceeded", result.Failure?.Code);
        Assert.Equal("Preparation", result.Failure?.Stage);
        Assert.Equal("DeadlineExceeded", other.Failure?.Code);
    }
    [Fact]
    public static void ClassicFastPathsRespectActiveCancellation()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        var save = BlankSaveFile.Get(GameVersion.R, "ALM");
        RecentTrainerCache.SetRecentTrainer(save);
        var channel = new EncounterGift3((ushort)Species.Jirachi, 5, GameVersion.RS, false, met: 0)
        {
            Moves = new(273, 93, 156, 0), Method = PIDType.Channel, TID16 = 40122,
            Shiny = Shiny.Random, OriginalTrainerName = "CHANNEL", OriginalTrainerGender = GiftGender3.RandAlgo,
        };
        var wish = new EncounterGift3((ushort)Species.Jirachi, 5, GameVersion.R)
        {
            Moves = new(273, 93, 156, 0), Method = PIDType.BACD_R, ID32 = Wishmkr.TrainerID,
            Shiny = Shiny.Random, OriginalTrainerName = "WISHMKR", OriginalTrainerGender = GiftGender3.Only0,
            Language = (int)LanguageID.English,
        };
        var egg = new EncounterEgg3((ushort)Species.Pikachu, GameVersion.R);
        var criteria = EncounterCriteria.Unrestricted with { Shiny = Shiny.Always };
        using var cts = new CancellationTokenSource();
        using (APILegality.EnterSearchBudget(15, cts.Token))
        {
            cts.Cancel();
            Assert.ThrowsAny<OperationCanceledException>(() => APILegality.TryGenerateClassicChannelShiny(channel, save, criteria, out _));
            Assert.ThrowsAny<OperationCanceledException>(() => APILegality.TryGenerateClassicWishmkrShiny(wish, save, criteria, out _));
            Assert.ThrowsAny<OperationCanceledException>(() => APILegality.TryGenerateClassicShinyEgg(egg, save, criteria, out _));
        }
        var next = APILegality.TryGenerateClassicWishmkrShiny(wish, save, criteria with { Nature = Nature.Timid }, out _);
        Assert.NotNull(next);
        Assert.Equal(Nature.Timid, next!.Nature);
        Assert.True(new LegalityAnalysis(next).Valid);
    }

    [Fact]
    public static void AsyncBudgetIsCapturedBeforeScheduling()
    {
        using var scope = APILegality.EnterSettingsScope();
        var save = CreateSave();
        APILegality.Timeout = 0;
        var set = new RegenTemplate(new ShowdownSet("Pikachu"), save.Generation);
        var pending = save.GetLegalFromSetAsync(set);
        APILegality.Timeout = 15;
        var result = pending.GetAwaiter().GetResult();
        Assert.Equal(LegalizationResult.Timeout, result.Status);
        Assert.Equal("DeadlineExceeded", result.Failure?.Code);
        Assert.Equal(15, APILegality.Timeout);
        var next = save.GetLegalFromSet(new RegenTemplate(new ShowdownSet("Pikachu"), save.Generation));
        Assert.Equal(LegalizationResult.Regenerated, next.Status);
        Assert.Null(next.Failure);
    }
}
