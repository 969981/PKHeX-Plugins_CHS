using System;
using System.Windows.Forms;
using AutoModPlugins.Properties;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

/// <summary>
/// Plugin to generate Smogon sets for the active Pokémon.
/// 为当前宝可梦生成 Smogon 招式组的插件。
/// </summary>
public class SmogonGenner : AutoModPlugin
{
    public override string Name => "Generate Smogon Sets";
    public override int Priority => 1;
    /// <summary>
    /// Whether to prompt the user before importing each set.
    /// 是否在导入每个招式组之前提示用户。
    /// </summary>
    public static bool PromptForImport { get; set; }

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        var ctrl = new ToolStripMenuItem(Name)
        {
            Name = "Menu_SmogonGenner",
            Image = WinFormsUtil.GetIconForTheme(Resources.smogongenner, Application.IsDarkModeEnabled),
        };
        modmenu.DropDownItems.Add(ctrl);
        ctrl.Click += SmogonGenning;
    }

    /// <summary>
    /// Event handler to generate Smogon sets.
    /// 生成 Smogon 招式组的事件处理程序。
    /// </summary>
    /// <param name="sender">Event sender. / 事件发送者。</param>
    /// <param name="e">Event arguments. / 事件参数。</param>
    private void SmogonGenning(object? sender, EventArgs e)
    {
        var rough = PKMEditor.PreparePKM();
        GenSmogonSets(rough);
    }

    /// <summary>
    /// Generates Smogon sets based on the provided Pokémon data.
    /// 根据提供的宝可梦数据生成 Smogon 招式组。
    /// </summary>
    /// <param name="rough">The base Pokémon data. / 基础宝可梦数据。</param>
    private static void GenSmogonSets(PKM rough)
    {
        SmogonSetGenerator info;
        try
        {
            info = new SmogonSetGenerator(rough);
        }
        catch (Exception ex)
        {
            var msg = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("SmogonGenner_Error_Obtain", "An error occured while trying to obtain the contents of the URL. This is most likely an issue with your Internet Connection. The exact error is as follows: {0}");
            WinFormsUtil.Error(string.Format(msg, ex));
            return;
        }

        if (!info.Valid || info.Sets.Count == 0)
        {
            WinFormsUtil.Error(WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("SmogonGenner_Error_NoSets", "No movesets available. Perhaps you could help out? Check the Contributions & Corrections forum.\n\nForum: https://www.smogon.com/forums/forums/contributions-corrections.388/"));
            return;
        }

        if (PromptForImport)
        {
            for (int i = 0; i < info.Sets.Count;)
            {
                var promptMsg = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("SmogonGenner_Prompt_Import", "Import this set?");
                if (DialogResult.Yes != WinFormsUtil.Prompt(MessageBoxButtons.YesNo, promptMsg, $"[{info.SetFormat[i]}] {info.SetName[i]}", info.Sets[i].Text))
                {
                    info.Sets.RemoveAt(i);
                    info.SetFormat.RemoveAt(i);
                    info.SetName.RemoveAt(i);
                    info.SetConfig.RemoveAt(i);
                    info.SetText.RemoveAt(i);
                    continue;
                }
                i++;
            }
        }

        ShowdownSetLoader.Import(info.Sets, PromptForImport);
        var source = info.PageSource switch
        {
            SmogonPageSource.FreshCache => "本地缓存（7天内）",
            SmogonPageSource.StaleCache => "离线回退缓存（最多30天，配置可能过时）",
            SmogonPageSource.Network => "Smogon 在线",
            _ => "不可用",
        };
        WinFormsUtil.Alert($"{info.Summary}\n\n数据来源：{source}");
    }
}
