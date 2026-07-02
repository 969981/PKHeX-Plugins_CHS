using AutoModPlugins;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using System.Text.Json;
using Xunit;

namespace AutoModTests;

public static class LivingDexSettingsMappingTests
{
    static LivingDexSettingsMappingTests() => TestUtil.InitializePKHeXEnvironment();

    [Fact]
    public static void SetAPILegalitySettings_MapsLivingDexAndRequestedBuildSettings()
    {
        var originalConfig = ModLogic.Config;
        var originalMatchRequestedBuild = APILegality.MatchRequestedBuild;
        var originalNaturePolicy = APILegality.RequestedNatureMatchPolicy;
        var originalMatchRequestedEVs = APILegality.MatchRequestedEVs;
        var originalConstrainedIVStrategy = APILegality.ConstrainedIVStrategy;
        var originalGameVersionPriority = APILegality.GameVersionPriority;
        var originalPriorityOrder = APILegality.PriorityOrder.ToArray();

        try
        {
            var settings = new PluginSettings
            {
                IncludeForms = true,
                SetShiny = true,
                SetAlpha = true,
                UseRecommendedBattleBuild = true,
                UseRecommendedBattleNature = true,
                UseRecommendedBattleIVs = false,
                UseRecommendedBattleEVs = true,
                UseRecommendedBattleMoves = false,
                UseLivingDexMinimumLevel = true,
                LivingDexMinimumLevelPriority = LivingDexMinimumLevelPriority.PreferMinimumLevel,
                LivingDexCustomShowdownSets = "Pikachu\nTimid Nature",
                LivingDexTargetVersion = GameVersion.SH,
                LivingDexTargetGeneration = 7,
                TransferVersion = GameVersion.SW,
                UseMultiProcessWorker = true,
                WorkerCount = 2,
                WorkerExecutablePath = "worker-test.exe",
                MatchRequestedBuild = false,
                RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.Ignore,
                MatchRequestedEVs = false,
                ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes,
                GameVersionPriority = GameVersionPriorityType.PriorityOrder,
                PriorityOrder = [GameVersion.E, GameVersion.FR, GameVersion.LG],
            };

            ShowdownSetLoader.SetAPILegalitySettings(settings);

            ModLogic.Config.IncludeForms.Should().BeTrue();
            ModLogic.Config.SetShiny.Should().BeTrue();
            ModLogic.Config.SetAlpha.Should().BeTrue();
            ModLogic.Config.UseRecommendedBattleBuild.Should().BeTrue();
            ModLogic.Config.UseRecommendedBattleNature.Should().BeTrue();
            ModLogic.Config.UseRecommendedBattleIVs.Should().BeFalse();
            ModLogic.Config.UseRecommendedBattleEVs.Should().BeTrue();
            ModLogic.Config.UseRecommendedBattleMoves.Should().BeFalse();
            ModLogic.Config.UseLivingDexMinimumLevel.Should().BeTrue();
            ModLogic.Config.LivingDexMinimumLevelPriority.Should().Be(LivingDexMinimumLevelPriority.PreferMinimumLevel);
            ModLogic.Config.CustomShowdownSets.Should().Be("Pikachu\nTimid Nature");
            ModLogic.Config.LivingDexTargetVersion.Should().Be(GameVersion.SH);
            ModLogic.Config.LivingDexTargetGeneration.Should().Be(7);
            ModLogic.Config.TransferVersion.Should().Be(GameVersion.SW);
            ModLogic.Config.UseMultiProcessWorker.Should().BeTrue();
            ModLogic.Config.WorkerCount.Should().Be(2);
            ModLogic.Config.WorkerExecutablePath.Should().Be("worker-test.exe");

            APILegality.MatchRequestedBuild.Should().BeFalse();
            APILegality.RequestedNatureMatchPolicy.Should().Be(RequestedNatureMatchPolicy.Ignore);
            APILegality.MatchRequestedEVs.Should().BeFalse();
            APILegality.ConstrainedIVStrategy.Should().Be(CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes);
            APILegality.GameVersionPriority.Should().Be(GameVersionPriorityType.PriorityOrder);
            APILegality.PriorityOrder.Should().StartWith([GameVersion.E, GameVersion.FR, GameVersion.LG]);
        }
        finally
        {
            ModLogic.Config = originalConfig;
            APILegality.MatchRequestedBuild = originalMatchRequestedBuild;
            APILegality.RequestedNatureMatchPolicy = originalNaturePolicy;
            APILegality.MatchRequestedEVs = originalMatchRequestedEVs;
            APILegality.ConstrainedIVStrategy = originalConstrainedIVStrategy;
            APILegality.GameVersionPriority = originalGameVersionPriority;
            APILegality.PriorityOrder = [.. originalPriorityOrder];
        }
    }

    [Fact]
    public static void PluginSettings_OldConfigWithoutRecommendedBuildFieldsLoadsWithCompatibleDefaults()
    {
        const string oldConfigJson = """
            {
              "IncludeForms": true,
              "SetShiny": false,
              "SetAlpha": false,
              "TransferVersion": 44
            }
            """;

        var settings = JsonSerializer.Deserialize<PluginSettings>(oldConfigJson);

        settings.Should().NotBeNull();
        settings!.IncludeForms.Should().BeTrue();
        settings.UseRecommendedBattleBuild.Should().BeFalse();
        settings.UseRecommendedBattleNature.Should().BeTrue();
        settings.UseRecommendedBattleIVs.Should().BeTrue();
        settings.UseRecommendedBattleEVs.Should().BeTrue();
        settings.UseRecommendedBattleMoves.Should().BeTrue();
        settings.UseLivingDexMinimumLevel.Should().BeFalse();
        settings.LivingDexMinimumLevelPriority.Should().Be(LivingDexMinimumLevelPriority.PreferMoves);
        settings.LivingDexCustomShowdownSets.Should().BeEmpty();
        settings.LivingDexTargetVersion.Should().Be(GameVersion.Any);
        settings.LivingDexTargetGeneration.Should().Be(0);
        settings.TransferVersion.Should().Be(GameVersion.SW);
    }
}
