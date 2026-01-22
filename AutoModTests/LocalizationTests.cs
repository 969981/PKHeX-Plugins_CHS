using System.Globalization;
using AutoModPlugins;
using PKHeX.Core;
using Xunit;

namespace AutoModTests;

public class LocalizationTests
{
    static LocalizationTests()
    {
        // Ensure resources are loaded
        TestUtil.InitializePKHeXEnvironment();
    }

    [Fact]
    public void VerifyEnglishLocalization()
    {
        VerifyLocalization("en", "URLGenning_Alert_Success", "All sets generated from the following URL: {0}");
        VerifyLocalization("en", "LegalizeBoxes_Alert_Success", "Legalized Active Pokemon!");
    }

    [Fact]
    public void VerifySimplifiedChineseLocalization()
    {
        VerifyLocalization("zh", "URLGenning_Alert_Success", "所有组均从以下URL生成：{0}");
        VerifyLocalization("zh", "LegalizeBoxes_Alert_Success", "已合法化当前宝可梦！");
    }

    [Fact]
    public void VerifyTraditionalChineseLocalization()
    {
        VerifyLocalization("zh-TW", "URLGenning_Alert_Success", "所有組均從以下URL生成：{0}");
        VerifyLocalization("zh-TW", "LegalizeBoxes_Alert_Success", "已合法化當前寶可夢！");
    }

    [Fact]
    public void VerifyFallbackBehavior()
    {
        // Use a language that likely doesn't have specific keys, assuming 'de' just falls back for new keys if not updated yet
        // However, we updated 'de' to have the English fallback. So we test that it returns the expected fallback.
        VerifyLocalization("de", "URLGenning_Alert_Success", "All sets generated from the following URL: {0}");
    }

    private void VerifyLocalization(string lang, string key, string expected)
    {
        var context = WinFormsTranslator.GetContext(lang);
        var actual = context.GetTranslatedText(key, null); // Pass null as fallback to ensure it exists in the dictionary
        Assert.NotNull(actual);
        Assert.Equal(expected, actual);
    }
}
