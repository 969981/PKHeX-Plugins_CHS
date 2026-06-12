using System.Globalization;
using AutoModPlugins;
using PKHeX.Core;
using System.Windows.Forms;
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

    [Fact]
    public void PluginInitialize_LocalizesNewMenuItemsToCurrentPKHeXLanguage()
    {
        var originalLanguage = GameInfo.CurrentLanguage;
        GameInfo.CurrentLanguage = "zh-Hans";

        try
        {
            using var form = new Form { Name = "Main" };
            using var menu = new MenuStrip();
            var tools = new ToolStripMenuItem("Tools") { Name = "Menu_Tools" };
            menu.Items.Add(tools);
            form.Controls.Add(menu);

            var saveProvider = new FakeSaveFileProvider();
            form.Controls.Add(saveProvider);

            var plugin = new LivingDex();
            plugin.Initialize(saveProvider, new FakePkmView(), menu);

            var parentMenu = Assert.Single(tools.DropDownItems.Find("Menu_AutoLegality", false));
            var childMenu = Assert.Single(((ToolStripMenuItem)parentMenu).DropDownItems.Find("Menu_LivingDex", false));

            var context = WinFormsTranslator.GetContext("zh-Hans");
            Assert.Equal(context.GetTranslatedText("Main.Menu_AutoLegality", "Auto-Legality Mod"), parentMenu.Text);
            Assert.Equal(context.GetTranslatedText("Main.Menu_LivingDex", "Generate Living Dex"), childMenu.Text);
        }
        finally
        {
            GameInfo.CurrentLanguage = originalLanguage;
        }
    }

    [Fact]
    public void NotifyDisplayLanguageChanged_UpdatesPluginMenuLanguage()
    {
        var originalLanguage = GameInfo.CurrentLanguage;
        GameInfo.CurrentLanguage = "en";

        try
        {
            using var form = new Form { Name = "Main" };
            using var menu = new MenuStrip();
            var tools = new ToolStripMenuItem("Tools") { Name = "Menu_Tools" };
            menu.Items.Add(tools);
            form.Controls.Add(menu);

            var saveProvider = new FakeSaveFileProvider();
            form.Controls.Add(saveProvider);

            var plugin = new LivingDex();
            plugin.Initialize(saveProvider, new FakePkmView(), menu);
            plugin.NotifyDisplayLanguageChanged("zh-Hans");

            var childMenu = Assert.Single(
                ((ToolStripMenuItem)Assert.Single(tools.DropDownItems.Find("Menu_AutoLegality", false)))
                .DropDownItems.Find("Menu_LivingDex", false));

            var context = WinFormsTranslator.GetContext("zh-Hans");
            Assert.Equal(context.GetTranslatedText("Main.Menu_LivingDex", "Generate Living Dex"), childMenu.Text);
        }
        finally
        {
            GameInfo.CurrentLanguage = originalLanguage;
        }
    }

    private void VerifyLocalization(string lang, string key, string expected)
    {
        var context = WinFormsTranslator.GetContext(lang);
        var actual = context.GetTranslatedText(key, null); // Pass null as fallback to ensure it exists in the dictionary
        Assert.NotNull(actual);
        Assert.Equal(expected, actual);
    }

    private sealed class FakeSaveFileProvider : UserControl, ISaveFileProvider
    {
        public SaveFile SAV { get; } = new SAV9SV();
        public int CurrentBox => 0;
        public void ReloadSlots() { }
    }

    private sealed class FakePkmView : IPKMView
    {
        public PKM Data { get; } = new PK9();
        public bool Unicode => true;
        public bool HaX => false;
        public bool ChangingFields { get; set; }
        public PKM PreparePKM(bool click = true) => Data;
        public bool EditsComplete => true;
        public void PopulateFields(PKM pk, bool focus = true, bool skipConversionCheck = false) { }
        public void NotifyWasExported(PKM pk) { }
    }
}
