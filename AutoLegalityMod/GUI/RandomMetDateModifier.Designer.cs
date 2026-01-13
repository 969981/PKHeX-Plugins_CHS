namespace AutoModPlugins.GUI
{
    partial class RandomMetDateModifier
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            this.dtpStart = new System.Windows.Forms.DateTimePicker();
            this.dtpEnd = new System.Windows.Forms.DateTimePicker();
            this.lblStart = new System.Windows.Forms.Label();
            this.lblEnd = new System.Windows.Forms.Label();
            this.grpDateRange = new System.Windows.Forms.GroupBox();
            this.grpBoxRange = new System.Windows.Forms.GroupBox();
            this.chkAllBoxes = new System.Windows.Forms.CheckBox();
            this.lblFromBox = new System.Windows.Forms.Label();
            this.lblToBox = new System.Windows.Forms.Label();
            this.numStartBox = new System.Windows.Forms.NumericUpDown();
            this.numEndBox = new System.Windows.Forms.NumericUpDown();
            this.btnApply = new System.Windows.Forms.Button();
            this.btnCancel = new System.Windows.Forms.Button();

            this.grpDateRange.SuspendLayout();
            this.grpBoxRange.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numStartBox)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numEndBox)).BeginInit();
            this.SuspendLayout();

            // 
            // grpDateRange
            // 
            this.grpDateRange.Controls.Add(this.lblStart);
            this.grpDateRange.Controls.Add(this.dtpStart);
            this.grpDateRange.Controls.Add(this.lblEnd);
            this.grpDateRange.Controls.Add(this.dtpEnd);
            this.grpDateRange.Location = new System.Drawing.Point(12, 12);
            this.grpDateRange.Name = "grpDateRange";
            this.grpDateRange.Size = new System.Drawing.Size(260, 80);
            this.grpDateRange.TabIndex = 0;
            this.grpDateRange.TabStop = false;
            this.grpDateRange.Text = "日期范围";

            // 
            // lblStart
            // 
            this.lblStart.AutoSize = true;
            this.lblStart.Location = new System.Drawing.Point(15, 25);
            this.lblStart.Name = "lblStart";
            this.lblStart.Size = new System.Drawing.Size(41, 12);
            this.lblStart.TabIndex = 0;
            this.lblStart.Text = "开始:";

            // 
            // dtpStart
            // 
            this.dtpStart.Location = new System.Drawing.Point(62, 21);
            this.dtpStart.Name = "dtpStart";
            this.dtpStart.Size = new System.Drawing.Size(180, 21);
            this.dtpStart.TabIndex = 1;

            // 
            // lblEnd
            // 
            this.lblEnd.AutoSize = true;
            this.lblEnd.Location = new System.Drawing.Point(15, 52);
            this.lblEnd.Name = "lblEnd";
            this.lblEnd.Size = new System.Drawing.Size(41, 12);
            this.lblEnd.TabIndex = 2;
            this.lblEnd.Text = "结束:";

            // 
            // dtpEnd
            // 
            this.dtpEnd.Location = new System.Drawing.Point(62, 48);
            this.dtpEnd.Name = "dtpEnd";
            this.dtpEnd.Size = new System.Drawing.Size(180, 21);
            this.dtpEnd.TabIndex = 3;

            // 
            // grpBoxRange
            // 
            this.grpBoxRange.Controls.Add(this.chkAllBoxes);
            this.grpBoxRange.Controls.Add(this.lblFromBox);
            this.grpBoxRange.Controls.Add(this.numStartBox);
            this.grpBoxRange.Controls.Add(this.lblToBox);
            this.grpBoxRange.Controls.Add(this.numEndBox);
            this.grpBoxRange.Location = new System.Drawing.Point(12, 98);
            this.grpBoxRange.Name = "grpBoxRange";
            this.grpBoxRange.Size = new System.Drawing.Size(260, 80);
            this.grpBoxRange.TabIndex = 1;
            this.grpBoxRange.TabStop = false;
            this.grpBoxRange.Text = "盒子范围";

            // 
            // chkAllBoxes
            // 
            this.chkAllBoxes.AutoSize = true;
            this.chkAllBoxes.Location = new System.Drawing.Point(17, 20);
            this.chkAllBoxes.Name = "chkAllBoxes";
            this.chkAllBoxes.Size = new System.Drawing.Size(84, 16);
            this.chkAllBoxes.TabIndex = 0;
            this.chkAllBoxes.Text = "所有盒子";
            this.chkAllBoxes.UseVisualStyleBackColor = true;

            // 
            // lblFromBox
            // 
            this.lblFromBox.AutoSize = true;
            this.lblFromBox.Location = new System.Drawing.Point(15, 48);
            this.lblFromBox.Name = "lblFromBox";
            this.lblFromBox.Size = new System.Drawing.Size(29, 12);
            this.lblFromBox.TabIndex = 1;
            this.lblFromBox.Text = "从:";

            // 
            // numStartBox
            // 
            this.numStartBox.Location = new System.Drawing.Point(50, 44);
            this.numStartBox.Minimum = new decimal(new int[] { 1, 0, 0, 0 });
            this.numStartBox.Name = "numStartBox";
            this.numStartBox.Size = new System.Drawing.Size(60, 21);
            this.numStartBox.TabIndex = 2;
            this.numStartBox.Value = new decimal(new int[] { 1, 0, 0, 0 });

            // 
            // lblToBox
            // 
            this.lblToBox.AutoSize = true;
            this.lblToBox.Location = new System.Drawing.Point(120, 48);
            this.lblToBox.Name = "lblToBox";
            this.lblToBox.Size = new System.Drawing.Size(29, 12);
            this.lblToBox.TabIndex = 3;
            this.lblToBox.Text = "到:";

            // 
            // numEndBox
            // 
            this.numEndBox.Location = new System.Drawing.Point(155, 44);
            this.numEndBox.Minimum = new decimal(new int[] { 1, 0, 0, 0 });
            this.numEndBox.Name = "numEndBox";
            this.numEndBox.Size = new System.Drawing.Size(60, 21);
            this.numEndBox.TabIndex = 4;
            this.numEndBox.Value = new decimal(new int[] { 1, 0, 0, 0 });

            // 
            // btnApply
            // 
            this.btnApply.Location = new System.Drawing.Point(116, 190);
            this.btnApply.Name = "btnApply";
            this.btnApply.Size = new System.Drawing.Size(75, 23);
            this.btnApply.TabIndex = 2;
            this.btnApply.Text = "应用";
            this.btnApply.UseVisualStyleBackColor = true;
            this.btnApply.Click += new System.EventHandler(this.BtnApply_Click);

            // 
            // btnCancel
            // 
            this.btnCancel.Location = new System.Drawing.Point(197, 190);
            this.btnCancel.Name = "btnCancel";
            this.btnCancel.Size = new System.Drawing.Size(75, 23);
            this.btnCancel.TabIndex = 3;
            this.btnCancel.Text = "取消";
            this.btnCancel.UseVisualStyleBackColor = true;
            this.btnCancel.Click += new System.EventHandler(this.BtnCancel_Click);

            // 
            // RandomMetDateModifier
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 12F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(284, 225);
            this.Controls.Add(this.btnCancel);
            this.Controls.Add(this.btnApply);
            this.Controls.Add(this.grpBoxRange);
            this.Controls.Add(this.grpDateRange);
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.Name = "RandomMetDateModifier";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
            this.Text = "随机相遇日期修改器";
            this.grpDateRange.ResumeLayout(false);
            this.grpDateRange.PerformLayout();
            this.grpBoxRange.ResumeLayout(false);
            this.grpBoxRange.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numStartBox)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numEndBox)).EndInit();
            this.ResumeLayout(false);

        }

        private System.Windows.Forms.DateTimePicker dtpStart;
        private System.Windows.Forms.DateTimePicker dtpEnd;
        private System.Windows.Forms.Label lblStart;
        private System.Windows.Forms.Label lblEnd;
        private System.Windows.Forms.GroupBox grpDateRange;
        private System.Windows.Forms.GroupBox grpBoxRange;
        private System.Windows.Forms.CheckBox chkAllBoxes;
        private System.Windows.Forms.Label lblFromBox;
        private System.Windows.Forms.Label lblToBox;
        private System.Windows.Forms.NumericUpDown numStartBox;
        private System.Windows.Forms.NumericUpDown numEndBox;
        private System.Windows.Forms.Button btnApply;
        private System.Windows.Forms.Button btnCancel;
    }
}
