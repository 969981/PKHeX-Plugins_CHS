using System;
using System.Windows.Forms;
using AutoModPlugins.GUI;
using AutoModPlugins.Properties;

namespace AutoModPlugins;

/// <summary>
/// Partial class for CustomTools - Box Report functionality.
/// CustomTools 的分部类 - 盒子报告功能。
/// </summary>
public partial class CustomTools
{
    /// <summary>
    /// Event handler to show the Box Report dialog.
    /// 显示盒子报告对话框的事件处理程序。
    /// </summary>
    private void ShowBoxReportDialog(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        using var dialog = new BoxReportDialog(SaveFileEditor, PKMEditor);
        dialog.ShowDialog();
    }
}
