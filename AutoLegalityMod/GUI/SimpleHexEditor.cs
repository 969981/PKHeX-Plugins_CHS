using Microsoft.VisualBasic.Devices;
using PKHeX.Core;
using PKHeX.Core.Injection;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Timers;
using System.Windows.Forms;

namespace AutoModPlugins.GUI;

/// <summary>
/// Simple Hex Editor form.
/// 简易十六进制编辑器窗体。
/// </summary>
public partial class SimpleHexEditor : Form
{
    public byte[] Bytes;
    public readonly System.Timers.Timer refresh = new();
    private static ulong address;
    private static bool decrypt;
    private static uint block_key;
    private static int headersize;
    private readonly RWMethod method;
    private readonly PokeSysBotMini? psb;
    public decimal RefreshRate { get; private set; }
    
    /// <summary>
    /// Initializes a new instance of the <see cref="SimpleHexEditor"/> class.
    /// 初始化 <see cref="SimpleHexEditor"/> 类的新实例。
    /// </summary>
    /// <param name="originalBytes">Original bytes</param>
    /// <param name="bot">Bot interface</param>
    /// <param name="addr">Address</param>
    /// <param name="rwm">Read/Write method</param>
    /// <param name="decrypt_blk">Decrypt block flag</param>
    /// <param name="decrypt_key">Decrypt key</param>
    /// <param name="header">Header size</param>
    public SimpleHexEditor(byte[] originalBytes, PokeSysBotMini? bot = null, ulong addr = 0, RWMethod rwm = RWMethod.Heap, bool decrypt_blk = false, uint decrypt_key = 0, int header = 0, decimal refreshrate = 1000)
    {
        InitializeComponent();
        this.TranslateInterface(WinFormsTranslator.CurrentLanguage);
        PG_BlockView.Size = RTB_RAM.Size;
        RT_Timer.Value = RefreshRate = refreshrate;
        refresh.Interval = (double)RT_Timer.Value;
        refresh.Elapsed += AutoRefresh;
        refresh.AutoReset = false;
        if (addr == 0 || bot == null)
        {
            CB_AutoRefresh.Enabled = RT_Timer.Enabled = RT_Label.Enabled = false;
        }

        Bytes = originalBytes;
        address = addr;
        method = rwm;
        decrypt = decrypt_blk;
        if (decrypt)
        {
            B_Update.Enabled = false;
            RTB_RAM.ReadOnly = true;
        }

        block_key = decrypt_key;
        headersize = header;
        psb = bot;
        CB_CopyMethod.DataSource = Enum.GetValues<CopyMethod>();
        CB_CopyMethod.SelectedItem = CopyMethod.Bytes;
        RTB_RAM.Text = string.Join(" ", originalBytes.Select(z => $"{z:X2}"));
        Bytes = originalBytes;
    }

    /// <summary>
    /// Auto refreshes the data.
    /// 自动刷新数据。
    /// </summary>
    public void AutoRefresh(object? source, ElapsedEventArgs? e)
    {
        if (!CB_AutoRefresh.Checked || psb is null)
        {
            // prevent race condition between the uncheck event and auto refresh
            refresh.Stop();
            return;
        }

        try
        {
            var length = Bytes.Length;
            byte[] result;
            if (psb.com is not ICommunicatorNX cnx)
            {
                result = psb.com.ReadBytes(address, length).ToArray();
            }
            else
            {
                result = method switch
                {
                    RWMethod.Main => cnx.ReadBytesMain(address, length + headersize),
                    RWMethod.Absolute => cnx.ReadBytesAbsolute(address, length + headersize),
                    _ => psb.com.ReadBytes(address, length + headersize).ToArray(),
                };
                if (decrypt)
                {
                    DecryptBlock(block_key, result);
                    result = result[headersize..];
                }
            }

            var r_text = string.Join(" ", result.Select(z => $"{z:X2}"));
            RTB_RAM.Invoke((MethodInvoker)delegate
            {
                if (RTB_RAM.Text != r_text) // Prevent text updates if there is no update since they hinder copying
                {
                    RTB_RAM.Text = r_text;
                }
            });
            if (RT_Timer.Enabled)
            {
                RT_Timer.Invoke(
                    (MethodInvoker)delegate
                    {
                        refresh.Interval = (double)RT_Timer.Value;
                    });
            }

            refresh.Start();
        }
        catch
        {
            refresh.Start();
        }
    }

    /// <summary>
    /// Decrypts the block.
    /// 解密块。
    /// </summary>
    private static void DecryptBlock(uint key, Span<byte> block)
    {
        var rng = new SCXorShift32(key);
        for (int i = 0; i < block.Length; i++)
        {
            block[i] = (byte)(block[i] ^ rng.Next());
        }
    }

    /// <summary>
    /// Handles Update button click.
    /// 处理更新按钮点击。
    /// </summary>
    private void Update_Click(object sender, EventArgs e)
    {
        var bytestring = RTB_RAM.Text.Replace("\t", "").Replace(" ", "").Trim();
        Bytes = Decoder.StringToByteArray(bytestring);

        if (new Keyboard().CtrlKeyDown && psb?.com is var com && com is not null)
        {
            if (com is not ICommunicatorNX nx)
            {
                com.WriteBytes(Bytes, address);
            }
            else if (method == RWMethod.Main)
            {
                nx.WriteBytesMain(Bytes, address);
            }
            else if (method == RWMethod.Absolute)
            {
                nx.WriteBytesAbsolute(Bytes, address);
            }
            else
            {
                com.WriteBytes(Bytes, address);
            }
        }
        else
        {
            DialogResult = DialogResult.OK;
            Close();
        }
    }


