using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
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
    public static void GenerateLivingDex_PerformanceFastPathPreservesOutputAndDiagnostics()
    {
        using var settings = APILegality.EnterSettingsScope();
        APILegality.UseTrainerData = false;
        APILegality.SetAllLegalRibbons = false;
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new LimitedPersonalTable(GameData.GetPersonal(GameVersion.SW), 25, species => species == 25);
        var cfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            UseRecommendedBattleBuild = true,
            CustomShowdownSets = "Pikachu\nTimid Nature\n\nPikachu\nBold Nature",
        };

        var list = trainer.GenerateLivingDex(personal, cfg).ToArray();
        var counted = new List<PKM>();
        int count = trainer.GenerateLivingDex(personal, cfg, counted.Add);
        var audited = new List<PKM>();
        var summary = trainer.GenerateLivingDex(personal, cfg, audited.Add, CancellationToken.None);

        list.Should().ContainSingle();
        count.Should().Be(1);
        summary.Generated.Should().Be(1);
        summary.Configuration.Should().NotBeNull();
        summary.TargetResults.Should().ContainSingle();
        summary.TargetResults[0].Succeeded.Should().BeTrue();
        summary.TargetResults[0].FinalLegalityReport.Should().NotBeNullOrWhiteSpace();
        summary.FailedTargets.Should().BeEmpty();
        list.Concat(counted).Concat(audited).Should().OnlyContain(pk =>
            pk.Species == 25 && pk.Form == 0 && pk.StatAlignment == Nature.Timid &&
            new LegalityAnalysis(pk).Valid);
    }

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

    [Fact]
    public static void GenerateLivingDex_ReportsProgressFromMultipleWorkers()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.E) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new LimitedPersonalTable(GameData.GetPersonal(GameVersion.E), 16);
        var workerThreads = new ConcurrentDictionary<int, byte>();

        var report = trainer.GenerateLivingDex(
            personal,
            new LivingDexConfig { IncludeForms = false, SetShiny = false, SetAlpha = false },
            _ => { },
            progress =>
            {
                workerThreads.TryAdd(Environment.CurrentManagedThreadId, 0);
                Thread.Sleep(20);
            },
            CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        report.Generated.Should().BeGreaterThan(0);
        workerThreads.Count.Should().BeGreaterThan(1,
            "Living Dex progress should be reported by multiple workers so a full run does not process every species serially");
    }

    [Fact]
    public static void GenerateLivingDex_StreamsEntriesInNationalDexOrder()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.E) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new DelayedPersonalTable(
            new LimitedPersonalTable(GameData.GetPersonal(GameVersion.E), 16),
            delayedSpecies: 1,
            delayMilliseconds: 250);
        var streamed = new List<PKM>();

        var report = trainer.GenerateLivingDex(
            personal,
            new LivingDexConfig { IncludeForms = false, SetShiny = false, SetAlpha = false },
            streamed.Add,
            CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        streamed.Should().NotBeEmpty();
        streamed.Select(pk => pk.Species).Should().BeInAscendingOrder(
            "parallel workers may finish out of order, but box streaming must follow National Dex order");
    }

    [Fact]
    public static void GenerateLivingDex_UsesConfiguredTrainerDataWhenUsingTrainerData()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.UseTrainerData = true;

        var language = LanguageID.English;
        // Isolate the trainer-data lookup so the regression verifies the configured
        // DefaultOT/TID/SID fallback rather than a trainer sample from the test host.
        TrainerSettings.Clear();
        TrainerSettings.DefaultOT = "配置训练家";
        TrainerSettings.DefaultTID16 = 28901;
        TrainerSettings.DefaultSID16 = 47090;

        try
        {
            var trainer = new SimpleTrainerInfo(GameVersion.VL)
            {
                OT = "ALMUT",
                Language = (int)LanguageID.English,
                TID16 = 1111,
                SID16 = 2222,
            };
            // Deliberately make the current cache/save different. The generated
            // origin data must follow the configured trainer data.
            RecentTrainerCache.SetRecentTrainer(new SimpleTrainerInfo(GameVersion.VL)
            {
                OT = "CACHE-EN",
                Language = (int)LanguageID.English,
            });
            var generated = new List<PKM>();

            var report = trainer.GenerateLivingDex(
                new LimitedPersonalTable(GameData.GetPersonal(GameVersion.VL), 25),
                new LivingDexConfig
                {
                    IncludeForms = false,
                    SetShiny = false,
                    SetAlpha = false,
                    UseRecommendedBattleBuild = false,
                    UseRecommendedBattleNature = false,
                    UseRecommendedBattleIVs = false,
                    UseRecommendedBattleEVs = false,
                    UseRecommendedBattleMoves = false,
                },
                generated.Add,
                CancellationToken.None);

            report.Cancelled.Should().BeFalse();
            report.FailedTargets.Should().BeEmpty();
            generated.Should().NotBeEmpty();
            generated.Should().OnlyContain(pk => pk.Language == (int)language,
                "generated Pokémon should keep the configured trainer language when trainer data is enabled");
            generated.Should().OnlyContain(pk => pk.OriginalTrainerName == "配置训练家");
            generated.Should().OnlyContain(pk => pk.TID16 == 28901 && pk.SID16 == 47090);
        }
        finally
        {
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GenerateLivingDex_PreservesSaveLanguageWhenNoTrainerSampleMatches()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.UseTrainerData = true;
        TrainerSettings.Clear();

        try
        {
            var language = LanguageID.ChineseT;
            var trainer = new SimpleTrainerInfo(GameVersion.VL)
            {
                OT = "存档",
                Language = (int)language,
            };
            RecentTrainerCache.SetRecentTrainer(new SimpleTrainerInfo(GameVersion.VL)
            {
                OT = "CACHE-EN",
                Language = (int)LanguageID.English,
            });
            var generated = new List<PKM>();

            var report = trainer.GenerateLivingDex(
                new LimitedPersonalTable(GameData.GetPersonal(GameVersion.VL), 25),
                new LivingDexConfig
                {
                    IncludeForms = false,
                    SetShiny = false,
                    SetAlpha = false,
                    UseRecommendedBattleBuild = false,
                    UseRecommendedBattleNature = false,
                    UseRecommendedBattleIVs = false,
                    UseRecommendedBattleEVs = false,
                    UseRecommendedBattleMoves = false,
                },
                generated.Add,
                CancellationToken.None);

            report.FailedTargets.Should().BeEmpty();
            generated.Should().NotBeEmpty();
            generated.Should().OnlyContain(pk => pk.Language == (int)language,
                "when no self-ID sample matches the save context, the save language remains the self-ID fallback");
        }
        finally
        {
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GenerateLivingDex_InfersSimplifiedChineseForConfiguredChineseSelfIdInSimplifiedSession()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.UseTrainerData = true;
        TrainerSettings.Clear();
        TrainerSettings.DefaultOT = "抬头看星星";
        TrainerSettings.DefaultTID16 = 28901;
        TrainerSettings.DefaultSID16 = 47090;
        var originalLanguage = GameInfo.CurrentLanguage;
        GameInfo.CurrentLanguage = "zh-Hans";

        try
        {
            var trainer = new SimpleTrainerInfo(GameVersion.VL)
            {
                OT = "当前存档训练家",
                TID16 = 1,
                SID16 = 2,
                Language = (int)LanguageID.English,
            };
            var generated = new List<PKM>();

            var report = trainer.GenerateLivingDex(
                new LimitedPersonalTable(GameData.GetPersonal(GameVersion.VL), 25),
                new LivingDexConfig
                {
                    IncludeForms = false,
                    SetShiny = false,
                    SetAlpha = false,
                    UseRecommendedBattleBuild = false,
                    UseRecommendedBattleNature = false,
                    UseRecommendedBattleIVs = false,
                    UseRecommendedBattleEVs = false,
                    UseRecommendedBattleMoves = false,
                },
                generated.Add,
                CancellationToken.None);

            report.FailedTargets.Should().BeEmpty();
            generated.Should().NotBeEmpty();
            generated.Should().OnlyContain(pk => pk.Language == (int)LanguageID.ChineseS);
            generated.Should().OnlyContain(pk => pk.OriginalTrainerName == "抬头看星星");
            generated.Should().OnlyContain(pk => pk.TID16 == 28901 && pk.SID16 == 47090);
        }
        finally
        {
            GameInfo.CurrentLanguage = originalLanguage;
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GenerateLivingDex_ZA_InfersSimplifiedChineseAndConfiguredTrainerData()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.UseTrainerData = true;
        TrainerSettings.Clear();
        TrainerSettings.DefaultOT = "抬头看星星";
        TrainerSettings.DefaultTID16 = 28901;
        TrainerSettings.DefaultSID16 = 47090;
        var originalLanguage = GameInfo.CurrentLanguage;
        GameInfo.CurrentLanguage = "zh-Hans";

        try
        {
            var trainer = new SimpleTrainerInfo(GameVersion.ZA)
            {
                OT = "当前存档训练家",
                TID16 = 1,
                SID16 = 2,
                Language = (int)LanguageID.English,
            };
            var generated = new List<PKM>();

            var report = trainer.GenerateLivingDex(
                new LimitedPersonalTable(GameData.GetPersonal(GameVersion.ZA), 25),
                new LivingDexConfig
                {
                    IncludeForms = false,
                    SetShiny = false,
                    SetAlpha = false,
                    UseRecommendedBattleBuild = true,
                    UseRecommendedBattleNature = true,
                    UseRecommendedBattleIVs = true,
                    UseRecommendedBattleEVs = true,
                    UseRecommendedBattleMoves = true,
                },
                generated.Add,
                CancellationToken.None);

            report.FailedTargets.Should().BeEmpty();
            generated.Should().NotBeEmpty();
            generated.Should().OnlyContain(pk => pk.Language == (int)LanguageID.ChineseS);
            generated.Should().OnlyContain(pk => pk.OriginalTrainerName == "抬头看星星");
            generated.Should().OnlyContain(pk => pk.TID16 == 28901 && pk.SID16 == 47090);
        }
        finally
        {
            GameInfo.CurrentLanguage = originalLanguage;
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GenerateLivingDex_ZA_DefaultMode_CompletesWithinPerformanceBudget()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.ZA) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var stopwatch = Stopwatch.StartNew();

        var report = trainer.GenerateLivingDex(
            GameData.GetPersonal(GameVersion.ZA),
            new LivingDexConfig { IncludeForms = false, SetShiny = false, SetAlpha = false },
            _ => { },
            CancellationToken.None);

        stopwatch.Stop();
        Console.WriteLine($"ZA default Living Dex: generated={report.Generated}, processed={report.ProcessedTargets}, failed={report.FailedTargets.Length}, elapsed={stopwatch.ElapsedMilliseconds} ms");
        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty();
        report.ProcessedTargets.Should().BeGreaterThan(300, "ZA should expose the current in-game species targets rather than the MaxSpeciesID placeholder range");
        report.Generated.Should().Be(report.ProcessedTargets, "every processed ZA target should stream exactly one legal entry");
        stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(60),
            "the interactive generator must not fall back to the old multi-minute serial run");
    }

    [Fact]
    public static void GenerateLivingDex_ZA_RecommendedShinyAlphaAllForms_CompletesWithinInteractiveBudget()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.Timeout = 15;
        APILegality.UseTrainerData = true;
        APILegality.SetAllLegalRibbons = true;
        APILegality.SetBattleVersion = true;
        APILegality.SetMatchingBalls = true;
        APILegality.ForceSpecifiedBall = true;
        APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
        APILegality.PriorityOrder = [GameVersion.ZA, GameVersion.VL, GameVersion.SL, GameVersion.SP, GameVersion.BD, GameVersion.PLA];

        var trainer = new SimpleTrainerInfo(GameVersion.ZA) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var config = new LivingDexConfig
        {
            IncludeForms = true,
            SetShiny = true,
            SetAlpha = true,
            TransferVersion = GameVersion.ZA,
            UseRecommendedBattleBuild = true,
            UseRecommendedBattleNature = true,
            UseRecommendedBattleIVs = true,
            UseRecommendedBattleEVs = true,
            UseRecommendedBattleMoves = true,
        };
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var stopwatch = Stopwatch.StartNew();

        var report = trainer.GenerateLivingDex(
            GameData.GetPersonal(GameVersion.ZA),
            config,
            _ => { },
            cancellation.Token);

        stopwatch.Stop();
        Console.WriteLine($"ZA recommended shiny Alpha all forms: generated={report.Generated}, processed={report.ProcessedTargets}, failed={report.FailedTargets.Length}, cancelled={report.Cancelled}, elapsed={stopwatch.ElapsedMilliseconds} ms");
        report.Cancelled.Should().BeFalse("the UI must not cancel a complete ZA recommended-build run within the interactive budget");
        report.FailedTargets.Should().BeEmpty();
        report.ProcessedTargets.Should().BeGreaterThan(300, "ZA all-form target count must be in the hundreds, not 36");
        report.Generated.Should().Be(report.ProcessedTargets);
        stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(60));
    }

    [Fact]
    public static void GenerateLivingDex_ZA_ActualPluginSettings_HandlesLateSpecies()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.Timeout = 15;
        APILegality.UseTrainerData = true;
        APILegality.AllowTrainerOverride = true;
        APILegality.MatchRequestedBuild = true;
        APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.AllowMintAdjusted;
        APILegality.MatchRequestedEVs = true;
        APILegality.SetAllLegalRibbons = true;
        APILegality.SetBattleVersion = true;
        APILegality.SetMatchingBalls = true;
        APILegality.ForceSpecifiedBall = true;
        APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
        APILegality.PriorityOrder = [GameVersion.ZA, GameVersion.VL, GameVersion.SL, GameVersion.SP, GameVersion.BD, GameVersion.PLA];
        TrainerSettings.Clear();
        TrainerSettings.DefaultOT = "抬头看星星";
        TrainerSettings.DefaultTID16 = 28901;
        TrainerSettings.DefaultSID16 = 47090;
        var originalLanguage = GameInfo.CurrentLanguage;
        GameInfo.CurrentLanguage = "zh-Hans";

        try
        {
            var trainer = new SimpleTrainerInfo(GameVersion.ZA)
            {
                OT = "当前存档训练家",
                Language = (int)LanguageID.English,
                TID16 = 1,
                SID16 = 2,
            };
            RecentTrainerCache.SetRecentTrainer(trainer);
            var config = new LivingDexConfig
            {
                IncludeForms = true,
                SetShiny = true,
                SetAlpha = true,
                TransferVersion = GameVersion.ZA,
                UseRecommendedBattleBuild = true,
                UseRecommendedBattleNature = true,
                UseRecommendedBattleIVs = true,
                UseRecommendedBattleEVs = true,
                UseRecommendedBattleMoves = true,
            };
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            var stopwatch = Stopwatch.StartNew();
            var report = trainer.GenerateLivingDex(
                new LimitedPersonalTable(GameData.GetPersonal(GameVersion.ZA), 1000, species => species >= 988),
                config,
                _ => { },
                cancellation.Token);
            stopwatch.Stop();

            Console.WriteLine($"ZA actual settings late species: generated={report.Generated}, processed={report.ProcessedTargets}, failed={report.FailedTargets.Length}, cancelled={report.Cancelled}, elapsed={stopwatch.ElapsedMilliseconds} ms");
            report.Cancelled.Should().BeFalse();
            report.FailedTargets.Should().BeEmpty();
            report.Generated.Should().Be(report.ProcessedTargets);
            stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(120));
        }
        finally
        {
            GameInfo.CurrentLanguage = originalLanguage;
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GenerateLivingDex_ZA_SaveFileActualSettings_HandlesLateSpecies()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.Timeout = 15;
        APILegality.UseTrainerData = true;
        APILegality.AllowTrainerOverride = true;
        APILegality.MatchRequestedBuild = true;
        APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.AllowMintAdjusted;
        APILegality.MatchRequestedEVs = true;
        APILegality.SetAllLegalRibbons = true;
        APILegality.SetBattleVersion = true;
        APILegality.SetMatchingBalls = true;
        APILegality.ForceSpecifiedBall = true;
        APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
        APILegality.PriorityOrder = [GameVersion.ZA, GameVersion.VL, GameVersion.SL, GameVersion.SP, GameVersion.BD, GameVersion.PLA];
        TrainerSettings.Clear();
        TrainerSettings.DefaultOT = "抬头看星星";
        TrainerSettings.DefaultTID16 = 28901;
        TrainerSettings.DefaultSID16 = 47090;
        var originalLanguage = GameInfo.CurrentLanguage;
        GameInfo.CurrentLanguage = "zh-Hans";

        try
        {
            var sav = BlankSaveFile.Get(GameVersion.ZA, "抬头看星星");
            RecentTrainerCache.SetRecentTrainer(sav);
            var config = new LivingDexConfig
            {
                IncludeForms = true,
                SetShiny = true,
                SetAlpha = true,
                TransferVersion = GameVersion.ZA,
                UseRecommendedBattleBuild = true,
                UseRecommendedBattleNature = true,
                UseRecommendedBattleIVs = true,
                UseRecommendedBattleEVs = true,
                UseRecommendedBattleMoves = true,
            };
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            var stopwatch = Stopwatch.StartNew();
            var report = sav.GenerateLivingDex(
                new LimitedPersonalTable(GameData.GetPersonal(GameVersion.ZA), 1000, species => species >= 988),
                config,
                _ => { },
                cancellation.Token);
            stopwatch.Stop();

            Console.WriteLine($"ZA save actual settings late species: generated={report.Generated}, processed={report.ProcessedTargets}, failed={report.FailedTargets.Length}, cancelled={report.Cancelled}, elapsed={stopwatch.ElapsedMilliseconds} ms");
            report.Cancelled.Should().BeFalse();
            report.FailedTargets.Should().BeEmpty();
            report.Generated.Should().Be(report.ProcessedTargets);
            stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(120));
        }
        finally
        {
            GameInfo.CurrentLanguage = originalLanguage;
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GenerateLivingDex_ZA_ActualRuntimePriority_HandlesFirstSpecies()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        ApplyActualRuntimeSettings();
        var originalLanguage = GameInfo.CurrentLanguage;
        GameInfo.CurrentLanguage = "zh-Hans";

        try
        {
            var sav = BlankSaveFile.Get(GameVersion.ZA, "抬头看星星");
            RecentTrainerCache.SetRecentTrainer(sav);
            var config = new LivingDexConfig
            {
                IncludeForms = true,
                SetShiny = true,
                SetAlpha = true,
                TransferVersion = GameVersion.ZA,
                UseRecommendedBattleBuild = true,
                UseRecommendedBattleNature = true,
                UseRecommendedBattleIVs = true,
                UseRecommendedBattleEVs = true,
                UseRecommendedBattleMoves = true,
            };
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(180));
            var stopwatch = Stopwatch.StartNew();
            var report = sav.GenerateLivingDex(
                new LimitedPersonalTable(GameData.GetPersonal(GameVersion.ZA), 50),
                config,
                _ => { },
                cancellation.Token);
            stopwatch.Stop();

            Console.WriteLine($"ZA actual runtime priority first species: generated={report.Generated}, processed={report.ProcessedTargets}, failed={report.FailedTargets.Length}, cancelled={report.Cancelled}, elapsed={stopwatch.ElapsedMilliseconds} ms");
            report.Cancelled.Should().BeFalse();
            report.FailedTargets.Should().BeEmpty();
            report.Generated.Should().Be(report.ProcessedTargets);
            stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(180));
        }
        finally
        {
            GameInfo.CurrentLanguage = originalLanguage;
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GenerateLivingDex_ZA_SaveFileActualSettings_CompletesWithinThreeMinutes()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.Timeout = 15;
        APILegality.UseTrainerData = true;
        APILegality.AllowTrainerOverride = true;
        APILegality.MatchRequestedBuild = true;
        APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.AllowMintAdjusted;
        APILegality.MatchRequestedEVs = true;
        APILegality.SetAllLegalRibbons = true;
        APILegality.SetBattleVersion = true;
        APILegality.SetMatchingBalls = true;
        APILegality.ForceSpecifiedBall = true;
        APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
        APILegality.PriorityOrder = [GameVersion.ZA, GameVersion.VL, GameVersion.SL, GameVersion.SP, GameVersion.BD, GameVersion.PLA];
        TrainerSettings.Clear();
        TrainerSettings.DefaultOT = "抬头看星星";
        TrainerSettings.DefaultTID16 = 28901;
        TrainerSettings.DefaultSID16 = 47090;
        ApplyActualRuntimeSettings();
        var originalLanguage = GameInfo.CurrentLanguage;
        GameInfo.CurrentLanguage = "zh-Hans";

        try
        {
            var sav = BlankSaveFile.Get(GameVersion.ZA, "抬头看星星");
            RecentTrainerCache.SetRecentTrainer(sav);
            var config = new LivingDexConfig
            {
                IncludeForms = true,
                SetShiny = true,
                SetAlpha = true,
                TransferVersion = GameVersion.ZA,
                UseRecommendedBattleBuild = true,
                UseRecommendedBattleNature = true,
                UseRecommendedBattleIVs = true,
                UseRecommendedBattleEVs = true,
                UseRecommendedBattleMoves = true,
            };
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            var stopwatch = Stopwatch.StartNew();
            var report = sav.GenerateLivingDex(GameData.GetPersonal(GameVersion.ZA), config, _ => { }, cancellation.Token);
            stopwatch.Stop();

            Console.WriteLine($"ZA save actual settings full: generated={report.Generated}, processed={report.ProcessedTargets}, failed={report.FailedTargets.Length}, cancelled={report.Cancelled}, elapsed={stopwatch.ElapsedMilliseconds} ms");
            report.Cancelled.Should().BeFalse();
            report.FailedTargets.Should().BeEmpty();
            report.Generated.Should().Be(report.ProcessedTargets);
            stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromMinutes(3));
        }
        finally
        {
            GameInfo.CurrentLanguage = originalLanguage;
            TrainerSettings.Clear();
        }
    }

    [Theory]
    [InlineData(GameVersion.US)]
    [InlineData(GameVersion.UM)]
    public static void GenerateLivingDex_USUM_TotemRaticateCompleteness(GameVersion version)
    {
        using var settings = APILegality.EnterSettingsScope();
        ApplyActualRuntimeSettings();
        try
        {
            var sav = BlankSaveFile.Get(version, "ALMUT");
            RecentTrainerCache.SetRecentTrainer(sav);
            var personal = new LimitedPersonalTable(GameData.GetPersonal(version), 20, species => species == 20);
            var cfg = new LivingDexConfig
            {
                IncludeForms = true, SetShiny = true, SetAlpha = true,
                UseRecommendedBattleBuild = true,
                UseRecommendedBattleNature = true, UseRecommendedBattleIVs = true,
                UseRecommendedBattleEVs = true, UseRecommendedBattleMoves = true,
            };
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var generated = new List<PKM>();
            var stopwatch = Stopwatch.StartNew();
            var summary = sav.GenerateLivingDex(personal, cfg, generated.Add, cancellation.Token);
            Console.WriteLine($"USUM Raticate {version}: {summary.Generated} entries in {stopwatch.ElapsedMilliseconds} ms");
            summary.Cancelled.Should().BeFalse();
            summary.FailedTargets.Should().BeEmpty();
            generated.Select(pk => pk.Form).Should().BeEquivalentTo(new byte[] { 0, 1, 2 });
            var totem = generated.Single(pk => pk.Form == 2);
            totem.Version.Should().Be(GameVersion.UM);
            totem.IsShiny.Should().BeFalse();
            totem.AbilityNumber.Should().Be(4);
            totem.MetLocation.Should().Be(202);
            totem.MetLevel.Should().Be(20);
            totem.Ball.Should().Be((byte)Ball.Poke);
            generated.Should().OnlyContain(pk => new LegalityAnalysis(pk).Valid);
            generated.Where(pk => pk.Form != 2).Should().OnlyContain(pk => pk.IsShiny);
        }
        finally
        {
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GenerateLivingDex_USUM_ActualRuntimeSettings_CompletesFirstSpecies()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        ApplyActualRuntimeSettings();
        var originalLanguage = GameInfo.CurrentLanguage;
        GameInfo.CurrentLanguage = "zh-Hans";

        try
        {
            var sav = BlankSaveFile.Get(GameVersion.US, "抬头看星星");
            RecentTrainerCache.SetRecentTrainer(sav);
            var config = new LivingDexConfig
            {
                IncludeForms = true,
                SetShiny = true,
                SetAlpha = true,
                TransferVersion = GameVersion.US,
                UseRecommendedBattleBuild = true,
                UseRecommendedBattleNature = true,
                UseRecommendedBattleIVs = true,
                UseRecommendedBattleEVs = true,
                UseRecommendedBattleMoves = true,
            };
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var stopwatch = Stopwatch.StartNew();
            var report = sav.GenerateLivingDex(
                new LimitedPersonalTable(GameData.GetPersonal(GameVersion.US), 50),
                config,
                _ => { },
                cancellation.Token);
            stopwatch.Stop();

            Console.WriteLine($"USUM actual runtime settings first species: generated={report.Generated}, processed={report.ProcessedTargets}, failed={report.FailedTargets.Length}, cancelled={report.Cancelled}, elapsed={stopwatch.ElapsedMilliseconds} ms");
            report.Cancelled.Should().BeFalse();
            report.FailedTargets.Should().BeEmpty();
            report.Generated.Should().Be(report.ProcessedTargets);
            report.ProcessedTargets.Should().BeGreaterThan(40, "the first USUM species batch must not remain at 0/807");
            stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromMinutes(2));
        }
        finally
        {
            GameInfo.CurrentLanguage = originalLanguage;
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GenerateLivingDex_USUM_ActualRuntimeSettings_CanRunTwice()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        ApplyActualRuntimeSettings();
        var originalLanguage = GameInfo.CurrentLanguage;
        GameInfo.CurrentLanguage = "zh-Hans";

        try
        {
            var sav = BlankSaveFile.Get(GameVersion.US, "抬头看星星");
            RecentTrainerCache.SetRecentTrainer(sav);
            var config = new LivingDexConfig
            {
                IncludeForms = true,
                SetShiny = true,
                SetAlpha = true,
                TransferVersion = GameVersion.US,
                UseRecommendedBattleBuild = true,
                UseRecommendedBattleNature = true,
                UseRecommendedBattleIVs = true,
                UseRecommendedBattleEVs = true,
                UseRecommendedBattleMoves = true,
            };
            var personal = new LimitedPersonalTable(GameData.GetPersonal(GameVersion.US), 20);

            for (int run = 1; run <= 2; run++)
            {
                using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
                var stopwatch = Stopwatch.StartNew();
                var report = sav.GenerateLivingDex(personal, config, _ => { }, cancellation.Token);
                stopwatch.Stop();

                Console.WriteLine($"USUM repeated run {run}: generated={report.Generated}, processed={report.ProcessedTargets}, failed={report.FailedTargets.Length}, cancelled={report.Cancelled}, elapsed={stopwatch.ElapsedMilliseconds} ms");
                report.Cancelled.Should().BeFalse();
                report.FailedTargets.Should().BeEmpty();
                report.Generated.Should().Be(report.ProcessedTargets);
                report.ProcessedTargets.Should().BeGreaterThan(20);
            }
        }
        finally
        {
            GameInfo.CurrentLanguage = originalLanguage;
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GenerateLivingDex_USUM_ActualRuntimeSettings_CompletesLateSpecies()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        ApplyActualRuntimeSettings();
        var originalLanguage = GameInfo.CurrentLanguage;
        GameInfo.CurrentLanguage = "zh-Hans";

        try
        {
            var sav = BlankSaveFile.Get(GameVersion.UM, "抬头看星星");
            RecentTrainerCache.SetRecentTrainer(sav);
            var config = new LivingDexConfig
            {
                IncludeForms = true,
                SetShiny = true,
                SetAlpha = true,
                TransferVersion = GameVersion.UM,
                UseRecommendedBattleBuild = true,
                UseRecommendedBattleNature = true,
                UseRecommendedBattleIVs = true,
                UseRecommendedBattleEVs = true,
                UseRecommendedBattleMoves = true,
            };
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var stopwatch = Stopwatch.StartNew();
            var report = sav.GenerateLivingDex(
                new LimitedPersonalTable(GameData.GetPersonal(GameVersion.UM), 807, species => species >= 758),
                config,
                _ => { },
                cancellation.Token);
            stopwatch.Stop();

            Console.WriteLine($"USUM actual runtime settings late species: generated={report.Generated}, processed={report.ProcessedTargets}, failed={report.FailedTargets.Length}, cancelled={report.Cancelled}, elapsed={stopwatch.ElapsedMilliseconds} ms");
            report.Cancelled.Should().BeFalse();
            report.FailedTargets.Should().BeEmpty();
            report.Generated.Should().Be(report.ProcessedTargets);
            report.ProcessedTargets.Should().BeGreaterThan(20, "late USUM species must still complete on a second run");
            stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromMinutes(2));
        }
        finally
        {
            GameInfo.CurrentLanguage = originalLanguage;
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GenerateLivingDex_USUM_UnownFormsUseGen4TransferSource()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        ApplyActualRuntimeSettings();
        var originalLanguage = GameInfo.CurrentLanguage;
        GameInfo.CurrentLanguage = "zh-Hans";

        try
        {
            var sav = BlankSaveFile.Get(GameVersion.UM, "抬头看星星");
            RecentTrainerCache.SetRecentTrainer(sav);
            var config = new LivingDexConfig
            {
                IncludeForms = true,
                SetShiny = false,
                SetAlpha = true,
                TransferVersion = GameVersion.ZA,
                UseRecommendedBattleBuild = true,
                UseRecommendedBattleNature = true,
                UseRecommendedBattleIVs = true,
                UseRecommendedBattleEVs = true,
                UseRecommendedBattleMoves = true,
            };
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var stopwatch = Stopwatch.StartNew();
            var generated = new List<PKM>();
            var report = sav.GenerateLivingDex(
                new LimitedPersonalTable(GameData.GetPersonal(GameVersion.UM), 201, species => species == (ushort)Species.Unown),
                config,
                generated.Add,
                cancellation.Token);
            stopwatch.Stop();

            Console.WriteLine($"USUM Unown transfer source: generated={report.Generated}, processed={report.ProcessedTargets}, failed={report.FailedTargets.Length}, cancelled={report.Cancelled}, elapsed={stopwatch.ElapsedMilliseconds} ms");
            report.Cancelled.Should().BeFalse();
            report.FailedTargets.Should().BeEmpty();
            report.Generated.Should().Be(28);
            report.ProcessedTargets.Should().Be(28);
            generated.Should().HaveCount(28);
            generated.Select(pk => (pk.Species, pk.Form)).Distinct().Should().HaveCount(28);
            generated.Should().OnlyContain(pk => pk.Nature == Nature.Serious);
            generated.Should().OnlyContain(pk => pk.EV_HP == 252 && pk.EV_ATK == 0 && pk.EV_DEF == 128 &&
                pk.EV_SPE == 128 && pk.EV_SPA == 0 && pk.EV_SPD == 0);
            stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromMinutes(2));
        }
        finally
        {
            GameInfo.CurrentLanguage = originalLanguage;
            TrainerSettings.Clear();
        }
    }

    [Theory]
    [InlineData(GameVersion.US)]
    [InlineData(GameVersion.UM)]
    public static void GenerateLivingDex_USUM_ShinyUnownRepeatedPerformance(GameVersion version)
    {
        using var settings = APILegality.EnterSettingsScope();
        ApplyActualRuntimeSettings();
        try
        {
            var sav = BlankSaveFile.Get(version, "ALMUT");
            RecentTrainerCache.SetRecentTrainer(sav);
            var personal = new LimitedPersonalTable(GameData.GetPersonal(version), 201, species => species == 201);
            var cfg = new LivingDexConfig
            {
                IncludeForms = true, SetShiny = true, UseRecommendedBattleBuild = true,
            };
            for (int iteration = 0; iteration < 3; iteration++)
            {
                var generated = new List<PKM>();
                var timer = Stopwatch.StartNew();
                using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
                var report = sav.GenerateLivingDex(personal, cfg, generated.Add, cancellation.Token);
                timer.Stop();
                Console.WriteLine($"USUM shiny Unown {version} run={iteration + 1}: {generated.Count}/28 in {timer.ElapsedMilliseconds}ms");
                var reverse = report.TargetResults.Count(x => x.UnownSearch.AcceptedReverse);
                var slots = report.TargetResults.Sum(x => x.UnownSearch.ReverseSlots);
                var candidates = report.TargetResults.Sum(x => x.UnownSearch.CandidatePids);
                var fallback = report.TargetResults.Sum(x => x.UnownSearch.RandomFallbackCalls);
                Console.WriteLine($"USUM Unown search {version} run={iteration + 1}: reverse={reverse}/28, slots={slots}, candidates={candidates}, fallbackCalls={fallback}");
                reverse.Should().BeGreaterThan(0, "the tested fast path must actually be used");
                candidates.Should().BeLessThanOrEqualTo(slots * 8192);
                report.Cancelled.Should().BeFalse();
                report.FailedTargets.Should().BeEmpty();
                generated.Select(pk => pk.Form).Should().BeEquivalentTo(Enumerable.Range(0, 28).Select(x => (byte)x));
                // GameVersion.Generation is a C# extension property in Core.
                // Evaluate it in LINQ before entering FluentAssertions' expression tree.
                generated.Select(pk => pk.Version.Generation).Should().OnlyContain(generation => generation == 4);
                generated.Should().OnlyContain(pk => pk.IsShiny && pk.Nature == Nature.Serious &&
                    new LegalityAnalysis(pk).Valid);
            }
        }
        finally
        {
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GenerateLivingDex_USUM_UnownTransferDoesNotPerturbParallelTargets()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        ApplyActualRuntimeSettings();
        var originalLanguage = GameInfo.CurrentLanguage;
        GameInfo.CurrentLanguage = "zh-Hans";

        try
        {
            var sav = BlankSaveFile.Get(GameVersion.UM, "抬头看星星");
            RecentTrainerCache.SetRecentTrainer(sav);
            var config = new LivingDexConfig
            {
                IncludeForms = true,
                SetShiny = false,
                SetAlpha = true,
                TransferVersion = GameVersion.ZA,
                UseRecommendedBattleBuild = true,
                UseRecommendedBattleNature = true,
                UseRecommendedBattleIVs = true,
                UseRecommendedBattleEVs = true,
                UseRecommendedBattleMoves = true,
            };
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var generated = new ConcurrentBag<PKM>();
            var report = sav.GenerateLivingDex(
                new LimitedPersonalTable(GameData.GetPersonal(GameVersion.UM), 744,
                    species => species is (ushort)Species.Unown or 658 or 744),
                config,
                generated.Add,
                cancellation.Token);

            Console.WriteLine($"USUM Unown parallel isolation: generated={report.Generated}, processed={report.ProcessedTargets}, failed={report.FailedTargets.Length}, cancelled={report.Cancelled}");
            report.Cancelled.Should().BeFalse();
            report.FailedTargets.Should().BeEmpty();
            generated.Select(pk => (pk.Species, pk.Form)).Should().Contain((658, (byte)1));
            generated.Select(pk => (pk.Species, pk.Form)).Should().Contain((744, (byte)1));
            generated.Count(pk => pk.Species == (ushort)Species.Unown).Should().Be(28);
        }
        finally
        {
            GameInfo.CurrentLanguage = originalLanguage;
            TrainerSettings.Clear();
        }
    }

    private sealed class LimitedPersonalTable(IPersonalTable inner, ushort maxSpeciesId, Func<ushort, bool>? includeSpecies = null) : IPersonalTable
    {
        public ushort MaxSpeciesID => maxSpeciesId;
        public int Count => inner.Count;
        public PersonalInfo this[int index] => inner[index];
        public PersonalInfo this[ushort species, byte form] => inner[species, form];
        public int GetFormIndex(ushort species, byte form) => inner.GetFormIndex(species, form);
        public PersonalInfo GetFormEntry(ushort species, byte form) => inner.GetFormEntry(species, form);
        public bool IsSpeciesInGame(ushort species) => species <= maxSpeciesId && (includeSpecies?.Invoke(species) ?? true) && inner.IsSpeciesInGame(species);
        public bool IsPresentInGame(ushort species, byte form) => species <= maxSpeciesId && (includeSpecies?.Invoke(species) ?? true) && inner.IsPresentInGame(species, form);
    }

    internal static void ApplyActualRuntimeSettings()
    {
        APILegality.Timeout = 15;
        APILegality.UseTrainerData = true;
        APILegality.AllowTrainerOverride = true;
        APILegality.MatchRequestedBuild = true;
        APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.AllowMintAdjusted;
        APILegality.MatchRequestedEVs = true;
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.StrictRequestedIVs;
        APILegality.SetAllLegalRibbons = true;
        APILegality.SetBattleVersion = true;
        APILegality.SetMatchingBalls = true;
        APILegality.ForceSpecifiedBall = true;
        APILegality.ForceLevel100for50 = true;
        APILegality.UseMarkings = true;
        APILegality.UseCompetitiveMarkings = true;
        APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
        APILegality.PriorityOrder =
        [
            GameVersion.ZA, GameVersion.VL, GameVersion.SL, GameVersion.SP, GameVersion.BD,
            GameVersion.PLA, GameVersion.SH, GameVersion.SW, GameVersion.GE, GameVersion.GP,
            GameVersion.C, GameVersion.SI, GameVersion.GD, GameVersion.YW, GameVersion.BU,
            GameVersion.GN, GameVersion.RD, GameVersion.GO, GameVersion.UM, GameVersion.US,
            GameVersion.MN, GameVersion.SN, GameVersion.OR, GameVersion.AS, GameVersion.Y,
            GameVersion.X, GameVersion.B2, GameVersion.W2, GameVersion.B, GameVersion.W,
            GameVersion.BATREV, GameVersion.CXD, GameVersion.Pt, GameVersion.P, GameVersion.D,
            GameVersion.SS, GameVersion.HG, GameVersion.LG, GameVersion.FR, GameVersion.E,
            GameVersion.R, GameVersion.S, GameVersion.CP,
        ];
        EncounterMovesetGenerator.PriorityList =
        [
            EncounterTypeGroup.Egg,
            EncounterTypeGroup.Static,
            EncounterTypeGroup.Trade,
            EncounterTypeGroup.Slot,
            EncounterTypeGroup.Mystery,
        ];
        TrainerSettings.Clear();
        TrainerSettings.DefaultOT = "抬头看星星";
        TrainerSettings.DefaultTID16 = 28901;
        TrainerSettings.DefaultSID16 = 47090;
    }

    private sealed class DelayedPersonalTable(IPersonalTable inner, ushort delayedSpecies, int delayMilliseconds) : IPersonalTable
    {
        private int delayUsed;

        public ushort MaxSpeciesID => inner.MaxSpeciesID;
        public int Count => inner.Count;
        public PersonalInfo this[int index] => inner[index];
        public PersonalInfo this[ushort species, byte form] => inner[species, form];
        public int GetFormIndex(ushort species, byte form) => inner.GetFormIndex(species, form);
        public PersonalInfo GetFormEntry(ushort species, byte form) => inner.GetFormEntry(species, form);

        public bool IsSpeciesInGame(ushort species)
        {
            if (species == delayedSpecies && Interlocked.Exchange(ref delayUsed, 1) == 0)
                Thread.Sleep(delayMilliseconds);
            return inner.IsSpeciesInGame(species);
        }

        public bool IsPresentInGame(ushort species, byte form) => inner.IsPresentInGame(species, form);
    }
}
