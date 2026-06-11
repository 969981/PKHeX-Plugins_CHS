using System;
using System.Threading;
using System.Windows.Forms;

namespace AutoModPlugins.GUI;

/// <summary>
/// Status bar form for Auto Legality Mod.
/// 自动合法性模组的状态栏窗体。
/// </summary>
public partial class ALMStatusBar : Form
{
    private readonly CancellationTokenSource _cancellation = new();
    private int _count;
    private int _maxTasks;
    private bool _completed;

    public CancellationToken CancellationToken => _cancellation.Token;

    /// <summary>
    /// Gets or sets the current count.
    /// 获取或设置当前计数。
    /// </summary>
    public int Count
    {
        get => _count;
        set
        {
            _count = value;
            pb_status.Value = Math.Min(_count, pb_status.Maximum);
            L_status.Text = $"{_count}/{_maxTasks} completed";
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ALMStatusBar"/> class.
    /// 初始化 <see cref="ALMStatusBar"/> 类的新实例。
    /// </summary>
    /// <param name="title">Window title</param>
    /// <param name="amountOftasks">Total number of tasks</param>
    public ALMStatusBar(string title, int amountOftasks)
    {
        InitializeComponent();
        this.Text = title;
        _maxTasks = amountOftasks;
        pb_status.Maximum = amountOftasks;
        Count = 0;
        FormClosing += HandleFormClosing;
    }

    public void Complete()
    {
        _completed = true;
        Close();
    }

    private void HandleFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_completed)
            _cancellation.Cancel();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cancellation.Dispose();
            components?.Dispose();
        }
        base.Dispose(disposing);
    }
}
