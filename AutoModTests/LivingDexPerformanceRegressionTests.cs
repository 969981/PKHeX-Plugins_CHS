using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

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
}
