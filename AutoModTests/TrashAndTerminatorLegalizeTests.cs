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

    [Fact]
    public void DetachedDecodedClonePreservesCorruptedBytes()
    {
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var input = GetGeneratedLegalPokemon(sav);
        CorruptFinalTerminator(input.OriginalTrainerTrash);
        input.RefreshChecksum();
        var bytes = input.Data.ToArray();
        var copy = RepairEntityClone.CopyDecoded(input);
        Assert.NotSame(input, copy);
        Assert.Equal(bytes, copy.Data.ToArray());
        Assert.Equal(input.Species, copy.Species);
        Assert.Equal(input.PID, copy.PID);
        copy.OriginalTrainerTrash[^1] = 0;
        Assert.Equal(bytes, input.Data.ToArray());
    }

    [Fact]
    public void NativeTerminatorRepairKeepsOtherBuffersAndVisibleNames()
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        APILegality.Timeout = 30;
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var original = GetGeneratedLegalPokemon(sav);
        var input = original.Clone();
        CorruptFinalTerminator(input.OriginalTrainerTrash);
        input.RefreshChecksum();
        var bytes = input.Data.ToArray();
        var before = new LegalityAnalysis(input);
        before.Valid.Should().BeFalse();
        APILegality.Timeout = 0;

        var repaired = NativeStringMetadataRepair.TryRepair(input, before);
        Assert.NotNull(repaired);
        Assert.True(new LegalityAnalysis(repaired).Valid);
        Assert.Equal(bytes, input.Data.ToArray());
        Assert.Equal(input.NicknameTrash.ToArray(), repaired.NicknameTrash.ToArray());
        Assert.Equal(input.HandlingTrainerTrash.ToArray(), repaired.HandlingTrainerTrash.ToArray());
        Assert.Equal(input.OriginalTrainerName, repaired.OriginalTrainerName);
        Assert.Equal(input.Nickname, repaired.Nickname);
        Assert.Equal(input.HandlingTrainerName, repaired.HandlingTrainerName);
        Assert.Equal(input.PID, repaired.PID);
        Assert.Equal(input.ID32, repaired.ID32);
        Assert.Equal(original.OriginalTrainerTrash.ToArray(), repaired.OriginalTrainerTrash.ToArray());
    }

    private static PKM GetGeneratedLegalPokemon(SaveFile sav)
    {
        var pk = NativeRepairFixture.Create(sav);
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
