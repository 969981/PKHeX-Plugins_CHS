using System.Linq;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public static class UpstreamEncounterRegressionTests
{
    [Fact]
    public static void Seed64CoreSignatureIsSupported() => Assert.True(Seed64Compatibility.IsSupported);

    [Theory]
    [InlineData(GameVersion.SW, GameVersion.SW, "Celebi\nAbility: Natural Cure\nLevel: 50\nDynamax Level: 10\nQuirky Nature\nBall: Cherish Ball\nLanguage: French\n~=Location=59995\n.Version=SW\n~=Generation=8\nIVs: 20 Def / 20 SpD / 20 Spe\n- Leech Seed\n- Recover\n- Heal Bell\n- Safeguard")]
    [InlineData(GameVersion.SL, GameVersion.GO, "Electrode-Hisui\nAbility: Static\nLevel: 25\nTera Type: Electric\nDocile Nature\n~=Location=30012\n~=Version=GO\n.Version=GO\nIVs: 1 HP / 21 Atk / 17 Def / 21 SpA / 17 SpD / 23 Spe\n- Screech\n- Charge Beam\n- Swift\n- Electro Ball")]
    [InlineData(GameVersion.SL, GameVersion.GO, "Weezing-Galar (F)\nAbility: Neutralizing Gas\nLevel: 38\nTera Type: Poison\nGentle Nature\n~=Location=30012\n~=Version=GO\n.Version=GO\nIVs: 29 Atk / 27 Def / 29 SpA / 27 SpD / 26 Spe\n- Fairy Wind\n- Self-Destruct\n- Sludge Bomb\n- Toxic")]
    [InlineData(GameVersion.SL, GameVersion.GO, "Gimmighoul-Roaming\nAbility: Run Away\nLevel: 14\nTera Type: Ghost\nLax Nature\n~=Location=30012\n~=Version=GO\n.Version=GO\nIVs: 7 HP / 25 Atk / 15 Def / 25 SpA / 15 SpD / 26 Spe\n- Tackle\n- Astonish")]
    public static void UpstreamEncounterRemainsLegal(GameVersion destination, GameVersion origin, string text)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        APILegality.AllowBatchCommands = true;
        APILegality.UseTrainerData = false;
        APILegality.ForceLevel100for50 = false;
        var save = BlankSaveFile.Get(destination, "ALM");
        RecentTrainerCache.SetRecentTrainer(save);
        TrainerSettings.Register(save);
        var template = new RegenTemplate(new ShowdownSet(text), save.Generation);
        var result = save.GetLegalFromSet(template);
        var analysis = new LegalityAnalysis(result.Created);
        var cards = template.Species == (ushort)Species.Celebi
            ? string.Join("; ", EncounterEvent.MGDB_G8.Where(g => g.Species == template.Species)
                .Select(g => $"Card={g.CardID}, Location={g.Location}, Version={g.Version}, Level={g.Level}, French={g.CanHaveLanguage((int)LanguageID.French)}"))
            : string.Empty;
        Assert.True(analysis.Valid, $"Status={result.Status}; Core={typeof(PKM).Assembly.GetName().Version}; Level={template.Level}; Cards=[{cards}]; {analysis.Report()}");
        Assert.Equal(origin, result.Created.Version);
        Assert.Equal(template.Species, result.Created.Species);
        Assert.Equal(template.Form, result.Created.Form);
        if (template.Species == (ushort)Species.Celebi)
        {
            Assert.Equal((int)LanguageID.French, result.Created.Language);
            Assert.Equal(59995, (int)result.Created.MetLocation);
            Assert.Equal(50, (int)result.Created.CurrentLevel);
        }
    }

    [Theory]
    [InlineData(9018, 172, 171)]
    [InlineData(9019, 101, 145)]
    [InlineData(9020, 239, 79)]
    public static void NativeWa8HomeGiftPreservesSize(int cardId, int height, int weight)
    {
        var gift = EncounterEvent.MGDB_G8A.First(g => g.CardID == cardId && g.IsEntity);
        Assert.True(gift.IsHOMEGift);
        var trainer = new SimpleTrainerInfo(GameVersion.PLA) { OT = "ALM", Language = (int)LanguageID.Japanese };
        var pk = gift.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
        Assert.Equal(height, (int)pk.HeightScalar);
        Assert.Equal(weight, (int)pk.WeightScalar);
        pk.ApplyHeightWeight(gift);
        Assert.Equal(height, (int)pk.HeightScalar);
        Assert.Equal(weight, (int)pk.WeightScalar);
        Assert.Equal(height, (int)pk.Scale);
    }

    [Theory]
    [InlineData(GameVersion.RD)]
    [InlineData(GameVersion.GD)]
    public static void EarlyGenerationTrainerAndLegality(GameVersion version)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        APILegality.UseTrainerData = true;
        APILegality.GameVersionPriority = GameVersionPriorityType.NativeOnly;
        var save = BlankSaveFile.Get(version, "CINDY");
        TrainerSettings.Register(save);
        RecentTrainerCache.SetRecentTrainer(save);
        var result = save.GetLegalFromSet(new ShowdownSet("Pikachu"));
        var analysis = new LegalityAnalysis(result.Created);
        Assert.True(analysis.Valid, $"Status={result.Status}; {analysis.Report()}");
        Assert.Equal(save.OT, result.Created.OriginalTrainerName);
        Assert.Equal(save.Language, result.Created.Language);
    }
}
