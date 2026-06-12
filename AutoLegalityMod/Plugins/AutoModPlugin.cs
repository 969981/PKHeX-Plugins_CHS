using AutoModPlugins.GUI;
using AutoModPlugins.Properties;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using System;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AutoModPlugins;

/// <summary>
/// Base plugin logic; automatically adds plugin info.
/// 基础插件逻辑；自动添加插件信息。
/// </summary>
public abstract class AutoModPlugin : IPlugin
{
    private const string ParentMenuName = "Menu_AutoLegality";
    // private const string ParentMenuText = "Auto-Legality Mod";
    private const string ParentMenuText = "Auto-Legality Mod";
    private const string ParentMenuParent = "Menu_Tools";
    private const string LoggingPrefix = "[Auto-Legality Mod]";

    private readonly CancellationTokenSource Source = new();

    /// <summary>
    /// Main Plugin Variables
    /// </summary>
    /// <summary>
    /// Name of the Plugin (English/Chinese).
    /// 插件名称（英文/中文）。
    /// </summary>
    public abstract string Name { get; }
    /// <summary>
    /// Priority of the plugin in the menu (Lower value = Higher priority).
    /// 插件在菜单中的优先级（数值越小优先级越高）。
    /// </summary>
    public abstract int Priority { get; }

    // Initialized during plugin startup
    public ISaveFileProvider SaveFileEditor { get; private set; } = null!;
    protected IPKMView PKMEditor { get; private set; } = null!;
    internal static readonly string almconfig = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "almconfig.json");
    internal static PluginSettings _settings = new() { ConfigPath = almconfig };
    internal static ToolStrip Menu { get; private set; } = null!;

    /// <summary>
    /// Initializes the plugin with the provided arguments (ISaveFileProvider, IPKMView, ToolStrip).
    /// 使用提供的参数（ISaveFileProvider, IPKMView, ToolStrip）初始化插件。
    /// </summary>
    /// <param name="args">Arguments passed to the plugin during initialization. / 初始化期间传递给插件的参数。</param>
    public void Initialize(params object[] args)
    {
        Debug.WriteLine($"{LoggingPrefix} Loading {Name}");
        SaveFileEditor = (ISaveFileProvider)(Array.Find(args, z => z is ISaveFileProvider) ?? throw new Exception("Null ISaveFileProvider"));
        PKMEditor = (IPKMView)(Array.Find(args, z => z is IPKMView) ?? throw new Exception("Null IPKMView"));
        Menu = (ToolStrip)(Array.Find(args, z => z is ToolStrip) ?? throw new Exception("Null ToolStrip"));
        LoadMenuStrip(Menu);
        ApplyCurrentLanguageToMenu();

        // Load settings
        if (File.Exists(_settings.ConfigPath))
        {
            var text = File.ReadAllText(_settings.ConfigPath);
            _settings = JsonSerializer.Deserialize<PluginSettings>(text)!;
        }

        // Match PKHeX Versioning and ALM Settings only on parent plugin
        if (Priority != 0)
            return;

        Task.Run(async () =>
            {
                var (hasError, error) = await SetUpEnvironment(Source.Token).ConfigureAwait(false);
                if (hasError && error is not null)
                {
                    if (error.InvokeRequired)
                    {
                        await error.InvokeAsync(() => ShowAlmErrorDialog(error, Menu));
                    }
                    else
                    {
                        ShowAlmErrorDialog(error, Menu);
                    }
                }
            },
            Source.Token);
    }

    private static void ShowAlmErrorDialog(ALMError error, ToolStrip menu)
    {
        SystemSounds.Hand.Play();
        var res = error.ShowDialog(menu);
        if (res != DialogResult.Retry)
            return;

        var info = new ProcessStartInfo
        {
            FileName = "https://github.com/santacrab2/PKHeX-Plugins/wiki/Installing-PKHeX-Plugins",
            UseShellExecute = true,
        };
        Process.Start(info);
    }

    private async Task<(bool, ALMError?)> SetUpEnvironment(CancellationToken token)
    {
        ShowdownSetLoader.SetAPILegalitySettings(_settings);
        await TranslateInterface(token).ConfigureAwait(false);
        return CheckForMismatch();
    }

    private async Task TranslateInterface(CancellationToken token)
    {
        // ReSharper disable once SuspiciousTypeConversion.Global
        var form = ((ContainerControl)SaveFileEditor).ParentForm;
        if (form is null)
            return;

        // wait for all plugins to be loaded
        while (!form.IsHandleCreated)
            await Task.Delay(0_100, token).ConfigureAwait(false);

        if (form.InvokeRequired)
        {
            await form.InvokeAsync(() => form.TranslateInterface(WinFormsTranslator.CurrentLanguage), token);
        }
        else
        {
            form.TranslateInterface(WinFormsTranslator.CurrentLanguage);
        }

        Debug.WriteLine($"{LoggingPrefix} Translated form.");
    }

    /// <summary>
    /// Checks for version mismatch between the plugin and PKHeX.Core.
    /// 检查插件与 PKHeX.Core 之间的版本不匹配。
    /// </summary>
    /// <returns>Returns a tuple: boolean mismatch status and valid ALMError if mismatch. / 返回元组：布尔型不匹配状态以及不匹配时的 ALMError。</returns>
    private static (bool, ALMError?) CheckForMismatch()
    {
        bool mismatch = ALMVersion.GetIsMismatch();
        bool reset = ALMVersion.Versions.CoreVersionCurrent > new Version(_settings.LatestAllowedVersion);
        if (reset)
            _settings.LatestAllowedVersion = "0.0.0.0";

        _settings.EnableDevMode = _settings.EnableDevMode && !mismatch;
        if (mismatch || reset)
            _settings.Save();

        return (mismatch, mismatch ? WinFormsUtil.ALMErrorMismatch(ALMVersion.Versions) : null);
    }

    private void LoadMenuStrip(ToolStrip menuStrip)
    {
        var items = menuStrip.Items;
        if (items.Find(ParentMenuParent, false)[0] is not ToolStripDropDownItem tools)
            return;

        var toolsitems = tools.DropDownItems;
        var modmenusearch = toolsitems.Find(ParentMenuName, false);
        var modmenu = GetModMenu(tools, modmenusearch);
        AddPluginControl(modmenu);
    }

    private void ApplyCurrentLanguageToMenu()
    {
        if (Menu.Items.Find(ParentMenuParent, false)[0] is not ToolStripDropDownItem tools)
            return;

        if (tools.DropDownItems.Find(ParentMenuName, false) is not [ToolStripMenuItem modmenu, ..])
            return;

        var formName = ((ContainerControl)SaveFileEditor).ParentForm?.Name;
        if (string.IsNullOrWhiteSpace(formName))
            formName = "Main";

        var context = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage);
        TranslateMenuItem(modmenu, formName, context);
    }

    private static void TranslateMenuItem(ToolStripMenuItem item, string formName, TranslationContext context)
    {
        if (!string.IsNullOrWhiteSpace(item.Name) && !string.IsNullOrWhiteSpace(item.Text))
            item.Text = context.GetTranslatedText($"{formName}.{item.Name}", item.Text) ?? item.Text;

        foreach (var child in item.DropDownItems)
        {
            if (child is ToolStripMenuItem subItem)
                TranslateMenuItem(subItem, formName, context);
        }
    }

    private static ToolStripMenuItem GetModMenu(ToolStripDropDownItem tools, ToolStripItem[] search)
    {
        if (search.Length != 0)
            return (ToolStripMenuItem)search[0];

        var modmenu = CreateBaseGroupItem();
        tools.DropDownItems.Insert(0, modmenu);
        return modmenu;
    }

    private static ToolStripMenuItem CreateBaseGroupItem() => new(ParentMenuText)
    {
        Image = WinFormsUtil.GetIconForTheme(Resources.menuautolegality, Application.IsDarkModeEnabled), 
        Name = ParentMenuName
    };

    /// <summary>
    /// Adds the plugin control to the specified menu item.
    /// 将插件控件添加到指定的菜单项。
    /// </summary>
    /// <param name="modmenu">The "Auto-Legality Mod" parent menu item. / “自动化合法化插件”父菜单项。</param>
    protected abstract void AddPluginControl(ToolStripDropDownItem modmenu);

    /// <summary>
    /// Notification handler when a save file is loaded.
    /// 当存档文件加载时的通知处理程序。
    /// </summary>
    public virtual void NotifySaveLoaded()
    {
        Console.WriteLine($"{Name} was notified that a Save File was just loaded.");
        if (SaveFileEditor.SAV.State.Exportable)
        {   // Register the trainer data for the current save file
            _settings.DefaultOT = SaveFileEditor.SAV.OT;
            _settings.DefaultTID16 = SaveFileEditor.SAV.TID16;
            _settings.DefaultSID16 = SaveFileEditor.SAV.SID16;
        }
    }

    /// <summary>
    /// Attempts to load a file from the given file path.
    /// 尝试从给定的文件路径加载文件。
    /// </summary>
    /// <param name="filePath">Absolute path to the file. / 文件的绝对路径。</param>
    /// <returns>Returns true if handled; otherwise false. / 如果已处理则返回 true；否则返回 false。</returns>
    public virtual bool TryLoadFile(string filePath)
    {
        Console.WriteLine($"{Name} was provided with the file path, but chose to do nothing with it.");
        return false; // no action taken
    }

    /// <summary>
    /// Notification handler when the display language is changed.
    /// 当显示语言更改时的通知处理程序。
    /// </summary>
    /// <param name="language">New language code (e.g., "en", "zh"). / 新的语言代码（例如 "en", "zh"）。</param>
    public virtual void NotifyDisplayLanguageChanged(string language)
    {
        // ReSharper disable once SuspiciousTypeConversion.Global
        var form = ((ContainerControl)SaveFileEditor).ParentForm;
        form?.TranslateInterface(language);
    }
}
