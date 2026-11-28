using System;
using System.IO;
using System.Windows.Forms;
using AutoModPlugins.Properties;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using PKHeX.Core.Enhancements;

namespace AutoModPlugins;

/// <summary>
/// Main Plugin with clipboard import calls.
/// 带有剪贴板导入调用的主插件。
/// </summary>
public class PasteImporter : AutoModPlugin
{
    // TODO: Check for Auto-Legality Mod Updates
    // public override string Name => "Import with Auto-Legality Mod";
    public override string Name => "使用自动化合法化插件导入";
    public override int Priority => 0;

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        var ctrl = new ToolStripMenuItem(Name)
        {
            Image = WinFormsUtil.GetIconForTheme(Resources.autolegalitymod, Application.IsDarkModeEnabled),
            ShortcutKeys = Keys.Control | Keys.I,
        };
        ctrl.Click += ImportPaste;
        ctrl.Name = "Menu_PasteImporter";
        modmenu.DropDownItems.Add(ctrl);
        ToolStripItem parent = modmenu.OwnerItem ?? ctrl;
        var currparent = parent.GetCurrentParent() ?? throw new Exception("Parent not found");
        var form = (currparent.Parent ?? throw new Exception("Parent not found")).FindForm() ?? throw new Exception("Form not found");
        form.Icon = Resources.icon;
        form.KeyDown += Downkey;
        ShowdownSetLoader.PKMEditor = PKMEditor;
        ShowdownSetLoader.SaveFileEditor = SaveFileEditor;
    }

    /// <summary>
    /// Event handler for key down events. Used for hotkeys (e.g., Generate 6 Random Pokemon).
    /// 按键按下事件的事件处理程序。用于热键（例如，生成6个随机宝可梦）。
    /// </summary>
    /// <param name="sender">Event sender. / 事件发送者。</param>
    /// <param name="e">Event arguments. / 事件参数。</param>
    private void Downkey(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode is not (Keys.NumPad6 or Keys.D6 or Keys.A) || !e.Control)
            return;
        PKM[] result = [];
        var sav = TrainerSettings.GetSavedTrainerData(SaveFileEditor.SAV.Version);
        if (e.KeyCode is not Keys.A)
        {
            // if (WinFormsUtil.Prompt(MessageBoxButtons.OKCancel, "Generate 6 Random Pokemon?") != DialogResult.OK)
            if (WinFormsUtil.Prompt(MessageBoxButtons.OKCancel, "生成6个随机宝可梦？") != DialogResult.OK)
                return;
            APILegality.RandTypes = _settings.RandomTypes;
            result = sav.GetSixRandomMons();
        }
        else
        {
            var text = GetTextShowdownData();
            if (string.IsNullOrWhiteSpace(text))
                return;
            // if (WinFormsUtil.Prompt(MessageBoxButtons.YesNo, "Make an Egg from this set?", text) != DialogResult.Yes)
            if (WinFormsUtil.Prompt(MessageBoxButtons.YesNo, "根据此组生成一个蛋？", text) != DialogResult.Yes)
                return;
            var made = sav.GenerateEgg(new RegenTemplate(ShowdownImportSupport.ParseSet(text), sav.Generation), out _);
            PKMEditor.PopulateFields(made);
        }

        const int slotIndexStart = 0;
        var slot = slotIndexStart - 1;
        foreach (var pk in result)
        {
            slot = SaveFileEditor.SAV.NextOpenBoxSlot(slot);
            if (slot == -1)
                break;
            SaveFileEditor.SAV.SetBoxSlotAtIndex(pk, slot);
        }
        SaveFileEditor.ReloadSlots();
    }

    /// <summary>
    /// Event handler to import showdown set from clipboard or file.
    /// 从剪贴板或文件导入 Showdown 数据集的事件处理程序。
    /// </summary>
    /// <param name="sender">Event sender. / 事件发送者。</param>
    /// <param name="e">Event arguments. / 事件参数。</param>
    private static void ImportPaste(object? sender, EventArgs e)
    {
        // Check for showdown data in clipboard
        var text = GetTextShowdownData();
        if (string.IsNullOrWhiteSpace(text))
            return;

        ShowdownSetLoader.Import(text);
    }

    /// <summary>
    /// Check whether the showdown text is supposed to be loaded via a text file. If so, set the clipboard to its contents.
    /// 检查 Showdown 文本是否应该通过文本文件加载。如果是，则将其内容设置到剪贴板。
    /// </summary>
    /// <returns>Output string containing the Showdown data, or null if invalid. / 包含 Showdown 数据的输出字符串，如果无效则返回 null。</returns>
    private static string? GetTextShowdownData()
    {
        bool skipClipboardCheck = (Control.ModifierKeys & Keys.Shift) == Keys.Shift;
        if (!skipClipboardCheck && Clipboard.ContainsText())
        {
            var txt = Clipboard.GetText();
            if (ShowdownUtil.IsTextShowdownData(txt))
                return txt;
            if (ShowdownTeam.IsURL(txt, out var url) && ShowdownTeam.TryGetSets(url, out var content))
                return content;
            else if (PokepasteTeam.IsURL(txt, out url) && PokepasteTeam.TryGetSets(url, out content))
                return content;
        }
        if (!WinFormsUtil.OpenSAVPKMDialog(["txt"], out var path))
        {
            // WinFormsUtil.Alert("No data provided.");
            WinFormsUtil.Alert("未提供数据。");
            return null;
        }

        if (path == null)
        {
            // WinFormsUtil.Alert("Path invalid.");
            WinFormsUtil.Alert("路径无效。");
            return null;
        }

        var text = File.ReadAllText(path).TrimEnd();
        if (ShowdownUtil.IsTextShowdownData(text))
        {
            return text;
        }

        // WinFormsUtil.Alert("Text file with invalid data provided. Please provide a text file with proper Showdown data");
        WinFormsUtil.Alert("提供的文本文件数据无效。请提供包含正确Showdown数据的文本文件");
        return null;
    }
}
