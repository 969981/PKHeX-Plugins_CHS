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
    [InlineData(GameVersion.SW, GameVersion.SW, "- Shadow Ball")]
    [InlineData(GameVersion.SW, GameVersion.SW, "Celebi\nAbility: Natural Cure\nLevel: 50\nDynamax Level: 10\nQuirky Nature\nBall: Cherish Ball\nLanguage: French\n~=Location=59995\n.Version=SW\n~=Generation=8\nIVs: 20 Def / 20 SpD / 20 Spe\n- Leech Seed\n- Recover\n- Heal Bell\n- Safeguard")]
    [InlineData(GameVersion.SL, GameVersion.GO, "- Swords Dance")]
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
        var save = BlankSaveFile.Get(destination, "ALM");
        RecentTrainerCache.SetRecentTrainer(save);
        TrainerSettings.Register(save);
        var result = save.GetLegalFromSet(new RegenTemplate(new ShowdownSet(text)));
        var analysis = new LegalityAnalysis(result.Created);
        Assert.True(analysis.Valid, $"Status={result.Status}; {analysis.Report()}");
        Assert.Equal(origin, result.Created.Version);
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
