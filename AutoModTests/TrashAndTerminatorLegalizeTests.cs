using System;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public class TrashAndTerminatorLegalizeTests
{
    static TrashAndTerminatorLegalizeTests()
    {
        TestUtil.InitializePKHeXEnvironment();
    }

    [Fact]
    public void TryRepairTrashAndTerminatorInPlace_CleansCorruptedFinalTerminator()
    {
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var pk = GetGeneratedLegalPokemon(sav);

        CorruptFinalTerminator(pk.OriginalTrainerTrash);
        pk.RefreshChecksum();

        var before = new LegalityAnalysis(pk);
        before.Valid.Should().BeFalse();
        before.HasTrashOrFinalTerminatorIssues().Should().BeTrue();

        var repaired = pk.TryRepairTrashAndTerminatorInPlace(before);
        repaired.Should().BeTrue();

        var after = new LegalityAnalysis(pk);
        after.HasTrashOrFinalTerminatorIssues().Should().BeFalse(after.Report());
        after.Valid.Should().BeTrue(after.Report());
    }

    [Fact]
    public void LegalizeWithTrashAndTerminator_FixesTrashIssueWithoutBreakingLegality()
    {
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var pk = GetGeneratedLegalPokemon(sav);

        CorruptFinalTerminator(pk.NicknameTrash);
        pk.RefreshChecksum();

        var result = sav.LegalizeWithTrashAndTerminator(pk, new LegalityAnalysis(pk));
        var la = new LegalityAnalysis(result);
        la.HasTrashOrFinalTerminatorIssues().Should().BeFalse();
        la.Valid.Should().BeTrue();
    }

    [Fact]
    public void LegalizeAll_CountsTrashRepairAsLegalized()
    {
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var data = sav.GetBoxData(0);

        var pk = GetGeneratedLegalPokemon(sav);
        CorruptFinalTerminator(pk.OriginalTrainerTrash);
        pk.RefreshChecksum();

        data[0] = pk;
        var count = sav.LegalizeAll(data);
        count.Should().Be(1);

        var la = new LegalityAnalysis(data[0]);
        la.HasTrashOrFinalTerminatorIssues().Should().BeFalse();
        la.Valid.Should().BeTrue();
    }

    private static PKM GetGeneratedLegalPokemon(SaveFile sav)
    {
        const string setText = "Pikachu";
        var set = new RegenTemplate(new ShowdownSet(setText), sav.Generation);
        var alm = sav.GetLegalFromSet(set);
        var pk = alm.Created;
        new LegalityAnalysis(pk).Valid.Should().BeTrue("generated baseline Pokémon should be legal for the test");
        return pk;
    }

    private static void CorruptFinalTerminator(Span<byte> trash)
    {
        if (trash.Length < 2)
            return;
        trash[^2] = 0x12;
        trash[^1] = 0x34;
    }
}
