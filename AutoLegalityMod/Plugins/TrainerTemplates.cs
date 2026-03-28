using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using AutoModPlugins.Properties;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
namespace AutoModPlugins;

/// <summary>
/// Plugin to generate trainer templates for various game versions.
/// 为各种游戏版本生成训练家模板的插件。
/// </summary>
public class TrainerTemplates : AutoModPlugin
{
    public override string Name => "Generate Trainer Templates";
    public override int Priority => 2;
    private static readonly string ProcessPath = Environment.ProcessPath ?? string.Empty;
    private static readonly string TrainerPath = Path.Combine(Path.GetDirectoryName(ProcessPath) ?? string.Empty, "trainers");

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        var ctrl = new ToolStripMenuItem(Name) { Image = WinFormsUtil.GetIconForTheme(Resources.trainertemplates, Application.IsDarkModeEnabled) };
        ctrl.Click += CreateTrainerTemplates;
        ctrl.Name = "Menu_TrainerTemplates";
        modmenu.DropDownItems.Add(ctrl);
    }
    /// <summary>
    /// Event handler to create trainer templates.
    /// 创建训练家模板的事件处理程序。
    /// </summary>
    /// <param name="sender">Event sender. / 事件发送者。</param>
    /// <param name="e">Event arguments. / 事件参数。</param>
    private void CreateTrainerTemplates(object? sender, EventArgs e)
    {
        if (!Directory.Exists(TrainerPath))
            Directory.CreateDirectory(TrainerPath);

        var preservesettings = ParseSettings.Settings.Handler.CheckActiveHandler;
        ParseSettings.Settings.Handler.CheckActiveHandler = false;
        var BoxData = new Span<byte>();
        for (int i = 1; i < 52; i++)
        {
            if (!Enum.IsDefined(typeof(GameVersion), (byte)i))
                continue;
            if (i == 34)
                continue;
            var gen = ((GameVersion)i).Generation == 0 ? 1 : ((GameVersion)i).Generation;
            var TID = (ushort)Random.Shared.Next(ushort.MaxValue);
            var SID = (ushort)Random.Shared.Next(ushort.MaxValue);
            while (TrainerIDVerifier.IsOTIDSuspicious(TID, SID))
            {
                TID = (ushort)Random.Shared.Next(ushort.MaxValue);
                SID = (ushort)Random.Shared.Next(ushort.MaxValue);
            }
            var text = $"Pikachu\nOT: {TrainerSettings.DefaultOT}\nTID: {Random.Shared.Next(ushort.MaxValue)}\nSID: {Random.Shared.Next(ushort.MaxValue)}\n.Version={(GameVersion)i}";
            var set = new RegenTemplate(new ShowdownSet(text), (byte)gen);

            var temp = BlankSaveFile.Get((GameVersion)i, TrainerSettings.DefaultOT);
            var result = temp.GetLegalFromSet(set);
            result.Created.WriteEncryptedDataStored(BoxData);
            File.WriteAllBytes(TrainerPath + "/" + result.Created.FileName, BoxData);
        }
        ParseSettings.Settings.Handler.CheckActiveHandler = preservesettings;

        var page = new TaskDialogPage
        {
            // Text = $"The randomized templates were created in {TrainerPath}, edit them to match your preferences."
            Text = $"已在 {TrainerPath} 创建随机化模板，您可以编辑它们以匹配您的偏好设置。"
        };
        var ok = new TaskDialogButton("OK");
        var gotofolder = new TaskDialogButton("Open Folder");
        page.AllowCancel = true;
        page.Buttons.Add(ok);
        page.Buttons.Add(gotofolder);
        gotofolder.Click += (_, _) =>
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = TrainerPath,
                UseShellExecute = true
            });
        };
        TaskDialog.ShowDialog(page);
    }

}