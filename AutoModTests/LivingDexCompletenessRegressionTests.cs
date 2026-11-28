using System.Collections.Generic;
using System.Linq;
using System.Threading;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public static class LivingDexCompletenessRegressionTests
{
    [Theory]
    [InlineData(GameVersion.SL, Species.Mew, false)]
    [InlineData(GameVersion.VL, Species.Mew, false)]
    [InlineData(GameVersion.VL, Species.Mew, true)]
    [InlineData(GameVersion.BD, Species.Arceus, false)]
    [InlineData(GameVersion.SP, Species.Arceus, false)]
    [InlineData(GameVersion.PLA, Species.Manaphy, false)]
    [InlineData(GameVersion.ZA, Species.Volcanion, false)]
    [InlineData(GameVersion.VL, Species.Vivillon, false)]
    public static void LivingDex_EventTargetWithDefaultPriority_DoesNotAbortOnUnavailableOrigins(GameVersion version, Species species, bool useRecommendedBuild)
    {
        TestUtil.InitializePKHeXEnvironment();
        TestUtil.ResetMutableSettings();
        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.UseTrainerData = true;
        APILegality.PriorityOrder = [];
        APILegality.GameVersionPriority = GameVersionPriorityType.NewestFirst;
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(version), (ushort)species);
        personal.IsSpeciesInGame((ushort)species).Should().BeTrue();
        var generated = new List<PKM>();

        var report = trainer.GenerateLivingDex(personal, new LivingDexConfig { IncludeForms = true, SetShiny = true, UseRecommendedBattleBuild = useRecommendedBuild }, generated.Add, CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty();
        generated.Should().HaveCount(species switch { Species.Arceus => 18, Species.Vivillon => 20, _ => 1 });
        generated.Select(pk => pk.Form).Should().OnlyHaveUniqueItems();
        generated.Should().OnlyContain(pk => pk.Species == (ushort)species);
        generated.Should().OnlyContain(pk => new LegalityAnalysis(pk).Valid);
    }

    [Fact]
    public static void LivingDex_NoMatchingEncounter_ReportsFailureWithoutAborting()
    {
        TestUtil.InitializePKHeXEnvironment();
        TestUtil.ResetMutableSettings();
        using var settingsScope = APILegality.EnterSettingsScope();
        var originalPriority = EncounterMovesetGenerator.PriorityList;
        try
        {
            EncounterMovesetGenerator.PriorityList = [];
            var trainer = new SimpleTrainerInfo(GameVersion.SL) { OT = "ALMUT" };
            RecentTrainerCache.SetRecentTrainer(trainer);
            var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(GameVersion.SL), (ushort)Species.Mew);
            var generated = new List<PKM>();

            var report = trainer.GenerateLivingDex(personal, default, generated.Add, CancellationToken.None);

            report.Cancelled.Should().BeFalse();
            report.FailedTargets.Should().ContainSingle().Which.Species.Should().Be((ushort)Species.Mew);
            generated.Should().BeEmpty();
        }
        finally
        {
            EncounterMovesetGenerator.PriorityList = originalPriority;
        }
    }
    private sealed class SingleSpeciesPersonalTable(IPersonalTable inner, ushort species) : IPersonalTable
    {
        public ushort MaxSpeciesID => species;
        public int Count => inner.Count;
        public PersonalInfo this[int index] => inner[index];
        public PersonalInfo this[ushort requestedSpecies, byte form] => inner[requestedSpecies, form];
        public PersonalInfo GetFormEntry(ushort requestedSpecies, byte form) => inner.GetFormEntry(requestedSpecies, form);
        public int GetFormIndex(ushort requestedSpecies, byte form) => inner.GetFormIndex(requestedSpecies, form);
        public bool IsSpeciesInGame(ushort requestedSpecies) => requestedSpecies == species && inner.IsSpeciesInGame(requestedSpecies);
        public bool IsPresentInGame(ushort requestedSpecies, byte form) => requestedSpecies == species && inner.IsPresentInGame(requestedSpecies, form);
    }
}