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
    // public override string Name => "Generate from URL";
    public override string Name => "从URL生成";
    public override int Priority => 1;

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        var ctrl = new ToolStripMenuItem(Name) { Image = Resources.urlimport };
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
            // WinFormsUtil.Error("An error occurred while trying to obtain the contents of the URL.", $"The exact error is as follows: {ex}");
            WinFormsUtil.Error("尝试获取URL内容时发生错误。", "具体错误如下：" + ex);
            return;
        }
        if (!info.Valid)
        {
            // WinFormsUtil.Error("The data inside the URL are not valid Showdown Sets");
            WinFormsUtil.Error("URL中的数据不是有效的Showdown组");
            return;
        }
        if (info.Source == TeamPasteInfo.PasteSource.None)
        {
            // WinFormsUtil.Error("The URL provided is not from a supported website.");
            WinFormsUtil.Error("提供的URL不来自受支持的网站。");
            return;
        }

        ShowdownSetLoader.Import(info.Sets);

        // var response = $"All sets generated from the following URL: {info.URL}";
        var response = $"所有组均从以下URL生成：{info.URL}";
        WinFormsUtil.Alert(response, info.Summary);
    }
}
