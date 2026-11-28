using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public static class LivingDexBoxWriterTests
{
    [Theory]
    [InlineData(GameVersion.R)]
    [InlineData(GameVersion.S)]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.FR)]
    [InlineData(GameVersion.LG)]
    [InlineData(GameVersion.D)]
    [InlineData(GameVersion.P)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.SS)]
    public static void Add_Gen3AndGen4AllFormsAccountsForStoredAndExportedEntries(GameVersion version)
    {
        TestUtil.InitializePKHeXEnvironment();
        TestUtil.ResetMutableSettings();
        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.UseTrainerData = true;
        APILegality.SetAllLegalRibbons = false;
        APILegality.GameVersionPriority = GameVersionPriorityType.NewestFirst;
        APILegality.PriorityOrder = [];
        APILegality.Timeout = 15;

        var save = BlankSaveFile.Get(version, "ALMUT");
        (save.Version == version || save.Version.Contains(version)).Should().BeTrue($"the blank save must represent {version}");
        save.Personal.MaxSpeciesID.Should().BeGreaterThan(100);
        RecentTrainerCache.SetRecentTrainer(save);
        var entries = new List<PKM>();
        var summary = save.GenerateLivingDex(
            save.Personal,
            new LivingDexConfig { IncludeForms = true, SetShiny = false, SetAlpha = false },
            entries.Add,
            CancellationToken.None);
        var writer = new AutoModPlugins.LivingDexBoxWriter(save, overwrite: true);

        foreach (var entry in entries)
            writer.Add(entry);

        var storedKeys = Enumerable.Range(0, save.SlotCount)
            .Select(index => save.GetBoxSlotAtIndex(index))
            .Where(pk => pk.Species != 0)
            .Select(pk => (pk.Species, pk.Form))
            .ToArray();
        var extraKeys = writer.Extra.Select(pk => (pk.Species, pk.Form)).ToArray();

        summary.Cancelled.Should().BeFalse();
        summary.FailedTargets.Should().BeEmpty($"{version} should resolve its complete all-forms target set");
        summary.Generated.Should().Be(entries.Count);
        summary.ProcessedTargets.Should().BeGreaterThan(0);
        entries.Should().NotBeEmpty();
        entries.Count.Should().BeGreaterThan(version.IsGen3() ? 350 : 450, $"{version} should generate a full National Dex with forms");
        writer.WrittenCount.Should().Be(storedKeys.Length);
        writer.WrittenCount.Should().Be(Math.Min(entries.Count, save.SlotCount));
        writer.Extra.Should().HaveCount(entries.Count - writer.WrittenCount);
        storedKeys.Concat(extraKeys).Should().OnlyHaveUniqueItems();
        storedKeys.Concat(extraKeys).Should().BeEquivalentTo(entries.Select(pk => (pk.Species, pk.Form)));
        writer.Extra.Select(pk => pk.FileName).Should().OnlyHaveUniqueItems("exported extra forms must not overwrite one another");
    }

    [Fact]
    public static void Add_WritesEachGeneratedEntryImmediately()
    {
        var save = BlankSaveFile.Get(GameVersion.Y, "ALMUT");
        var writer = new AutoModPlugins.LivingDexBoxWriter(save, overwrite: true);
        var first = EntityBlank.GetBlank(save);
        first.Species = (ushort)Species.Pikachu;

        writer.Add(first);

        writer.WrittenCount.Should().Be(1);
        save.GetBoxSlotAtIndex(0).Species.Should().Be((ushort)Species.Pikachu);
        writer.Extra.Should().BeEmpty();
    }

    [Fact]
    public static void Add_SkipsOccupiedSlotsWhenOverwriteIsDisabled()
    {
        var save = BlankSaveFile.Get(GameVersion.Y, "ALMUT");
        var occupied = EntityBlank.GetBlank(save);
        occupied.Species = (ushort)Species.Bulbasaur;
        save.SetBoxSlotAtIndex(occupied, 0);

        var writer = new AutoModPlugins.LivingDexBoxWriter(save, overwrite: false);
        var next = EntityBlank.GetBlank(save);
        next.Species = (ushort)Species.Charmander;

        writer.Add(next);

        save.GetBoxSlotAtIndex(0).Species.Should().Be((ushort)Species.Bulbasaur);
        save.GetBoxSlotAtIndex(1).Species.Should().Be((ushort)Species.Charmander);
        writer.WrittenCount.Should().Be(1);
    }
}
