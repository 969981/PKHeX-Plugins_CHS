using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SysImageFormat = System.Drawing.Imaging.ImageFormat;

namespace AutoModPlugins.GUI;

public partial class BoxReportGenerator
{
    /// <summary>
    /// Generates a PDF report using QuestPDF.
    /// 使用 QuestPDF 生成 PDF 报告。
    /// </summary>
    private void GenerateQuestPDF(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        // License is already configured by QuestPdfHelper.Probe()

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.MarginHorizontal(40);
                page.MarginVertical(30);
                page.DefaultTextStyle(x => x.FontSize(10).FontFamily(GetQuestPdfFontFamily()));

                page.Header().Text("宝可梦盒子报告 (Pokémon Box Report)")
                    .FontSize(18).Bold().FontColor(Colors.Black);

                page.Content().Column(col =>
                {
                    col.Spacing(8);

                    if (summary != null && _options.IncludeSummary)
                        ComposeQuestSummary(col, summary);

                    foreach (var entry in entries)
                    {
                        col.Item().Element(c => ComposeQuestEntry(c, entry));
                        col.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);
                    }
                });

                page.Footer().AlignCenter().Text(t =>
                {
                    t.Span("第 ").FontSize(8).FontColor(Colors.Grey.Medium);
                    t.CurrentPageNumber().FontSize(8).FontColor(Colors.Grey.Medium);
                    t.Span(" / ").FontSize(8).FontColor(Colors.Grey.Medium);
                    t.TotalPages().FontSize(8).FontColor(Colors.Grey.Medium);
                    t.Span(" 页").FontSize(8).FontColor(Colors.Grey.Medium);
                });
            });
        });

        document.GeneratePdf(path);
    }

    /// <summary>
    /// Gets a font family name suitable for QuestPDF with CJK support.
    /// 获取适用于 QuestPDF 且支持中日韩字符的字体族名称。
    /// </summary>
    private static string GetQuestPdfFontFamily()
    {
        var fontsPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        (string file, string family)[] candidates =
        [
            ("simhei.ttf", "SimHei"),
            ("msyh.ttf", "Microsoft YaHei"),
            ("msyh.ttc", "Microsoft YaHei"),
            ("simsun.ttf", "SimSun"),
            ("simkai.ttf", "KaiTi"),
        ];

        foreach (var (file, family) in candidates)
        {
            if (File.Exists(Path.Combine(fontsPath, file)))
                return family;
        }

        return "SimHei";
    }

    private void ComposeQuestSummary(ColumnDescriptor col, ReportSummary summary)
    {
        col.Item().Text("存档摘要").FontSize(12).Bold().FontColor(Colors.Blue.Darken3);
        col.Item().Text($"训练家: {summary.TrainerName} ({summary.TrainerGender}) | TID/SID: {summary.TID16}/{summary.SID16}");
        if (summary.TrainerTID7 > 0)
            col.Item().Text($"完整ID: {summary.TrainerTID7} / {summary.TrainerSID7}");
        col.Item().Text($"游戏版本: {summary.GameVersion} | 语言: {summary.Language}");
        col.Item().Text($"总数: {summary.TotalCount} | ♂: {summary.MaleCount} | ♀: {summary.FemaleCount} | 无性别: {summary.GenderlessCount}");
        col.Item().Text($"闪光: {summary.ShinyCount} | 合法: {summary.LegalCount} | 非法: {summary.IllegalCount}");
        col.Item().Text($"生成时间: {summary.GeneratedAt:yyyy-MM-dd HH:mm:ss}").FontSize(8).FontColor(Colors.Grey.Medium);

        if (summary.OriginGameCounts.Count > 0)
        {
            col.Item().Text("来源版本分布:").FontSize(9);
            foreach (var kvp in summary.OriginGameCounts.OrderByDescending(x => x.Value).Take(5))
                col.Item().Text($"  {kvp.Key}: {kvp.Value}").FontSize(8).FontColor(Colors.Grey.Medium);
        }

        col.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);
    }

    private void ComposeQuestEntry(IContainer container, PokemonReportEntry entry)
    {
        container.Column(col =>
        {
            col.Spacing(2);

            var shinyMark = entry.IsShiny ? " ★" : "";
            var alphaMark = entry.IsAlpha ? " α" : "";
            var formDisplay = !string.IsNullOrEmpty(entry.FormName) ? $" ({entry.FormName})" : "";

            // Header row: sprite + name
            col.Item().Row(row =>
            {
                if (_options.IncludeSprite && entry.SpriteImage != null)
                {
                    try
                    {
                        using var ms = new MemoryStream();
                        entry.SpriteImage.Save(ms, SysImageFormat.Png);
                        var bytes = ms.ToArray();
                        row.ConstantItem(55).AlignMiddle().Image(bytes).FitArea();
                    }
                    catch
                    {
                        row.ConstantItem(55);
                    }
                }

                row.RelativeItem().Column(nameCol =>
                {
                    nameCol.Item().Text($"#{entry.Species:D4} {entry.SpeciesName}{formDisplay}{shinyMark}{alphaMark} (Lv.{entry.Level})")
                        .FontSize(12).Bold();

                    if (!string.IsNullOrEmpty(entry.Nickname) && entry.Nickname != entry.SpeciesName)
                        nameCol.Item().Text($"昵称: {entry.Nickname}").FontSize(8).FontColor(Colors.Grey.Medium);

                    if (_options.IncludeLocationInfo && entry.BoxIndex >= 0)
                        nameCol.Item().Text($"位置: {entry.BoxName} - 槽位 {entry.SlotIndex + 1}").FontSize(8).FontColor(Colors.Grey.Medium);
                });
            });

            // Types
            ComposeQuestTypeRow(col, entry);

            if (_options.IncludeBasicInfo)
                ComposeQuestBasicInfo(col, entry);

            if (_options.IncludeMoves && entry.Moves != null)
                ComposeQuestMoves(col, entry);

            if (_options.IncludeRelearnMoves && entry.RelearnMoves != null)
            {
                var validRelearns = entry.RelearnMoves.Where(m => m != "-" && !string.IsNullOrEmpty(m)).ToList();
                if (validRelearns.Count > 0)
                    col.Item().Text($"回忆: {string.Join(", ", validRelearns)}").FontSize(8).FontColor(Colors.Teal.Darken1);
            }

            if (_options.IncludeGameSpecific)
                ComposeQuestGameSpecific(col, entry);

            if (_options.IncludeAdditionalInfo)
                ComposeQuestAdditionalInfo(col, entry);

            if (_options.IncludeRibbons && entry.RibbonInfos != null && entry.RibbonInfos.Count > 0)
                ComposeQuestRibbons(col, entry);

            if (_options.IncludeLegalityReport)
                ComposeQuestLegality(col, entry);
        });
    }

    private void ComposeQuestTypeRow(ColumnDescriptor col, PokemonReportEntry entry)
    {
        col.Item().Row(row =>
        {
            row.AutoItem().Text("属性: ").FontSize(8);
            if (entry.Type1Icon != null)
            {
                try
                {
                    using var ms = new MemoryStream();
                    entry.Type1Icon.Save(ms, SysImageFormat.Png);
                    row.ConstantItem(28).Height(12).Image(ms.ToArray()).FitArea();
                }
                catch { }
            }
            row.AutoItem().Text(entry.Type1Name).FontSize(8);
            if (!string.IsNullOrEmpty(entry.Type2Name))
            {
                row.AutoItem().Text(" / ").FontSize(8);
                if (entry.Type2Icon != null)
                {
                    try
                    {
                        using var ms = new MemoryStream();
                        entry.Type2Icon.Save(ms, SysImageFormat.Png);
                        row.ConstantItem(28).Height(12).Image(ms.ToArray()).FitArea();
                    }
                    catch { }
                }
                row.AutoItem().Text(entry.Type2Name).FontSize(8);
            }
        });
    }

    private static void ComposeQuestBasicInfo(ColumnDescriptor col, PokemonReportEntry entry)
    {
        col.Item().Text($"PID: {entry.PID:X8} | EC: {entry.EncryptionConstant:X8} | 性别: {entry.Gender}").FontSize(8);

        var natureText = entry.HasMintNature
            ? $"性格: {entry.Nature} → {entry.StatNature} ({entry.NatureStatModifier})"
            : $"性格: {entry.Nature} ({entry.NatureStatModifier})";
        col.Item().Text($"{natureText} | 特性: {entry.Ability}").FontSize(8);

        // Items & ball — with icons
        col.Item().Row(row =>
        {
            if (!string.IsNullOrEmpty(entry.HeldItem))
            {
                row.AutoItem().AlignMiddle().Text("携带物: ").FontSize(8);
                if (entry.HeldItemIcon != null)
                {
                    try
                    {
                        using var ms = new MemoryStream();
                        entry.HeldItemIcon.Save(ms, SysImageFormat.Png);
                        row.ConstantItem(16).Height(16).AlignMiddle().Image(ms.ToArray()).FitArea();
                    }
                    catch { }
                }
                row.AutoItem().AlignMiddle().Text($"{entry.HeldItem}  ").FontSize(8);
            }

            row.AutoItem().AlignMiddle().Text("精灵球: ").FontSize(8);
            if (entry.BallIcon != null)
            {
                try
                {
                    using var ms = new MemoryStream();
                    entry.BallIcon.Save(ms, SysImageFormat.Png);
                    row.ConstantItem(16).Height(16).AlignMiddle().Image(ms.ToArray()).FitArea();
                }
                catch { }
            }
            row.AutoItem().AlignMiddle().Text(entry.Ball).FontSize(8);
        });

        // Stats table
        if (entry.BaseStats != null && entry.ActualStats != null)
        {
            col.Item().PaddingTop(2).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(55);
                    for (int i = 0; i < 6; i++)
                        columns.RelativeColumn();
                });

                // Header
                table.Cell().Row(1).Column(1).Text("").FontSize(7);
                table.Cell().Row(1).Column(2).AlignCenter().Text("HP").FontSize(7).FontColor(Colors.Grey.Medium);
                table.Cell().Row(1).Column(3).AlignCenter().Text("攻击").FontSize(7).FontColor(Colors.Grey.Medium);
                table.Cell().Row(1).Column(4).AlignCenter().Text("防御").FontSize(7).FontColor(Colors.Grey.Medium);
                table.Cell().Row(1).Column(5).AlignCenter().Text("特攻").FontSize(7).FontColor(Colors.Grey.Medium);
                table.Cell().Row(1).Column(6).AlignCenter().Text("特防").FontSize(7).FontColor(Colors.Grey.Medium);
                table.Cell().Row(1).Column(7).AlignCenter().Text("速度").FontSize(7).FontColor(Colors.Grey.Medium);

                // Base stats
                table.Cell().Row(2).Column(1).Text("种族值:").FontSize(7);
                table.Cell().Row(2).Column(2).AlignCenter().Text($"{entry.BaseStats.HP}").FontSize(7);
                table.Cell().Row(2).Column(3).AlignCenter().Text($"{entry.BaseStats.ATK}").FontSize(7);
                table.Cell().Row(2).Column(4).AlignCenter().Text($"{entry.BaseStats.DEF}").FontSize(7);
                table.Cell().Row(2).Column(5).AlignCenter().Text($"{entry.BaseStats.SPA}").FontSize(7);
                table.Cell().Row(2).Column(6).AlignCenter().Text($"{entry.BaseStats.SPD}").FontSize(7);
                table.Cell().Row(2).Column(7).AlignCenter().Text($"{entry.BaseStats.SPE}").FontSize(7);

                // IVs
                table.Cell().Row(3).Column(1).Text("个体值:").FontSize(7);
                table.Cell().Row(3).Column(2).AlignCenter().Text($"{entry.IV_HP}").FontSize(7);
                table.Cell().Row(3).Column(3).AlignCenter().Text($"{entry.IV_ATK}").FontSize(7);
                table.Cell().Row(3).Column(4).AlignCenter().Text($"{entry.IV_DEF}").FontSize(7);
                table.Cell().Row(3).Column(5).AlignCenter().Text($"{entry.IV_SPA}").FontSize(7);
                table.Cell().Row(3).Column(6).AlignCenter().Text($"{entry.IV_SPD}").FontSize(7);
                table.Cell().Row(3).Column(7).AlignCenter().Text($"{entry.IV_SPE}").FontSize(7);

                // EVs
                table.Cell().Row(4).Column(1).Text("努力值:").FontSize(7);
                table.Cell().Row(4).Column(2).AlignCenter().Text($"{entry.EV_HP}").FontSize(7);
                table.Cell().Row(4).Column(3).AlignCenter().Text($"{entry.EV_ATK}").FontSize(7);
                table.Cell().Row(4).Column(4).AlignCenter().Text($"{entry.EV_DEF}").FontSize(7);
                table.Cell().Row(4).Column(5).AlignCenter().Text($"{entry.EV_SPA}").FontSize(7);
                table.Cell().Row(4).Column(6).AlignCenter().Text($"{entry.EV_SPD}").FontSize(7);
                table.Cell().Row(4).Column(7).AlignCenter().Text($"{entry.EV_SPE}").FontSize(7);

                // Actual stats
                table.Cell().Row(5).Column(1).Text("实际值:").FontSize(7);
                table.Cell().Row(5).Column(2).AlignCenter().Text($"{entry.ActualStats.HP}").FontSize(7);
                table.Cell().Row(5).Column(3).AlignCenter().Text($"{entry.ActualStats.ATK}").FontSize(7);
                table.Cell().Row(5).Column(4).AlignCenter().Text($"{entry.ActualStats.DEF}").FontSize(7);
                table.Cell().Row(5).Column(5).AlignCenter().Text($"{entry.ActualStats.SPA}").FontSize(7);
                table.Cell().Row(5).Column(6).AlignCenter().Text($"{entry.ActualStats.SPD}").FontSize(7);
                table.Cell().Row(5).Column(7).AlignCenter().Text($"{entry.ActualStats.SPE}").FontSize(7);
            });
        }

        col.Item().Text($"训练家: {entry.OT} ({entry.OriginalTrainerGender}) | 语言: {entry.TrainerLanguageName}").FontSize(8);
        col.Item().Text($"TID: {entry.TID} | SID: {entry.SID} | TSV: {entry.TSV}").FontSize(8);
        if (entry.HomeTracker > 0)
            col.Item().Text($"HOME追踪码: {entry.HomeTracker}").FontSize(8).FontColor(Colors.Teal.Darken1);
    }

    private void ComposeQuestMoves(ColumnDescriptor col, PokemonReportEntry entry)
    {
        var validMoves = entry.Moves!.Where(m => m.MoveId != 0).ToList();
        if (validMoves.Count == 0) return;

        var moveTexts = new List<string>();
        foreach (var move in validMoves)
        {
            var pp = move.PPUps > 0 ? $"{move.CurrentPP}/{move.MaxPP}(+{move.PPUps})" : $"{move.CurrentPP}/{move.MaxPP}";
            moveTexts.Add($"{move.Name} PP:{pp}");
        }
        col.Item().Text($"招式: {string.Join(" | ", moveTexts)}").FontSize(8);
    }

    private static void ComposeQuestGameSpecific(ColumnDescriptor col, PokemonReportEntry entry)
    {
        var parts = new List<string>();
        if (entry.Scale > 0)
            parts.Add($"体型: {entry.Scale}");
        else if (entry.HeightScalar > 0 || entry.WeightScalar > 0)
            parts.Add($"身高/体重: {entry.HeightScalar}/{entry.WeightScalar}");

        if (parts.Count > 0)
            col.Item().Text(string.Join(" | ", parts)).FontSize(8).FontColor(Colors.Purple.Medium);

        if (!string.IsNullOrEmpty(entry.TeraTypeCurrentName))
        {
            var teraText = entry.HasTeraTypeOverride
                ? $"太晶: {entry.TeraTypeOriginalName} → {entry.TeraTypeCurrentName}"
                : $"太晶: {entry.TeraTypeCurrentName}";
            col.Item().Text(teraText).FontSize(8).FontColor(Colors.Purple.Medium);
        }

        var otherParts = new List<string>();
        if (entry.DynamaxLevel > 0)
        {
            otherParts.Add($"极巨Lv.{entry.DynamaxLevel}");
            if (entry.CanGigantamax) otherParts.Add("超极巨");
        }
        if (entry.IsAlpha) otherParts.Add("头目(Alpha)");
        if (otherParts.Count > 0)
            col.Item().Text(string.Join(" | ", otherParts)).FontSize(8).FontColor(Colors.Purple.Medium);
    }

    private static void ComposeQuestAdditionalInfo(ColumnDescriptor col, PokemonReportEntry entry)
    {
        col.Item().Text($"来源: {entry.OriginGame} | 相遇: {entry.MetLocation} Lv.{entry.MetLevel}").FontSize(8).FontColor(Colors.Grey.Medium);
        var dateStr = entry.MetDate.HasValue ? entry.MetDate.Value.ToString("yyyy/MM/dd") : "-";
        var fateful = entry.FatefulEncounter ? " | 命中注定" : "";
        col.Item().Text($"日期: {dateStr} | 亲密度: {entry.Friendship}{fateful}").FontSize(8).FontColor(Colors.Grey.Medium);
    }

    private void ComposeQuestRibbons(ColumnDescriptor col, PokemonReportEntry entry)
    {
        // Ribbon icons row
        col.Item().Row(row =>
        {
            row.AutoItem().Text($"缎带({entry.RibbonCount}): ").FontSize(8).FontColor(Colors.Orange.Darken2);
            foreach (var ribbon in entry.RibbonInfos!)
            {
                if (ribbon.Icon != null)
                {
                    try
                    {
                        using var ms = new MemoryStream();
                        ribbon.Icon.Save(ms, SysImageFormat.Png);
                        row.ConstantItem(16).Height(16).Image(ms.ToArray()).FitArea();
                    }
                    catch { }
                }
            }
        });

        // Ribbon names
        if (entry.Ribbons != null && entry.Ribbons.Count > 0)
            col.Item().PaddingLeft(20).Text(string.Join(", ", entry.Ribbons)).FontSize(7).FontColor(Colors.Grey.Medium);
    }

    private void ComposeQuestLegality(ColumnDescriptor col, PokemonReportEntry entry)
    {
        var legalColor = entry.IsLegal ? Colors.Green.Darken1 : Colors.Red.Darken1;
        var legalText = entry.IsLegal ? "✓ 合法" : "✗ 非法";
        col.Item().Text($"合法性: {legalText}").FontSize(8).FontColor(legalColor);

        if ((_options.VerboseLegalityReport || !entry.IsLegal) && !string.IsNullOrEmpty(entry.LegalityReportVerbose))
        {
            var lines = entry.LegalityReportVerbose.Split('\n');
            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (!string.IsNullOrWhiteSpace(trimmed))
                    col.Item().PaddingLeft(20).Text(trimmed).FontSize(7).FontColor(Colors.Grey.Medium);
            }
        }
    }
}
