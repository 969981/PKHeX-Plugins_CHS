using FluentAssertions;
using PKHeX.Core;
using Xunit;

namespace AutoModTests;

public static class LivingDexBoxWriterTests
{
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
