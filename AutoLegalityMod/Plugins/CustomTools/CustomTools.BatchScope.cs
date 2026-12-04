using System;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    private BatchScope? SelectBatchScope(SaveFile sav, string operation)
    {
        if (sav.BoxCount <= 0 || sav.BoxSlotCount <= 0)
        {
            WinFormsUtil.Alert("当前存档没有可用盒子。");
            return null;
        }
        using var form = new Form
        {
            Text = operation + " — 操作范围", Width = 470, Height = 390,
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false
        };
        var all = new RadioButton { Left = 18, Top = 18, Width = 400, Text = "全部盒子（原有默认行为）", Checked = true };
        var current = new RadioButton { Left = 18, Top = 47, Width = 400, Text = "当前盒子" };
        var range = new RadioButton { Left = 18, Top = 76, Width = 100, Text = "指定范围" };
        int currentIndex = SaveFileEditor.CurrentBox;
        current.Enabled = currentIndex >= 0 && currentIndex < sav.BoxCount;
        if (current.Enabled)
            current.Text += $"（第 {currentIndex + 1} 盒）";
        var first = new NumericUpDown { Left = 125, Top = 74, Width = 80, Minimum = 1, Maximum = sav.BoxCount, Enabled = false };
        var last = new NumericUpDown { Left = 245, Top = 74, Width = 80, Minimum = 1, Maximum = sav.BoxCount, Value = sav.BoxCount, Enabled = false };
        range.CheckedChanged += (_, _) => first.Enabled = last.Enabled = range.Checked;
        var species = new NumericUpDown { Left = 200, Top = 120, Width = 125, Minimum = 0, Maximum = sav.MaxSpeciesID };
        var shiny = new ComboBox { Left = 200, Top = 156, Width = 125, DropDownStyle = ComboBoxStyle.DropDownList };
        shiny.Items.AddRange(["不限", "仅闪光", "仅非闪光"]);
        shiny.SelectedIndex = 0;
        var legal = new ComboBox { Left = 200, Top = 194, Width = 125, DropDownStyle = ComboBoxStyle.DropDownList };
        legal.Items.AddRange(["不限", "仅合法", "仅不合法"]);
        legal.SelectedIndex = 0;
        var skipEggs = new CheckBox { Left = 18, Top = 230, Width = 300, Text = "跳过已有的蛋" };
        var ok = new Button { Left = 232, Top = 287, Width = 95, Text = "继续" };
        var cancel = new Button { Left = 337, Top = 287, Width = 95, Text = "取消", DialogResult = DialogResult.Cancel };
        BatchScope? chosen = null;
        ok.Click += (_, _) =>
        {
            int start = current.Checked ? currentIndex : range.Checked ? (int)first.Value - 1 : 0;
            int end = current.Checked ? currentIndex : range.Checked ? (int)last.Value - 1 : sav.BoxCount - 1;
            if (start > end)
            {
                WinFormsUtil.Alert("起始盒子不能大于结束盒子。");
                return;
            }
            chosen = new BatchScope(start, end, sav.BoxSlotCount, (BatchShinyFilter)shiny.SelectedIndex, (int)species.Value, skipEggs.Checked, (BatchLegalityFilter)legal.SelectedIndex);
            form.DialogResult = DialogResult.OK;
        };
        form.Controls.AddRange([all, current, range, first, last,
            new Label { Left = 212, Top = 78, Width = 30, Text = "至" },
            new Label { Left = 18, Top = 123, Width = 180, Text = "物种编号（0 = 不限）" }, species,
            new Label { Left = 18, Top = 160, Width = 180, Text = "闪光状态" }, shiny,
            new Label { Left = 18, Top = 198, Width = 180, Text = "合法性状态" }, legal, skipEggs,
            new Label { Left = 18, Top = 258, Width = 420, Text = "始终跳过受保护槽位及校验和错误个体。" },
            ok, cancel]);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        var owner = Form.ActiveForm;
        return (owner is null ? form.ShowDialog() : form.ShowDialog(owner)) == DialogResult.OK ? chosen : null;
    }
}
