using System;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins.GUI
{
    public partial class RandomMetDateModifier : Form
    {
        public DateTime StartDate => dtpStart.Value;
        public DateTime EndDate => dtpEnd.Value;
        public bool ApplyToAllBoxes => chkAllBoxes.Checked;
        public int StartBox => (int)numStartBox.Value - 1; // 0-indexed
        public int EndBox => (int)numEndBox.Value - 1; // 0-indexed

        private readonly int MaxBoxes;

        public RandomMetDateModifier(int boxCount)
        {
            InitializeComponent();
            MaxBoxes = boxCount;

            // Default to today
            dtpEnd.Value = DateTime.Today;
            // Default start to 1 year ago? Or just today. Let's do today.
            dtpStart.Value = DateTime.Today;

            numStartBox.Maximum = MaxBoxes;
            numEndBox.Maximum = MaxBoxes;
            numEndBox.Value = MaxBoxes;

            // Set default state
            chkAllBoxes.Checked = true;
            ToggleBoxSelection(false);

            chkAllBoxes.CheckedChanged += (s, e) => ToggleBoxSelection(!chkAllBoxes.Checked);
        }

        private void ToggleBoxSelection(bool enable)
        {
            numStartBox.Enabled = enable;
            numEndBox.Enabled = enable;
            lblFromBox.Enabled = enable;
            lblToBox.Enabled = enable;
        }

        private void BtnApply_Click(object sender, EventArgs e)
        {
            if (StartDate > EndDate)
            {
                MessageBox.Show("开始日期不能晚于结束日期！", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (!chkAllBoxes.Checked && numStartBox.Value > numEndBox.Value)
            {
                MessageBox.Show("起始箱子不能大于结束箱子！", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        }

        private void BtnCancel_Click(object sender, EventArgs e)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }
}
