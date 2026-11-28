using System;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public static class FeatureTests
{
    static FeatureTests() => TestUtil.InitializePKHeXEnvironment();

    /// <summary>
    /// Tests that default regeneration settings do not contain trainer information.
    /// 测试默认的重生成设置不包含训练家信息。
    /// </summary>
    [Fact]
    public static void DefaultRegenNoOT() => RegenSet.Default.HasTrainerSettings.Should().BeFalse();

    /// <summary>
    /// Tests that default regeneration settings do not contain extra settings.
    /// 测试默认的重生成设置不包含额外设置。
    /// </summary>
    [Fact]
    public static void DefaultRegenNoExtra() => RegenSet.Default.HasExtraSettings.Should().BeFalse();

    /// <summary>
    /// Tests that default regeneration settings do not contain batch settings.
    /// 测试默认的重生成设置不包含批量设置。
    /// </summary>
    [Fact]
    public static void DefaultRegenNoBatch() => RegenSet.Default.HasBatchSettings.Should().BeFalse();

    /// <summary>
    /// Checks that changing language fallback does not affect the original fallback object.
    /// 检查更改语言回退设置不会影响原始回退对象。
    /// </summary>
    [Fact]
    public static void FallbackNotPolluted()
    {
        var original = TrainerSettings.DefaultFallback();
        var language = TrainerSettings.DefaultFallback(lang: LanguageID.Japanese);
        ReferenceEquals(original, language).Should().BeFalse();
    }

    /// <summary>
    /// Verifies that fallback verification occurs when no trainer settings are provided in a Showdown set.
    /// 验证在 Showdown 配置中未提供训练家设置时是否进行回退验证。
    /// </summary>
    [Fact]
    public static void FallbackFound()
    {
        ResetFeatureTrainerContext();
        const string set = "Ditto";
        var showdown = new RegenTemplate(new ShowdownSet(set));
        showdown.Regen.HasTrainerSettings.Should().BeFalse();
    }

    /// <summary>
    /// Verifies that a fallback trainer is created with correct language settings when requested.
    /// 验证在请求时会创建具有正确语言设置的回退训练家。
    /// </summary>
    [Fact]
    public static void FallbackCreated()
    {
        ResetFeatureTrainerContext();
        // Creates extra requirements for generating without specifying Trainer Details
        const string set = "Ditto\nLanguage: Japanese";
        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;

        try
        {
            var showdown = new RegenTemplate(new ShowdownSet(set));
            showdown.Species.Should().Be((int)Species.Ditto);

            var regen = showdown.Regen;
            regen.HasTrainerSettings.Should().BeFalse();
            regen.HasExtraSettings.Should().BeTrue();
            regen.Extra.Language.Should().Be(LanguageID.Japanese);

            var tr = showdown.Regen.Trainer;
            Assert.NotNull(tr);

            // Default language of fallback trainers should be English.
            tr.Language.Should().Be((int)LanguageID.English);

            // When we generate, our Extra instruction should force it to be generated as Japanese.
            var almres = tr.GetLegalFromSet(showdown);
            almres.Created.Language.Should().Be((int)LanguageID.Japanese);
        }
        finally
        {
            APILegality.EnableDevMode = dev;
        }
    }

    /// <summary>
    /// Verifies that registered trainer settings are used instead of fallback when applicable.
    /// 验证在适用时使用注册的训练家设置而不是回退设置。
    /// </summary>
    [Fact]
    public static void FallbackNotUsed()
    {
        ResetFeatureTrainerContext();
        var originalPriority = APILegality.GameVersionPriority;
        const string set = "Ditto\nLanguage: English";
        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;
        APILegality.GameVersionPriority = GameVersionPriorityType.NativeOnly;

        try
        {
            var showdown = new RegenTemplate(new ShowdownSet(set));
            showdown.Species.Should().Be((int)Species.Ditto);

            var regen = showdown.Regen;
            regen.HasTrainerSettings.Should().BeFalse();
            regen.HasExtraSettings.Should().BeTrue();
            regen.Extra.Language.Should().Be(LanguageID.English);

            var tr = showdown.Regen.Trainer;
            Assert.NotNull(tr);

            // Default language of fallback trainers should be English.
            tr.Language.Should().Be((int)LanguageID.English);

            // Register a fake trainer
            var sti = new SimpleTrainerInfo(GameVersion.VL)
            {
                OT = "Test",
                TID16 = 123,
                SID16 = 432,
            };
            TrainerSettings.Register(sti);

            // When we generate, our Extra instruction should force it to be generated as Japanese.
            var almres = tr.GetLegalFromSet(showdown);
            var pk = almres.Created;
            pk.Language.Should().Be((int)LanguageID.English);
            pk.OriginalTrainerName.Should().Be(sti.OT);

        }
        finally
        {
            TrainerSettings.Clear();
            APILegality.GameVersionPriority = originalPriority;
            APILegality.EnableDevMode = dev;
        }
    }

    /// <summary>
    /// Verifies that registered trainer settings are used, but specific language requests in the set are respected.
    /// 验证使用注册的训练家设置，但仍遵循配置中的特定语言请求。
    /// </summary>
    [Fact]
    public static void FallbackNotUsed2()
    {
        ResetFeatureTrainerContext();
        var originalPriority = APILegality.GameVersionPriority;
        const string set = "Ditto\nLanguage: Japanese";
        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;
        APILegality.GameVersionPriority = GameVersionPriorityType.NativeOnly;

        try
        {
            var showdown = new RegenTemplate(new ShowdownSet(set));
            showdown.Species.Should().Be((ushort)Species.Ditto);

            var regen = showdown.Regen;
            regen.HasTrainerSettings.Should().BeFalse();
            regen.HasExtraSettings.Should().BeTrue();
            regen.Extra.Language.Should().Be(LanguageID.Japanese);

            var tr = showdown.Regen.Trainer;
            Assert.NotNull(tr);

            // Default language of fallback trainers should be English.
            tr.Language.Should().Be((int)LanguageID.English);

            // Register a fake trainer
            var sti = new SimpleTrainerInfo(GameVersion.VL)
            {
                OT = "Test",
                TID16 = 123,
                SID16 = 432,
            };
            TrainerSettings.Register(sti);

            // When we generate, our Extra instruction should force it to be generated as Japanese.
            var almres = tr.GetLegalFromSet(showdown);
            var pk = almres.Created;
            pk.Language.Should().Be((int)LanguageID.Japanese);
            pk.OriginalTrainerName.Should().Be(sti.OT);

        }
        finally
        {
            TrainerSettings.Clear();
            APILegality.GameVersionPriority = originalPriority;
            APILegality.EnableDevMode = dev;
        }
    }

    /// <summary>
    /// Tests the version mismatch detection logic.
    /// 测试版本不匹配检测逻辑。
    /// </summary>
    [Fact]
    public static void UpdateNag()
    {
        var set_dev = APILegality.EnableDevMode;
        var set_allowed = APILegality.LatestAllowedVersion;

        APILegality.EnableDevMode = true;
        APILegality.LatestAllowedVersion = "21.01.30";

        var currentCore = new Version("21.01.30");
        var latestCore = new Version("23.01.30");
        var currentAlm = new Version("21.01.30");

        // Should not nag when any of the versions are null.
        ALMVersion.GetIsMismatch(null, currentAlm, latestCore).Should().BeFalse();

        // Should nag because Core version is higher than latest version allowed.
        ALMVersion.GetIsMismatch(currentCore, currentAlm, latestCore).Should().BeTrue();

        // Should not nag as the latest allowed version is equal to Core.
        APILegality.LatestAllowedVersion = "23.01.30";
        ALMVersion.GetIsMismatch(currentCore, currentAlm, latestCore).Should().BeFalse();

        // Should not nag with matching Core and ALM versions when mismatch is disallowed.
        APILegality.EnableDevMode = false;
        ALMVersion.GetIsMismatch(currentCore, currentAlm, latestCore).Should().BeFalse();

        // Should nag because mismatch is disallowed and versions do not match.
        ALMVersion.GetIsMismatch(latestCore, currentAlm, latestCore).Should().BeTrue();

        // Should not nag with matching versions.
        ALMVersion.GetIsMismatch(latestCore, latestCore, latestCore).Should().BeFalse();

        APILegality.EnableDevMode = set_dev;
        APILegality.LatestAllowedVersion = set_allowed;
    }

    private static void ResetFeatureTrainerContext()
    {
        TrainerSettings.Clear();
        RecentTrainerCache.SetRecentTrainer(TrainerSettings.DefaultFallback(GameVersion.VL));
    }
}