    /// <summary>
    /// Handles Load button click.
    /// 处理加载按钮点击。
    /// </summary>
    private void B_Load_Click(object sender, EventArgs e)
    {
        OpenFileDialog Open = new()
        {
            Title = "Select a File",
            Filter = "Binary File (*.bin)|*.bin|All Files (*.*)|*.*",
            FilterIndex = 1,
            RestoreDirectory = true,
            Multiselect = false
        };
        if (Open.ShowDialog() == DialogResult.OK)
        {
            var file = Open.FileName;
            try
            {
                var bytes = File.ReadAllBytes(file);
                var r_text = string.Join(" ", bytes.Select(z => $"{z:X2}"));
                if (InvokeRequired) Invoke(() => RTB_RAM.Text = r_text);
                else RTB_RAM.Text = r_text;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error reading file: " + ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    /// <summary>
    /// Handles Save button click.
    /// 处理保存按钮点击。
    /// </summary>
    private void B_Save_Click(object sender, EventArgs e)
    {
        var bytestring = RTB_RAM.Text.Replace("\t", "").Replace(" ", "").Trim();
        Bytes = Decoder.StringToByteArray(bytestring);

        SaveFileDialog Save = new()
        {
            Filter = "Binary File (*.bin)|*.bin|All Files (*.*)|*.*",
            Title = "Save As...",
        };
        if (Save.ShowDialog() == DialogResult.OK)
        {
            FileStream fs = new(Save.FileName, FileMode.Create);
            BinaryWriter bw = new(fs);

            bw.Write(Bytes);
            fs.Close();
            bw.Close();
        }
    }

    /// <summary>
    /// Handles copy method change.
    /// 处理复制方法更改。
    /// </summary>
    private void ChangeCopyMethod(object sender, EventArgs e)
    {
        if (CB_CopyMethod.SelectedItem is not null)
            RTB_RAM.method = (CopyMethod)CB_CopyMethod.SelectedItem;
    }

    /// <summary>
    /// Handles auto refresh checkbox change.
    /// 处理自动刷新复选框更改。
    /// </summary>
    private void CB_AutoRefresh_CheckedChanged(object sender, EventArgs e)
    {
        if (CB_AutoRefresh.Checked)
        {
            B_Update.Enabled = false;
            RTB_RAM.ReadOnly = true;
            refresh.Start();
        }
        else
        {
            if (!decrypt)
            {
                B_Update.Enabled = true;
                RTB_RAM.ReadOnly = false;
            }

            // RTB_RAM.Text = string.Join(" ", Bytes.Select(z => $"{z:X2}")); // set back to the original value
            refresh.Stop();
        }
    }

    /// <summary>
    /// Handles form closing.
    /// 处理窗体关闭。
    /// </summary>
    private void SimpleHexEditor_FormClosing(object sender, FormClosingEventArgs e)
    {
        CB_AutoRefresh.Checked = false;
        refresh.Stop();
        while (refresh.Enabled)
        {
            try
            {
                refresh.Stop();
            }
            catch (Exception) { Debug.Write("form closing error"); }
        }
    }

    private void RT_Timer_ValueChanged(object sender, EventArgs e)
    {
        refresh.Interval = (double)RT_Timer.Value;
        RefreshRate = RT_Timer.Value;
    }
}

/// <summary>
/// RichTextBox with hex copy/paste support.
/// 支持十六进制复制/粘贴的 RichTextBox。
/// </summary>
internal class HexRichTextBox : RichTextBox
{
    public CopyMethod method;

    protected override bool ProcessCmdKey(ref Message msg, Keys e)
    {
        bool ctrlV = e == (Keys.Control | Keys.V);
        bool shiftIns = e == (Keys.Shift | Keys.Insert);
        bool ctrlC = e == (Keys.Control | Keys.C);
        bool ctrlX = e == (Keys.Control | Keys.X);

        if (method == CopyMethod.Integers && (ctrlV || shiftIns))
        {
            var text = Clipboard.GetText();
            {
                var split = new string[(text.Length / 2) + (text.Length % 2 == 0 ? 0 : 1)];
                for (int i = 0; i < split.Length; i++)
                {
                    split[i] = text.Substring(i * 2, (i * 2) + 2 > text.Length ? 1 : 2);
                }

                Clipboard.SetText(string.Join(" ", split));
            }
        }

        var handled = base.ProcessCmdKey(ref msg, e);
        if (method == CopyMethod.Integers)
        {
            if (ctrlC || ctrlX)
            {
                if (string.IsNullOrWhiteSpace(SelectedText))
                {
                    return false;
                }

                Clipboard.SetText(string.Concat(SelectedText.Split(' ').Reverse()));
                return true;
            }
        }

        return handled;
    }
}

/// <summary>
/// Copy method enumeration.
/// 复制方法枚举。
/// </summary>
internal enum CopyMethod
{
    Bytes,
    Integers,
}
