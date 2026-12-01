using System;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationDecodedCloneAuditTests
{
    [Theory]
    [InlineData(GameVersion.RD)]
    [InlineData(GameVersion.GD)]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.B)]
    [InlineData(GameVersion.X)]
    [InlineData(GameVersion.US)]
    [InlineData(GameVersion.GP)]
    [InlineData(GameVersion.SW)]
    [InlineData(GameVersion.BD)]
    [InlineData(GameVersion.PLA)]
    [InlineData(GameVersion.SL)]
    [InlineData(GameVersion.ZA)]
    public void PinnedDecodedClonePreservesMainAndExternalBuffers(GameVersion game)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var source = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        Assert.True(new LegalityAnalysis(source).Valid);
        VerifyCopy(source);
        // Deliberately malformed decoded bytes, not an encrypted file.
        // The clone must not silently reinterpret the string terminator.
        if (source.Format >= 6)
        {
            source.OriginalTrainerTrash[^2] = 0x12;
            source.OriginalTrainerTrash[^1] = 0x34;
            source.RefreshChecksum();
            VerifyCopy(source);
        }
    }

    private static void VerifyCopy(PKM source)
    {
        var data = source.Data.ToArray();
        var nick = source.NicknameTrash.ToArray();
        var ot = source.OriginalTrainerTrash.ToArray();
        var ht = source.HandlingTrainerTrash.ToArray();
        var copy = RepairEntityClone.CopyDecoded(source);
        Assert.NotSame(source, copy);
        Assert.Equal(source.GetType(), copy.GetType());
        Assert.Equal(data, copy.Data.ToArray());
        Assert.Equal(nick, copy.NicknameTrash.ToArray());
        Assert.Equal(ot, copy.OriginalTrainerTrash.ToArray());
        Assert.Equal(ht, copy.HandlingTrainerTrash.ToArray());
        Assert.Equal(source.Species, copy.Species);
        Assert.Equal(source.Version, copy.Version);
        Assert.Equal(source.IsEgg, copy.IsEgg);
        Assert.Equal(source.IsShiny, copy.IsShiny);
        Assert.Equal(source.Nickname, copy.Nickname);
        Assert.Equal(source.OriginalTrainerName, copy.OriginalTrainerName);
        copy.Data[0] ^= 1;
        if (!copy.NicknameTrash.IsEmpty) copy.NicknameTrash[0] ^= 1;
        if (!copy.OriginalTrainerTrash.IsEmpty) copy.OriginalTrainerTrash[0] ^= 1;
        if (!copy.HandlingTrainerTrash.IsEmpty) copy.HandlingTrainerTrash[0] ^= 1;
        Assert.Equal(data, source.Data.ToArray());
        Assert.Equal(nick, source.NicknameTrash.ToArray());
        Assert.Equal(ot, source.OriginalTrainerTrash.ToArray());
        Assert.Equal(ht, source.HandlingTrainerTrash.ToArray());
    }
}
