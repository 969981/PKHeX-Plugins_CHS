namespace AutoModPlugins.GUI;

partial class BoxReportDialog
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

    #region Windows Form Designer generated code

    private void InitializeComponent()
    {
        GB_Scope = new System.Windows.Forms.GroupBox();
        RB_AllPokemon = new System.Windows.Forms.RadioButton();
        RB_AllBoxes = new System.Windows.Forms.RadioButton();
        RB_BoxRange = new System.Windows.Forms.RadioButton();
        RB_CurrentBox = new System.Windows.Forms.RadioButton();
        RB_Party = new System.Windows.Forms.RadioButton();
        RB_CurrentPKM = new System.Windows.Forms.RadioButton();
        PNL_BoxRange = new System.Windows.Forms.Panel();
        LBL_BoxFrom = new System.Windows.Forms.Label();
        NUD_BoxFrom = new System.Windows.Forms.NumericUpDown();
        LBL_BoxTo = new System.Windows.Forms.Label();
        NUD_BoxTo = new System.Windows.Forms.NumericUpDown();
        GB_Content = new System.Windows.Forms.GroupBox();
        CHK_Summary = new System.Windows.Forms.CheckBox();
        CHK_LocationInfo = new System.Windows.Forms.CheckBox();
        CHK_GameSpecific = new System.Windows.Forms.CheckBox();
        CHK_AdditionalInfo = new System.Windows.Forms.CheckBox();
        CHK_Ribbons = new System.Windows.Forms.CheckBox();
        CHK_Legality = new System.Windows.Forms.CheckBox();
        CHK_Sprite = new System.Windows.Forms.CheckBox();
        CHK_Moves = new System.Windows.Forms.CheckBox();
        CHK_BasicInfo = new System.Windows.Forms.CheckBox();
        GB_Legality = new System.Windows.Forms.GroupBox();
        RB_LegalityVerbose = new System.Windows.Forms.RadioButton();
        RB_LegalitySimple = new System.Windows.Forms.RadioButton();
        GB_Format = new System.Windows.Forms.GroupBox();
        GB_ImageOptions = new System.Windows.Forms.GroupBox();
        RB_ImageSingleColumn = new System.Windows.Forms.RadioButton();
        RB_ImageGrid = new System.Windows.Forms.RadioButton();
        LBL_ImageFormat = new System.Windows.Forms.Label();
        CB_ImageFormat = new System.Windows.Forms.ComboBox();
        CHK_DOCX = new System.Windows.Forms.CheckBox();
        CHK_PDF = new System.Windows.Forms.CheckBox();
        CHK_PNG = new System.Windows.Forms.CheckBox();
        CHK_Markdown = new System.Windows.Forms.CheckBox();
        GB_Language = new System.Windows.Forms.GroupBox();
        CB_Language = new System.Windows.Forms.ComboBox();
        B_Export = new System.Windows.Forms.Button();
        B_Cancel = new System.Windows.Forms.Button();
        GB_Scope.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)NUD_BoxFrom).BeginInit();
        ((System.ComponentModel.ISupportInitialize)NUD_BoxTo).BeginInit();
        PNL_BoxRange.SuspendLayout();
        GB_Content.SuspendLayout();
        GB_Legality.SuspendLayout();
        GB_Format.SuspendLayout();
        GB_ImageOptions.SuspendLayout();
        GB_Language.SuspendLayout();
        SuspendLayout();
        // 
        // GB_Scope — 2-row layout with 6 scope options
        // 
        GB_Scope.Controls.Add(RB_AllPokemon);
        GB_Scope.Controls.Add(RB_AllBoxes);
        GB_Scope.Controls.Add(RB_BoxRange);
        GB_Scope.Controls.Add(RB_CurrentBox);
        GB_Scope.Controls.Add(RB_Party);
        GB_Scope.Controls.Add(RB_CurrentPKM);
        GB_Scope.Controls.Add(PNL_BoxRange);
        GB_Scope.Location = new System.Drawing.Point(12, 12);
        GB_Scope.Name = "GB_Scope";
        GB_Scope.Size = new System.Drawing.Size(560, 82);
        GB_Scope.TabIndex = 0;
        GB_Scope.TabStop = false;
        GB_Scope.Text = "范围选择 (Scope)";
        // 
        // RB_CurrentPKM
        // 
        RB_CurrentPKM.AutoSize = true;
        RB_CurrentPKM.Checked = true;
        RB_CurrentPKM.Location = new System.Drawing.Point(10, 22);
        RB_CurrentPKM.Name = "RB_CurrentPKM";
        RB_CurrentPKM.Size = new System.Drawing.Size(98, 21);
        RB_CurrentPKM.TabIndex = 0;
        RB_CurrentPKM.TabStop = true;
        RB_CurrentPKM.Text = "当前宝可梦";
        RB_CurrentPKM.UseVisualStyleBackColor = true;
        // 
        // RB_Party
        // 
        RB_Party.AutoSize = true;
        RB_Party.Location = new System.Drawing.Point(120, 22);
        RB_Party.Name = "RB_Party";
        RB_Party.Size = new System.Drawing.Size(86, 21);
        RB_Party.TabIndex = 1;
        RB_Party.Text = "当前队伍";
        RB_Party.UseVisualStyleBackColor = true;
        // 
        // RB_CurrentBox
        // 
        RB_CurrentBox.AutoSize = true;
        RB_CurrentBox.Location = new System.Drawing.Point(220, 22);
        RB_CurrentBox.Name = "RB_CurrentBox";
        RB_CurrentBox.Size = new System.Drawing.Size(86, 21);
        RB_CurrentBox.TabIndex = 2;
        RB_CurrentBox.Text = "当前盒子";
        RB_CurrentBox.UseVisualStyleBackColor = true;
        // 
        // RB_AllBoxes
        // 
        RB_AllBoxes.AutoSize = true;
        RB_AllBoxes.Location = new System.Drawing.Point(320, 22);
        RB_AllBoxes.Name = "RB_AllBoxes";
        RB_AllBoxes.Size = new System.Drawing.Size(86, 21);
        RB_AllBoxes.TabIndex = 3;
        RB_AllBoxes.Text = "全部盒子";
        RB_AllBoxes.UseVisualStyleBackColor = true;
        // 
        // RB_AllPokemon
        // 
        RB_AllPokemon.AutoSize = true;
        RB_AllPokemon.Location = new System.Drawing.Point(420, 22);
        RB_AllPokemon.Name = "RB_AllPokemon";
        RB_AllPokemon.Size = new System.Drawing.Size(110, 21);
        RB_AllPokemon.TabIndex = 4;
        RB_AllPokemon.Text = "全部宝可梦";
        RB_AllPokemon.UseVisualStyleBackColor = true;
        // 
        // RB_BoxRange — second row
        // 
        RB_BoxRange.AutoSize = true;
        RB_BoxRange.Location = new System.Drawing.Point(10, 50);
        RB_BoxRange.Name = "RB_BoxRange";
        RB_BoxRange.Size = new System.Drawing.Size(86, 21);
        RB_BoxRange.TabIndex = 5;
        RB_BoxRange.Text = "盒子范围";
        RB_BoxRange.UseVisualStyleBackColor = true;
        RB_BoxRange.CheckedChanged += RB_BoxRange_CheckedChanged;
        // 
        // PNL_BoxRange — box range NumericUpDown controls
        // 
        PNL_BoxRange.Controls.Add(LBL_BoxFrom);
        PNL_BoxRange.Controls.Add(NUD_BoxFrom);
        PNL_BoxRange.Controls.Add(LBL_BoxTo);
        PNL_BoxRange.Controls.Add(NUD_BoxTo);
        PNL_BoxRange.Location = new System.Drawing.Point(110, 48);
        PNL_BoxRange.Name = "PNL_BoxRange";
        PNL_BoxRange.Size = new System.Drawing.Size(300, 28);
        PNL_BoxRange.Visible = false;
        // 
        // LBL_BoxFrom
        // 
        LBL_BoxFrom.AutoSize = true;
        LBL_BoxFrom.Location = new System.Drawing.Point(0, 5);
        LBL_BoxFrom.Name = "LBL_BoxFrom";
        LBL_BoxFrom.Size = new System.Drawing.Size(28, 17);
        LBL_BoxFrom.Text = "从:";
        // 
        // NUD_BoxFrom
        // 
        NUD_BoxFrom.Location = new System.Drawing.Point(28, 2);
        NUD_BoxFrom.Name = "NUD_BoxFrom";
        NUD_BoxFrom.Size = new System.Drawing.Size(60, 23);
        NUD_BoxFrom.Minimum = 1;
        NUD_BoxFrom.Maximum = 32;
        NUD_BoxFrom.Value = 1;
        // 
        // LBL_BoxTo
        // 
        LBL_BoxTo.AutoSize = true;
        LBL_BoxTo.Location = new System.Drawing.Point(100, 5);
        LBL_BoxTo.Name = "LBL_BoxTo";
        LBL_BoxTo.Size = new System.Drawing.Size(28, 17);
        LBL_BoxTo.Text = "到:";
        // 
        // NUD_BoxTo
        // 
        NUD_BoxTo.Location = new System.Drawing.Point(128, 2);
        NUD_BoxTo.Name = "NUD_BoxTo";
        NUD_BoxTo.Size = new System.Drawing.Size(60, 23);
        NUD_BoxTo.Minimum = 1;
        NUD_BoxTo.Maximum = 32;
        NUD_BoxTo.Value = 1;
        // 
        // GB_Content
        // 
        GB_Content.Controls.Add(CHK_Summary);
        GB_Content.Controls.Add(CHK_LocationInfo);
        GB_Content.Controls.Add(CHK_GameSpecific);
        GB_Content.Controls.Add(CHK_AdditionalInfo);
        GB_Content.Controls.Add(CHK_Ribbons);
        GB_Content.Controls.Add(CHK_RelearnMoves);
        GB_Content.Controls.Add(CHK_Legality);
        GB_Content.Controls.Add(CHK_Sprite);
        GB_Content.Controls.Add(CHK_Moves);
        GB_Content.Controls.Add(CHK_BasicInfo);
        GB_Content.Location = new System.Drawing.Point(12, 100);
        GB_Content.Name = "GB_Content";
        GB_Content.Size = new System.Drawing.Size(560, 100);
        GB_Content.TabIndex = 1;
        GB_Content.TabStop = false;
        GB_Content.Text = "导出内容 (Content)";
        // 
        // CHK_Summary
        // 
        CHK_Summary.AutoSize = true;
        CHK_Summary.Checked = true;
        CHK_Summary.CheckState = System.Windows.Forms.CheckState.Checked;
        CHK_Summary.Location = new System.Drawing.Point(10, 22);
        CHK_Summary.Name = "CHK_Summary";
        CHK_Summary.Size = new System.Drawing.Size(75, 21);
        CHK_Summary.TabIndex = 0;
        CHK_Summary.Text = "存档摘要";
        CHK_Summary.UseVisualStyleBackColor = true;
        // 
        // CHK_BasicInfo
        // 
        CHK_BasicInfo.AutoSize = true;
        CHK_BasicInfo.Checked = true;
        CHK_BasicInfo.CheckState = System.Windows.Forms.CheckState.Checked;
        CHK_BasicInfo.Location = new System.Drawing.Point(100, 22);
        CHK_BasicInfo.Name = "CHK_BasicInfo";
        CHK_BasicInfo.Size = new System.Drawing.Size(75, 21);
        CHK_BasicInfo.TabIndex = 1;
        CHK_BasicInfo.Text = "基础信息";
        CHK_BasicInfo.UseVisualStyleBackColor = true;
        // 
        // CHK_LocationInfo
        // 
        CHK_LocationInfo.AutoSize = true;
        CHK_LocationInfo.Checked = true;
        CHK_LocationInfo.CheckState = System.Windows.Forms.CheckState.Checked;
        CHK_LocationInfo.Location = new System.Drawing.Point(190, 22);
        CHK_LocationInfo.Name = "CHK_LocationInfo";
        CHK_LocationInfo.Size = new System.Drawing.Size(75, 21);
        CHK_LocationInfo.TabIndex = 2;
        CHK_LocationInfo.Text = "位置信息";
        CHK_LocationInfo.UseVisualStyleBackColor = true;
        // 
        // CHK_Moves
        // 
        CHK_Moves.AutoSize = true;
        CHK_Moves.Checked = true;
        CHK_Moves.CheckState = System.Windows.Forms.CheckState.Checked;
        CHK_Moves.Location = new System.Drawing.Point(280, 22);
        CHK_Moves.Name = "CHK_Moves";
        CHK_Moves.Size = new System.Drawing.Size(75, 21);
        CHK_Moves.TabIndex = 3;
        CHK_Moves.Text = "招式信息";
        CHK_Moves.UseVisualStyleBackColor = true;
        // 
        // CHK_Sprite
        // 
        CHK_Sprite.AutoSize = true;
        CHK_Sprite.Checked = true;
        CHK_Sprite.CheckState = System.Windows.Forms.CheckState.Checked;
        CHK_Sprite.Location = new System.Drawing.Point(370, 22);
        CHK_Sprite.Name = "CHK_Sprite";
        CHK_Sprite.Size = new System.Drawing.Size(75, 21);
        CHK_Sprite.TabIndex = 4;
        CHK_Sprite.Text = "精灵图片";
        CHK_Sprite.UseVisualStyleBackColor = true;
        // 
        // CHK_AdditionalInfo
        // 
        CHK_AdditionalInfo.AutoSize = true;
        CHK_AdditionalInfo.Checked = true;
        CHK_AdditionalInfo.CheckState = System.Windows.Forms.CheckState.Checked;
        CHK_AdditionalInfo.Location = new System.Drawing.Point(10, 48);
        CHK_AdditionalInfo.Name = "CHK_AdditionalInfo";
        CHK_AdditionalInfo.Size = new System.Drawing.Size(75, 21);
        CHK_AdditionalInfo.TabIndex = 5;
        CHK_AdditionalInfo.Text = "附加信息";
        CHK_AdditionalInfo.UseVisualStyleBackColor = true;
        // 
        // CHK_GameSpecific
        // 
        CHK_GameSpecific.AutoSize = true;
        CHK_GameSpecific.Checked = true;
        CHK_GameSpecific.CheckState = System.Windows.Forms.CheckState.Checked;
        CHK_GameSpecific.Location = new System.Drawing.Point(100, 48);
        CHK_GameSpecific.Name = "CHK_GameSpecific";
        CHK_GameSpecific.Size = new System.Drawing.Size(87, 21);
        CHK_GameSpecific.TabIndex = 6;
        CHK_GameSpecific.Text = "游戏特殊";
        CHK_GameSpecific.UseVisualStyleBackColor = true;
        // 
        // CHK_Ribbons
        // 
        CHK_Ribbons.AutoSize = true;
        CHK_Ribbons.Location = new System.Drawing.Point(190, 48);
        CHK_Ribbons.Name = "CHK_Ribbons";
        CHK_Ribbons.Size = new System.Drawing.Size(75, 21);
        CHK_Ribbons.TabIndex = 7;
        CHK_Ribbons.Checked = true;
        CHK_Ribbons.CheckState = System.Windows.Forms.CheckState.Checked;
        CHK_Ribbons.Text = "缎带";
        CHK_Ribbons.UseVisualStyleBackColor = true;
        // 
        // CHK_RelearnMoves
        // 
        CHK_RelearnMoves = new System.Windows.Forms.CheckBox();
        CHK_RelearnMoves.AutoSize = true;
        CHK_RelearnMoves.Location = new System.Drawing.Point(280, 74);
        CHK_RelearnMoves.Name = "CHK_RelearnMoves";
        CHK_RelearnMoves.Size = new System.Drawing.Size(75, 21);
        CHK_RelearnMoves.TabIndex = 9;
        CHK_RelearnMoves.Text = "回忆技能";
        CHK_RelearnMoves.UseVisualStyleBackColor = true;
        // 
        // CHK_Legality
        // 
        CHK_Legality.AutoSize = true;
        CHK_Legality.Checked = true;
        CHK_Legality.CheckState = System.Windows.Forms.CheckState.Checked;
        CHK_Legality.Location = new System.Drawing.Point(370, 48);
        CHK_Legality.Name = "CHK_Legality";
        CHK_Legality.Size = new System.Drawing.Size(87, 21);
        CHK_Legality.TabIndex = 8;
        CHK_Legality.Text = "合法性";
        CHK_Legality.UseVisualStyleBackColor = true;
        // 
        // GB_Legality
        // 
        GB_Legality.Controls.Add(RB_LegalityVerbose);
        GB_Legality.Controls.Add(RB_LegalitySimple);
        GB_Legality.Location = new System.Drawing.Point(12, 206);
        GB_Legality.Name = "GB_Legality";
        GB_Legality.Size = new System.Drawing.Size(220, 50);
        GB_Legality.TabIndex = 2;
        GB_Legality.TabStop = false;
        GB_Legality.Text = "合法性模式";
        // 
        // RB_LegalitySimple
        // 
        RB_LegalitySimple.AutoSize = true;
        RB_LegalitySimple.Checked = true;
        RB_LegalitySimple.Location = new System.Drawing.Point(10, 22);
        RB_LegalitySimple.Name = "RB_LegalitySimple";
        RB_LegalitySimple.Size = new System.Drawing.Size(74, 21);
        RB_LegalitySimple.TabIndex = 0;
        RB_LegalitySimple.TabStop = true;
        RB_LegalitySimple.Text = "简约模式";
        RB_LegalitySimple.UseVisualStyleBackColor = true;
        // 
        // RB_LegalityVerbose
        // 
        RB_LegalityVerbose.AutoSize = true;
        RB_LegalityVerbose.Location = new System.Drawing.Point(110, 22);
        RB_LegalityVerbose.Name = "RB_LegalityVerbose";
        RB_LegalityVerbose.Size = new System.Drawing.Size(74, 21);
        RB_LegalityVerbose.TabIndex = 1;
        RB_LegalityVerbose.Text = "详细模式";
        RB_LegalityVerbose.UseVisualStyleBackColor = true;
        // 
        // GB_Format
        // 
        PNL_PdfOptions = new System.Windows.Forms.Panel();
        LBL_PdfEngine = new System.Windows.Forms.Label();
        CHK_Excel = new System.Windows.Forms.CheckBox();
        CHK_ExcelImages = new System.Windows.Forms.CheckBox();
        PNL_PdfOptions.SuspendLayout();
        GB_Format.Controls.Add(CHK_ExcelImages);
        GB_Format.Controls.Add(CHK_Excel);
        GB_Format.Controls.Add(CHK_DOCX);
        GB_Format.Controls.Add(CHK_PDF);
        GB_Format.Controls.Add(PNL_PdfOptions);
        GB_Format.Controls.Add(CHK_PNG);
        GB_Format.Controls.Add(CHK_Markdown);
        GB_Format.Location = new System.Drawing.Point(12, 262);
        GB_Format.Name = "GB_Format";
        GB_Format.Size = new System.Drawing.Size(560, 130);
        GB_Format.TabIndex = 3;
        GB_Format.TabStop = false;
        GB_Format.Text = "导出格式 (Format)";
        //
        // GB_ImageOptions
        //
        GB_ImageOptions.Controls.Add(CB_ImageFormat);
        GB_ImageOptions.Controls.Add(LBL_ImageFormat);
        GB_ImageOptions.Controls.Add(RB_ImageSingleColumn);
        GB_ImageOptions.Controls.Add(RB_ImageGrid);
        GB_ImageOptions.Location = new System.Drawing.Point(12, 400);
        GB_ImageOptions.Name = "GB_ImageOptions";
        GB_ImageOptions.Size = new System.Drawing.Size(560, 80);
        GB_ImageOptions.TabIndex = 5;
        GB_ImageOptions.TabStop = false;
        GB_ImageOptions.Text = "图片选项";
        //
        // RB_ImageGrid
        //
        RB_ImageGrid.AutoSize = true;
        RB_ImageGrid.Checked = true;
        RB_ImageGrid.Location = new System.Drawing.Point(10, 22);
        RB_ImageGrid.Name = "RB_ImageGrid";
        RB_ImageGrid.Size = new System.Drawing.Size(116, 21);
        RB_ImageGrid.TabIndex = 0;
        RB_ImageGrid.TabStop = true;
        RB_ImageGrid.Text = "三列卡片（推荐）";
        RB_ImageGrid.UseVisualStyleBackColor = true;
        //
        // RB_ImageSingleColumn
        //
        RB_ImageSingleColumn.AutoSize = true;
        RB_ImageSingleColumn.Location = new System.Drawing.Point(155, 22);
        RB_ImageSingleColumn.Name = "RB_ImageSingleColumn";
        RB_ImageSingleColumn.Size = new System.Drawing.Size(116, 21);
        RB_ImageSingleColumn.TabIndex = 1;
        RB_ImageSingleColumn.Text = "单列详情";
        RB_ImageSingleColumn.UseVisualStyleBackColor = true;
        //
        // LBL_ImageFormat
        //
        LBL_ImageFormat.AutoSize = true;
        LBL_ImageFormat.Location = new System.Drawing.Point(10, 51);
        LBL_ImageFormat.Name = "LBL_ImageFormat";
        LBL_ImageFormat.Size = new System.Drawing.Size(44, 17);
        LBL_ImageFormat.TabIndex = 2;
        LBL_ImageFormat.Text = "格式:";
        //
        // CB_ImageFormat
        //
        CB_ImageFormat.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
        CB_ImageFormat.FormattingEnabled = true;
        CB_ImageFormat.Location = new System.Drawing.Point(58, 47);
        CB_ImageFormat.Name = "CB_ImageFormat";
        CB_ImageFormat.Size = new System.Drawing.Size(150, 25);
        CB_ImageFormat.TabIndex = 3;
        // 
        // CHK_Markdown
        // 
        CHK_Markdown.AutoSize = true;
        CHK_Markdown.Location = new System.Drawing.Point(10, 22);
        CHK_Markdown.Name = "CHK_Markdown";
        CHK_Markdown.Size = new System.Drawing.Size(90, 21);
        CHK_Markdown.TabIndex = 0;
        CHK_Markdown.Text = "Markdown";
        CHK_Markdown.UseVisualStyleBackColor = true;
        // 
        // CHK_PNG
        // 
        CHK_PNG.AutoSize = true;
        CHK_PNG.Location = new System.Drawing.Point(110, 22);
        CHK_PNG.Name = "CHK_PNG";
        CHK_PNG.Size = new System.Drawing.Size(87, 21);
        CHK_PNG.TabIndex = 1;
        CHK_PNG.Text = "图片";
        CHK_PNG.UseVisualStyleBackColor = true;
        CHK_PNG.CheckedChanged += CHK_PNG_CheckedChanged;
        // 
        // CHK_PDF
        // 
        CHK_PDF.AutoSize = true;
        CHK_PDF.Checked = true;
        CHK_PDF.CheckState = System.Windows.Forms.CheckState.Checked;
        CHK_PDF.Location = new System.Drawing.Point(210, 22);
        CHK_PDF.Name = "CHK_PDF";
        CHK_PDF.Size = new System.Drawing.Size(87, 21);
        CHK_PDF.TabIndex = 2;
        CHK_PDF.Text = "PDF 文档";
        CHK_PDF.UseVisualStyleBackColor = true;
        CHK_PDF.CheckedChanged += CHK_PDF_CheckedChanged;
        // 
        // CHK_DOCX
        // 
        CHK_DOCX.AutoSize = true;
        CHK_DOCX.Location = new System.Drawing.Point(310, 22);
        CHK_DOCX.Name = "CHK_DOCX";
        CHK_DOCX.Size = new System.Drawing.Size(99, 21);
        CHK_DOCX.TabIndex = 3;
        CHK_DOCX.Text = "DOCX 文档";
        CHK_DOCX.UseVisualStyleBackColor = true;
        // 
        // CHK_Excel
        // 
        CHK_Excel.AutoSize = true;
        CHK_Excel.Location = new System.Drawing.Point(10, 48);
        CHK_Excel.Name = "CHK_Excel";
        CHK_Excel.Size = new System.Drawing.Size(99, 21);
        CHK_Excel.TabIndex = 4;
        CHK_Excel.Text = "Excel 表格";
        CHK_Excel.UseVisualStyleBackColor = true;
        CHK_Excel.CheckedChanged += CHK_Excel_CheckedChanged;
        // 
        // CHK_ExcelImages
        // 
        CHK_ExcelImages.AutoSize = true;
        CHK_ExcelImages.Location = new System.Drawing.Point(110, 48);
        CHK_ExcelImages.Name = "CHK_ExcelImages";
        CHK_ExcelImages.Size = new System.Drawing.Size(99, 21);
        CHK_ExcelImages.TabIndex = 5;
        CHK_ExcelImages.Text = "含精灵图片";
        CHK_ExcelImages.Visible = false;
        CHK_ExcelImages.UseVisualStyleBackColor = true;
        // 
        // PNL_PdfOptions — QuestPDF single-engine info panel
        // 
        PNL_PdfOptions.Controls.Add(LBL_PdfEngine);
        PNL_PdfOptions.Location = new System.Drawing.Point(10, 72);
        PNL_PdfOptions.Name = "PNL_PdfOptions";
        PNL_PdfOptions.Size = new System.Drawing.Size(440, 24);
        PNL_PdfOptions.Visible = true;
        // 
        // LBL_PdfEngine
        // 
        LBL_PdfEngine.AutoSize = true;
        LBL_PdfEngine.Location = new System.Drawing.Point(0, 3);
        LBL_PdfEngine.Name = "LBL_PdfEngine";
        LBL_PdfEngine.Size = new System.Drawing.Size(208, 17);
        LBL_PdfEngine.TabIndex = 0;
        LBL_PdfEngine.Text = "PDF 使用 QuestPDF 引擎导出";
        // 
        // GB_Language
        // 
        GB_Language.Controls.Add(CB_Language);
        GB_Language.Location = new System.Drawing.Point(252, 206);
        GB_Language.Name = "GB_Language";
        GB_Language.Size = new System.Drawing.Size(220, 50);
        GB_Language.TabIndex = 4;
        GB_Language.TabStop = false;
        GB_Language.Text = "语言 (Language)";
        // 
        // CB_Language
        // 
        CB_Language.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
        CB_Language.FormattingEnabled = true;
        CB_Language.Location = new System.Drawing.Point(10, 18);
        CB_Language.Name = "CB_Language";
        CB_Language.Size = new System.Drawing.Size(200, 25);
        CB_Language.TabIndex = 0;
        // 
        // B_Export
        // 
        B_Export.Location = new System.Drawing.Point(377, 490);
        B_Export.Name = "B_Export";
        B_Export.Size = new System.Drawing.Size(90, 30);
        B_Export.TabIndex = 5;
        B_Export.Text = "开始导出";
        B_Export.UseVisualStyleBackColor = true;
        B_Export.Click += B_Export_Click;
        // 
        // B_Cancel
        // 
        B_Cancel.Location = new System.Drawing.Point(482, 490);
        B_Cancel.Name = "B_Cancel";
        B_Cancel.Size = new System.Drawing.Size(90, 30);
        B_Cancel.TabIndex = 6;
        B_Cancel.Text = "取消";
        B_Cancel.UseVisualStyleBackColor = true;
        B_Cancel.Click += B_Cancel_Click;
        // 
        // BoxReportDialog
        // 
        AutoScaleDimensions = new System.Drawing.SizeF(7F, 17F);
        AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
        ClientSize = new System.Drawing.Size(584, 534);
        Controls.Add(B_Cancel);
        Controls.Add(B_Export);
        Controls.Add(GB_ImageOptions);
        Controls.Add(GB_Language);
        Controls.Add(GB_Format);
        Controls.Add(GB_Legality);
        Controls.Add(GB_Content);
        Controls.Add(GB_Scope);
        FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Name = "BoxReportDialog";
        StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
        Text = "宝可梦报告生成器";
        ((System.ComponentModel.ISupportInitialize)NUD_BoxFrom).EndInit();
        ((System.ComponentModel.ISupportInitialize)NUD_BoxTo).EndInit();
        PNL_BoxRange.ResumeLayout(false);
        PNL_BoxRange.PerformLayout();
        GB_Scope.ResumeLayout(false);
        GB_Scope.PerformLayout();
        GB_Content.ResumeLayout(false);
        GB_Content.PerformLayout();
        GB_Legality.ResumeLayout(false);
        GB_Legality.PerformLayout();
        GB_Format.ResumeLayout(false);
        GB_Format.PerformLayout();
        GB_ImageOptions.ResumeLayout(false);
        GB_ImageOptions.PerformLayout();
        PNL_PdfOptions.ResumeLayout(false);
        PNL_PdfOptions.PerformLayout();
        GB_Language.ResumeLayout(false);
        ResumeLayout(false);
    }

    #endregion

    private System.Windows.Forms.GroupBox GB_Scope;
    private System.Windows.Forms.RadioButton RB_AllPokemon;
    private System.Windows.Forms.RadioButton RB_AllBoxes;
    private System.Windows.Forms.RadioButton RB_BoxRange;
    private System.Windows.Forms.RadioButton RB_CurrentBox;
    private System.Windows.Forms.RadioButton RB_Party;
    private System.Windows.Forms.RadioButton RB_CurrentPKM;
    private System.Windows.Forms.Panel PNL_BoxRange;
    private System.Windows.Forms.Label LBL_BoxFrom;
    private System.Windows.Forms.NumericUpDown NUD_BoxFrom;
    private System.Windows.Forms.Label LBL_BoxTo;
    private System.Windows.Forms.NumericUpDown NUD_BoxTo;
    private System.Windows.Forms.GroupBox GB_Content;
    private System.Windows.Forms.CheckBox CHK_Summary;
    private System.Windows.Forms.CheckBox CHK_LocationInfo;
    private System.Windows.Forms.CheckBox CHK_GameSpecific;
    private System.Windows.Forms.CheckBox CHK_AdditionalInfo;
    private System.Windows.Forms.CheckBox CHK_Ribbons;
    private System.Windows.Forms.CheckBox CHK_RelearnMoves;
    private System.Windows.Forms.CheckBox CHK_Legality;
    private System.Windows.Forms.CheckBox CHK_Sprite;
    private System.Windows.Forms.CheckBox CHK_Moves;
    private System.Windows.Forms.CheckBox CHK_BasicInfo;
    private System.Windows.Forms.GroupBox GB_Legality;
    private System.Windows.Forms.RadioButton RB_LegalityVerbose;
    private System.Windows.Forms.RadioButton RB_LegalitySimple;
    private System.Windows.Forms.GroupBox GB_Format;
    private System.Windows.Forms.GroupBox GB_ImageOptions;
    private System.Windows.Forms.RadioButton RB_ImageGrid;
    private System.Windows.Forms.RadioButton RB_ImageSingleColumn;
    private System.Windows.Forms.Label LBL_ImageFormat;
    private System.Windows.Forms.ComboBox CB_ImageFormat;
    private System.Windows.Forms.CheckBox CHK_DOCX;
    private System.Windows.Forms.CheckBox CHK_PDF;
    private System.Windows.Forms.Panel PNL_PdfOptions;
    private System.Windows.Forms.Label LBL_PdfEngine;
    private System.Windows.Forms.CheckBox CHK_PNG;
    private System.Windows.Forms.CheckBox CHK_Markdown;
    private System.Windows.Forms.CheckBox CHK_Excel;
    private System.Windows.Forms.CheckBox CHK_ExcelImages;
    private System.Windows.Forms.GroupBox GB_Language;
    private System.Windows.Forms.ComboBox CB_Language;
    private System.Windows.Forms.Button B_Export;
    private System.Windows.Forms.Button B_Cancel;
}
