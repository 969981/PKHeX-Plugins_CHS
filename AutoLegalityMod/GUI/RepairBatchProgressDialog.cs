using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins.GUI;

/// <summary>Modal owner lock; never close or release the editor while repair is running.</summary>
internal sealed class RepairBatchProgressDialog : Form
{
    private readonly Func<CancellationToken, Action<RepairBatchProgress>, Task<RepairBatchReport>> run;
    private readonly CancellationTokenSource cancellation = new();
    private readonly ProgressBar bar = new() { Dock = DockStyle.Fill, Minimum = 0, Maximum = 1 };
    private readonly Label status = new() { Dock = DockStyle.Fill, Text = "准备中 / Preparing…" };
    private readonly Button cancel = new() { Text = "取消 / Cancel", AutoSize = true };
    private bool running = true;
    internal RepairBatchReport? Report { get; private set; }
    internal Exception? Error { get; private set; }

    internal RepairBatchProgressDialog(Func<CancellationToken, Action<RepairBatchProgress>, Task<RepairBatchReport>> run)
    {
        this.run = run;
        Text = "批量合法化 / Batch repair";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(550, 172);
        MinimumSize = new Size(440, 190);
        AutoScaleMode = AutoScaleMode.Dpi;
        ShowInTaskbar = false;
        MaximizeBox = false;
        MinimizeBox = false;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.Add(cancel);
        layout.Controls.Add(status, 0, 0);
        layout.Controls.Add(bar, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        Controls.Add(layout);
        cancel.Click += (_, _) => RequestCancel();
        FormClosing += (_, e) =>
        {
            if (!running) return;
            e.Cancel = true;
            RequestCancel();
        };
        Shown += async (_, _) =>
        {
            try { Report = await this.run(cancellation.Token, UpdateProgress); }
            catch (Exception ex) { Error = ex; }
            finally
            {
                running = false;
                Close();
            }
        };
    }

    private void RequestCancel()
    {
        if (!running || cancellation.IsCancellationRequested) return;
        cancel.Enabled = false;
        cancellation.Cancel();
        status.Text = "正在取消；保留已写入盒位。 / Cancelling; completed writes retained.";
    }

    private void UpdateProgress(RepairBatchProgress p)
    {
        bar.Maximum = Math.Max(1, p.TotalSlots);
        bar.Value = Math.Min(bar.Maximum, p.ProcessedSlots);
        if (!cancellation.IsCancellationRequested)
            status.Text = $"已扫描 / Processed: {p.ProcessedSlots}/{p.TotalSlots}\n" +
                $"Box {p.Box + 1}, Slot {p.Slot + 1} | {p.Outcome}\n已写入 / Written: {p.Written}";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) cancellation.Dispose();
        base.Dispose(disposing);
    }
}
