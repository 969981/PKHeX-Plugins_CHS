using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Trait("Category", "LongRunning")]
public static class LivingDexPerformanceRegressionTests
{
    static LivingDexPerformanceRegressionTests() => TestUtil.InitializePKHeXEnvironment();

    [Fact]
    public static void GenerateLivingEggDex_NoEggGame_ReturnsEmpty()
    {
        var sav = BlankSaveFile.Get(GameVersion.PLA, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        var eggs = sav.GenerateLivingEggDex(sav.Personal).ToArray();
        eggs.Should().BeEmpty("PLA does not support breeding eggs.");
    }

    [Fact]
    public static void GenerateLivingDex_IsOrderedBySpecies()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SL) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = GameData.GetPersonal(GameVersion.SL);

        var dex = trainer.GenerateLivingDex(personal, new LivingDexConfig { IncludeForms = true }).ToArray();
        dex.Should().NotBeEmpty();
        for (int i = 1; i < dex.Length; i++)
            (dex[i - 1].Species <= dex[i].Species).Should().BeTrue();
    }

    [Fact]
    public static void GenerateTransferLivingDex_IsOrderedBySpecies()
    {
        var sav = BlankSaveFile.Get(GameVersion.SW, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var cfg = new LivingDexConfig { IncludeForms = true, TransferVersion = GameVersion.SL };

        var dex = sav.GenerateTransferLivingDex(cfg).ToArray();
        dex.Should().NotBeEmpty();
        for (int i = 1; i < dex.Length; i++)
            (dex[i - 1].Species <= dex[i].Species).Should().BeTrue();
    }

    [Fact]
    public static void GenerateLivingDex_Scarlet_DefaultMode_DoesNotIntroduceWrongSpecies()
    {
        APILegality.Timeout = 15;
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;

        var trainer = new SimpleTrainerInfo(GameVersion.SL) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = GameData.GetPersonal(GameVersion.SL);
        var cfg = new LivingDexConfig { IncludeForms = false, SetShiny = false, SetAlpha = false };

        var generated = trainer.GenerateLivingDex(personal, cfg).ToArray();
        generated.Should().NotBeEmpty();
        generated.Select(z => ((ushort)z.Species, z.Form)).Distinct().Count().Should().Be(generated.Length);
        generated.Length.Should().BeGreaterThanOrEqualTo(690, "default Scarlet living dex should stay close to a full in-game dex");
    }

    [Fact]
    public static void GenerateLivingDex_CallbackCountMatchesEnumerable()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.E) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = GameData.GetPersonal(GameVersion.E);
        var cfg = new LivingDexConfig { IncludeForms = false, SetShiny = false, SetAlpha = false };

        var expected = trainer.GenerateLivingDex(personal, cfg).Count();
        int callbackCount = 0;
        int streamed = trainer.GenerateLivingDex(personal, cfg, _ => callbackCount++);

        streamed.Should().Be(expected);
        callbackCount.Should().Be(expected);
    }
}
