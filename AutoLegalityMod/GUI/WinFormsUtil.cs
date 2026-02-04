using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Media;
using System.Windows.Forms;
using AutoModPlugins.GUI;
using static PKHeX.Core.AutoMod.ALMVersion;

namespace AutoModPlugins;

/// <summary>
/// WinForms utilities.
/// WinForms 工具类。
/// </summary>
public static class WinFormsUtil
{
    /// <summary>
    /// Displays an alert dialog.
    /// 显示提示对话框。
    /// </summary>
    public static DialogResult Alert(params string[] lines)
    {
        SystemSounds.Asterisk.Play();
        string msg = string.Join(Environment.NewLine + Environment.NewLine, lines);
        return MessageBox.Show(msg, nameof(Alert), MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    /// <summary>
    /// Displays a prompt dialog.
    /// 显示确认/询问对话框。
    /// </summary>
    public static DialogResult Prompt(MessageBoxButtons btn, params string[] lines)
    {
        SystemSounds.Question.Play();
        string msg = string.Join(Environment.NewLine + Environment.NewLine, lines);
        return MessageBox.Show(msg, nameof(Prompt), btn, MessageBoxIcon.Asterisk);
    }

    /// <summary>
    /// Displays a dialog showing the details of an error.
    /// 显示显示错误详细信息的对话框。
    /// </summary>
    /// <param name="lines">User-friendly message about the error.</param>
    /// <returns>The <see cref="DialogResult"/> associated with the dialog.</returns>
    public static DialogResult Error(params string[] lines)
    {
        SystemSounds.Hand.Play();
        string msg = string.Join(Environment.NewLine + Environment.NewLine, lines);
        return MessageBox.Show(msg, nameof(Error), MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    /// <summary>
    /// Creates an ALM Error for version mismatch.
    /// 创建版本不匹配的 ALM 错误。
    /// </summary>
    public static ALMError ALMErrorMismatch(AssemblyVersions versions)
    {
        // ReSharper disable once SuspiciousTypeConversion.Global
        var msg = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("ALM_Error_Mismatch",
            "Version mismatch between ALM and PKHeX.\n\n"
            + $"Current ALM version: {versions.AlmVersionCurrent}\n"
            + $"Current PKHeX version: {versions.CoreVersionCurrent}\n\n"
            + "Click the \"Wiki\" button to learn how to fix this error.");

        msg = string.Format(msg, versions.AlmVersionCurrent, versions.CoreVersionCurrent);

        var wiki = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("Commons_Wiki", "Wiki");
        var cancel = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("Commons_Cancel", "Cancel");
        return new ALMError(msg, [wiki, cancel]);
    }

    /// <summary>
    /// Creates a basic ALM Error.
    /// 创建基本的 ALM 错误。
    /// </summary>
    public static ALMError ALMErrorBasic(string msg, bool updateButton = false)
    {
        SystemSounds.Hand.Play();
        var btn = updateButton
            ? WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("Commons_Update", "Update")
            : WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("Commons_Wiki", "Wiki");
        var cancel = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("Commons_Cancel", "Cancel");
        return new ALMError(msg, [btn, cancel]);
    }

    /// <summary>
    /// Opens a dialog to open a PKM/SAV file.
    /// 打开一个对话框以打开 PKM/SAV 文件。
    /// </summary>
    /// <param name="Extensions">Misc extensions of files supported.</param>
    /// <param name="path">Output result path</param>
    /// <returns>Result of whether or not a file is to be loaded from the output path.</returns>
    public static bool OpenSAVPKMDialog(IEnumerable<string> Extensions, out string? path)
    {
        string supported = string.Join(";", Extensions.Select(s => $"*.{s}").Concat(["*.pkm"]));
        using var ofd = new OpenFileDialog();
        var filter = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("FileDialog_Filter", 
                     "All Files|*.*"
                     + "|Supported Files (*.*)|main;*.bin;{0};*.bak"
                     + "|Save Files (*.sav)|main"
                     + "|Decrypted PKM File (*.pkm)|{0}"
                     + "|Binary File|*.bin"
                     + "|Backup File|*.bak");
        ofd.Filter = string.Format(filter, supported);
        if (ofd.ShowDialog() != DialogResult.OK)
        {
            path = null;
            return false;
        }

        path = ofd.FileName;
        return true;
    }

    /// <summary>
    /// Centers the control to the parent form.
    /// 将控件居中于父窗体。
    /// </summary>
    internal static void CenterToForm(this Control child, Control parent)
    {
        int x = parent.Location.X + ((parent.Width - child.Width) / 2);
        int y = parent.Location.Y + ((parent.Height - child.Height) / 2);
        child.Location = new Point(Math.Max(x, 0), Math.Max(y, 0));
    }

    /// <summary>
    /// Gets the first form of the specified type.
    /// 获取指定类型的第一个窗体。
    /// </summary>
    public static T? FirstFormOfType<T>()
        where T : Form => FormsOfType<T>().FirstOrDefault();

    /// <summary>
    /// Gets all forms of the specified type.
    /// 获取指定类型的所有窗体。
    /// </summary>
    public static IEnumerable<T> FormsOfType<T>()
        where T : Form => Application.OpenForms.OfType<T>();

    internal static Bitmap GetIconForTheme(Bitmap bmp, bool invert)
    {
        if (!invert) return bmp;
        var dark = new Bitmap(bmp);

        var (h, w) = (dark.Height, dark.Width);

        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var color = dark.GetPixel(x, y);
                var inv = Color.FromArgb(color.A, 0xFF - color.R, 0xFF - color.G, 0xFF - color.B);
                dark.SetPixel(x, y, inv);
            }
        }

        return dark;
    }
}
