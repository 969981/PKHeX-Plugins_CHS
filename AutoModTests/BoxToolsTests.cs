using AutoModPlugins;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

public class BoxToolsTests
{
    static BoxToolsTests() => TestUtil.InitializePKHeXEnvironment();

    [Fact]
    public void ClearAllBoxPokemon_RemovesPresentPokemonFromEveryBox()
    {
        var save = new SAV9SV();
        var first = EntityBlank.GetBlank(save);
        first.Species = (ushort)Species.Pikachu;
        var second = EntityBlank.GetBlank(save);
        second.Species = (ushort)Species.Eevee;
        save.SetBoxSlotAtIndex(first, 0, 0);
        save.SetBoxSlotAtIndex(second, 1, 0);

        var cleared = CustomTools.ClearAllBoxPokemon(save);

        cleared.Should().Be(2);
        save.GetBoxSlotAtIndex(0, 0).Species.Should().Be(0);
        save.GetBoxSlotAtIndex(1, 0).Species.Should().Be(0);
    }

    [Fact]
    public void SetMinimumLegalLevelForBoxes_UsesLowestLevelThatRemainsLegal()
    {
        var save = BlankSaveFile.Get(GameVersion.SL, "ALMUT");
        var trainer = new SimpleTrainerInfo(GameVersion.SL) { OT = "ALMUT" };
        var result = trainer.GetLegalFromSet(new ShowdownSet("Pikachu\nLevel: 100"));
        result.Status.Should().Be(LegalizationResult.Regenerated);
        new LegalityAnalysis(result.Created).Valid.Should().BeTrue();

        var original = result.Created;
        save.SetBoxSlotAtIndex(original, 0, 0);

        var changed = CustomTools.SetMinimumLegalLevelForBoxes(save);
        var actual = save.GetBoxSlotAtIndex(0, 0);

        changed.Should().Be(1);
        actual.CurrentLevel.Should().BeLessThan(original.CurrentLevel);
        actual.Nature.Should().Be(original.Nature);
        new LegalityAnalysis(actual).Valid.Should().BeTrue();
        CustomTools.SetMinimumLegalLevelForBoxes(save).Should().Be(0);
    }

    [Fact]
    public void SetRecommendedMovesForBoxes_AppliesLegalSuggestedCurrentMoves()
    {
        var save = BlankSaveFile.Get(GameVersion.SL, "ALMUT");
        var trainer = new SimpleTrainerInfo(GameVersion.SL) { OT = "ALMUT" };
        var result = trainer.GetLegalFromSet(new ShowdownSet("Pikachu\nLevel: 100"));
        result.Status.Should().Be(LegalizationResult.Regenerated);

        var source = result.Created;
        source.SetMoves([0, 0, 0, 0]);
        save.SetBoxSlotAtIndex(source, 0, 0);

        var changed = CustomTools.SetRecommendedMovesForBoxes(save);
        var actual = save.GetBoxSlotAtIndex(0, 0);

        changed.Should().Be(1);
        actual.Moves.Should().Contain(move => move != 0);
        new LegalityAnalysis(actual).Valid.Should().BeTrue();
        CustomTools.SetRecommendedMovesForBoxes(save).Should().Be(0);
    }
}
