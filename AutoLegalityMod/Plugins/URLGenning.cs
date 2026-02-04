using System;
using System.Windows.Forms;
using AutoModPlugins.Properties;
using PKHeX.Core.Enhancements;

namespace AutoModPlugins;

/// <summary>
/// Plugin to generate Pokémon sets from a URL (Showdown/PokePaste).
/// 从 URL (Showdown/PokePaste) 生成宝可梦组的插件。
/// </summary>
public class URLGenning : AutoModPlugin
{
    public override string Name => "Generate from URL";
    public override int Priority => 1;

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        var ctrl = new ToolStripMenuItem(Name) { Image = WinFormsUtil.GetIconForTheme(Resources.urlimport, Application.IsDarkModeEnabled) };
        ctrl.Click += URLGen;
        ctrl.Name = "Menu_URLGenning";
        modmenu.DropDownItems.Add(ctrl);
    }

    /// <summary>
    /// Event handler to generate sets from a URL in the clipboard.
    /// 从剪贴板中的 URL 生成组的事件处理程序。
    /// </summary>
    /// <param name="sender">Event sender. / 事件发送者。</param>
    /// <param name="e">Event arguments. / 事件参数。</param>
    private static void URLGen(object? sender, EventArgs e)
    {
        var url = Clipboard.GetText().Trim();
        TeamPasteInfo info;
        try
        {
            info = new TeamPasteInfo(url);
        }
        catch (Exception ex)
        {
            var msg = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("URLGenning_Error_Obtain", "An error occurred while trying to obtain the contents of the URL. The exact error is as follows: {0}");
            WinFormsUtil.Error(string.Format(msg, ex));
            return;
        }
        if (!info.Valid)
        {
            WinFormsUtil.Error(WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("URLGenning_Error_Invalid", "The data inside the URL are not valid Showdown Sets"));
            return;
        }
        if (info.Source == TeamPasteInfo.PasteSource.None)
        {
            WinFormsUtil.Error(WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("URLGenning_Error_Unsupported", "The URL provided is not from a supported website."));
            return;
        }

        ShowdownSetLoader.Import(info.Sets);

        var response = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("URLGenning_Alert_Success", "All sets generated from the following URL: {0}");
        WinFormsUtil.Alert(string.Format(response, info.URL), info.Summary);
    }
}
