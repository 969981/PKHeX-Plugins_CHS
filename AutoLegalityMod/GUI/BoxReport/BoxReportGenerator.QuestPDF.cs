using System;
using System.Collections.Generic;
using System.Linq;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AutoModPlugins.GUI;

internal enum QuestPdfLayoutMode { Automatic, Normal, Lazy, LazyWithCache }

public partial class BoxReportGenerator
{
    /// <summary>
    /// Generates a PDF report using QuestPDF.
    /// 使用 QuestPDF 生成 PDF 报告。
    /// </summary>
    internal const int QuestPdfLazyEntryThreshold = 300;
    internal const int QuestPdfCachedEntryLimit = 6000;

    // Use cached lazy layout within the measured range; retain low-memory layout beyond it.
    internal static QuestPdfLayoutMode SelectQuestPdfLayout(int count) => count switch
    {
        < QuestPdfLazyEntryThreshold => QuestPdfLayoutMode.Normal,
        <= QuestPdfCachedEntryLimit => QuestPdfLayoutMode.LazyWithCache,
        _ => QuestPdfLayoutMode.Lazy,
    };

    internal QuestPdfLayoutMode PdfLayoutOverride { get; set; } = QuestPdfLayoutMode.Automatic;

    internal QuestPdfLayoutMode ResolveQuestPdfLayout(int count) =>
        PdfLayoutOverride != QuestPdfLayoutMode.Automatic ? PdfLayoutOverride : _options.PdfStrategy switch
        {
            PdfPerformanceStrategy.Automatic => SelectQuestPdfLayout(count),
            PdfPerformanceStrategy.Fast => count < QuestPdfLazyEntryThreshold
                ? QuestPdfLayoutMode.Normal : QuestPdfLayoutMode.LazyWithCache,
            PdfPerformanceStrategy.LowMemory => QuestPdfLayoutMode.Lazy,
            _ => throw new ArgumentOutOfRangeException(nameof(_options.PdfStrategy)),
        };

    private void GenerateQuestPDF(List<PokemonReportEntry> entries, string path, ReportSummary? summary) =>
        GenerateQuestPdfWithLayout(entries, path, summary, ResolveQuestPdfLayout(entries.Count));

    // Internal comparison seam; explicit layout bypasses user strategy.
    internal void GenerateQuestPdfWithLayout(List<PokemonReportEntry> entries, string path, ReportSummary? summary,
        QuestPdfLayoutMode mode) =>
        GenerateQuestPdfWithLayoutCore(entries, path, summary, mode, null, includeTrainer: true);

    private void GenerateQuestPdfWithLayoutCore(List<PokemonReportEntry> entries, string path,
        ReportSummary? summary, QuestPdfLayoutMode mode, string? volumeLabel, bool includeTrainer = false)
    {
        if (!QuestPdfHelper.IsAvailable)
            throw new InvalidOperationException(QuestPdfHelper.UnavailableReason ?? "QuestPDF unavailable");
        var text = ReportText;
        var fontFamilies = QuestPdfHelper.GetFontFamilies(_languageId);
        var images = new QuestPdfImageCache(_sharedReportImages);
        if (mode == QuestPdfLayoutMode.Automatic)
            mode = SelectQuestPdfLayout(entries.Count);

        // License is already configured by QuestPdfHelper.Probe()

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.MarginHorizontal(40);
                page.MarginVertical(30);
                page.DefaultTextStyle(x => x.FontSize(10).FontFamily(fontFamilies));

                page.Header().Text(volumeLabel == null ? text.Title : $"{text.Title} · {volumeLabel}")
                    .FontSize(18).Bold().FontColor(Colors.Black);

                page.Content().Column(col =>
                {
                    col.Spacing(8);

                    if (summary != null && _options.IncludeSummary)
                        ComposeQuestSummary(col, summary);
                    if (includeTrainer && _pdfTrainerSnapshot is { } trainer)
                        ComposeQuestTrainerData(col, trainer, images);

                    foreach (var entry in entries)
                    {
                        var item = col.Item();
                        switch (mode)
                        {
                            case QuestPdfLayoutMode.Normal:
                                item.Element(c => ComposeQuestEntry(c, entry, images));
                                break;
                            case QuestPdfLayoutMode.Lazy:
                                item.Lazy(c => ComposeQuestEntry(c, entry, images));
                                break;
                            case QuestPdfLayoutMode.LazyWithCache:
                                item.LazyWithCache(c => ComposeQuestEntry(c, entry, images));
                                break;
                            default:
                                throw new ArgumentOutOfRangeException(nameof(mode));
                        }
                        col.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);
                    }
                });

                page.Footer().AlignCenter().Text(t =>
                {
                    t.Span(text.PagePrefix).FontSize(8).FontColor(Colors.Grey.Medium);
                    t.CurrentPageNumber().FontSize(8).FontColor(Colors.Grey.Medium);
                    t.Span(" / ").FontSize(8).FontColor(Colors.Grey.Medium);
                    t.TotalPages().FontSize(8).FontColor(Colors.Grey.Medium);
                    if (!string.IsNullOrEmpty(text.PageSuffix))
                        t.Span(text.PageSuffix).FontSize(8).FontColor(Colors.Grey.Medium);
                });
            });
        });

        document.GeneratePdf(path);
    }

    private void ComposeQuestTrainerData(ColumnDescriptor col, TrainerReportSnapshot trainer, QuestPdfImageCache images)
    {
        string L(string zh, string en) => _languageId is 9 or 10 ? zh : en;
        if (_options.IncludeTrainerCurrency)
        {
            col.Item().Text(L("训练家资金与点数（全存档）", "Trainer currencies (whole save)")).FontSize(12).Bold().FontColor(Colors.Blue.Darken3);
            foreach (var row in trainer.Currency)
                col.Item().Text($"{TrainerReportSnapshot.CurrencyName(row.Key, _languageId)}: {row.Value:N0}");
        }
        if (_options.IncludeTrainerInventory)
        {
            col.Item().Text(L("训练家背包（全存档）", "Trainer inventory (whole save)")).FontSize(12).Bold().FontColor(Colors.Blue.Darken3);
            col.Item().Text($"{L("道具条目", "Item entries")}: {trainer.Inventory.Count:N0} | {L("合计数量", "Total quantity")}: {trainer.Inventory.Sum(x => x.Count):N0}").FontSize(9);
            if (trainer.Inventory.Count == 0)
                col.Item().Text(L("背包无非零道具", "No nonzero bag items")).FontSize(9);
            foreach (var pouch in trainer.Inventory.GroupBy(x => x.Pouch))
            {
                col.Item().EnsureSpace(55).Text($"{TrainerReportSnapshot.PouchName(pouch.Key, _languageId)} ({pouch.Count()})").FontSize(10).Bold().FontColor(Colors.Teal.Darken2);
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(c => { c.ConstantColumn(58); c.RelativeColumn(); c.ConstantColumn(80); });
                    table.Header(h =>
                    {
                        h.Cell().Background(Colors.Grey.Lighten3).Padding(3).Text("ID").Bold();
                        h.Cell().Background(Colors.Grey.Lighten3).Padding(3).Text(L("道具名称", "Item name")).Bold();
                        h.Cell().Background(Colors.Grey.Lighten3).Padding(3).AlignRight().Text(L("数量", "Quantity")).Bold();
                    });
                    foreach (var item in pouch)
                    {
                        table.Cell().BorderBottom(0.4f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text(item.ItemId.ToString()).FontSize(8);
                        table.Cell().BorderBottom(0.4f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text(item.Name).FontSize(8);
                        table.Cell().BorderBottom(0.4f).BorderColor(Colors.Grey.Lighten2).Padding(3).AlignRight().Text(item.Count.ToString("N0")).FontSize(8);
                    }
                });
            }
        }
        col.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);
    }

    private void ComposeQuestSummary(ColumnDescriptor col, ReportSummary summary)
    {
        var text = ReportText;
        col.Item().Text(text.SaveSummary).FontSize(12).Bold().FontColor(Colors.Blue.Darken3);
        col.Item().Text($"{text.Trainer}: {summary.TrainerName} ({summary.TrainerGender}) | TID/SID: {summary.TID16}/{summary.SID16}");
        if (summary.TrainerTID7 > 0)
            col.Item().Text($"{text.FullId}: {summary.TrainerTID7} / {summary.TrainerSID7}");
        col.Item().Text($"{text.GameVersion}: {summary.GameVersion} | {text.Language}: {summary.Language}");
        col.Item().Text($"{text.TotalPokemon}: {summary.TotalCount} | {text.Male}: {summary.MaleCount} | {text.Female}: {summary.FemaleCount} | {text.Genderless}: {summary.GenderlessCount}");
        col.Item().Text($"{text.Shiny}: {summary.ShinyCount} | {text.Legal}: {summary.LegalCount} | {text.Illegal}: {summary.IllegalCount}");
        col.Item().Text($"{text.GeneratedAt}: {summary.GeneratedAt:yyyy-MM-dd HH:mm:ss}").FontSize(8).FontColor(Colors.Grey.Medium);

        if (summary.OriginGameCounts.Count > 0)
        {
            col.Item().Text($"{text.OriginGameDistribution}:").FontSize(9);
            foreach (var kvp in summary.OriginGameCounts.OrderByDescending(x => x.Value).Take(5))
                col.Item().Text($"  {kvp.Key}: {kvp.Value}").FontSize(8).FontColor(Colors.Grey.Medium);
        }

        col.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);
    }

    private void ComposeQuestEntry(IContainer container, PokemonReportEntry entry, QuestPdfImageCache images)
    {
        var text = ReportText;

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
                        var image = images.GetOrAdd(entry.SpriteImage);
                        row.ConstantItem(55).AlignMiddle().Image(image).FitArea();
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
                        nameCol.Item().Text($"{text.Nickname}: {entry.Nickname}").FontSize(8).FontColor(Colors.Grey.Medium);

                    if (_options.IncludeLocationInfo && entry.BoxIndex >= 0)
                        nameCol.Item().Text($"{text.Location}: {entry.BoxName} - {text.Slot} {entry.SlotIndex + 1}").FontSize(8).FontColor(Colors.Grey.Medium);
                });
            });

            // Types
            ComposeQuestTypeRow(col, entry, images);

            if (_options.IncludeBasicInfo)
                ComposeQuestBasicInfo(col, entry, images);

            ComposeQuestAdvancedInfo(col, entry);

            if (_options.IncludeMoves && entry.Moves != null)
                ComposeQuestMoves(col, entry);

            if (_options.IncludeRelearnMoves && entry.RelearnMoves != null)
            {
                var validRelearns = entry.RelearnMoves.Where(m => m != "-" && !string.IsNullOrEmpty(m)).ToList();
                if (validRelearns.Count > 0)
                    col.Item().Text($"{text.RelearnMoves}: {string.Join(", ", validRelearns)}").FontSize(8).FontColor(Colors.Teal.Darken1);
            }

            if (_options.IncludeGameSpecific)
                ComposeQuestGameSpecific(col, entry);

            if (_options.IncludeAdditionalInfo)
                ComposeQuestAdditionalInfo(col, entry);

            if (_options.IncludeRibbons && entry.RibbonInfos != null && entry.RibbonInfos.Count > 0)
                ComposeQuestRibbons(col, entry, images);

            if (_options.IncludeLegalityReport)
                ComposeQuestLegality(col, entry);
        });
    }

    private void ComposeQuestTypeRow(ColumnDescriptor col, PokemonReportEntry entry, QuestPdfImageCache images)
    {
        var text = ReportText;
        col.Item().Row(row =>
        {
            row.AutoItem().Text($"{text.Type}: ").FontSize(8);
            if (entry.Type1Icon != null)
            {
                try
                {
                    var image = images.GetOrAdd(entry.Type1Icon);
                    row.ConstantItem(28).Height(12).Image(image).FitArea();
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
                        var image = images.GetOrAdd(entry.Type2Icon);
                    row.ConstantItem(28).Height(12).Image(image).FitArea();
                    }
                    catch { }
                }
                row.AutoItem().Text(entry.Type2Name).FontSize(8);
            }
        });
    }

    private void ComposeQuestBasicInfo(ColumnDescriptor col, PokemonReportEntry entry, QuestPdfImageCache images)
    {
        var text = ReportText;
        var statLabels = GetReportStatLabels();

        col.Item().Text($"{text.Gender}: {entry.Gender}").FontSize(8);

        if (entry.FieldCapabilities.Nature)
        {
            var natureText = entry.HasMintNature
                ? $"{text.Nature}: {entry.Nature} → {entry.StatNature} ({entry.NatureStatModifier})"
                : $"{text.Nature}: {entry.Nature} ({entry.NatureStatModifier})";
            col.Item().Text(natureText).FontSize(8);
        }

        if (entry.FieldCapabilities.Characteristic && !string.IsNullOrEmpty(entry.Characteristic))
            col.Item().Text($"{text.Characteristic}: {entry.Characteristic}").FontSize(8);
        if (entry.FieldCapabilities.Ability)
            col.Item().Text($"{text.Ability}: {entry.Ability}").FontSize(8);

        // Items & ball — with icons
        col.Item().Row(row =>
        {
            if (!string.IsNullOrEmpty(entry.HeldItem))
            {
                row.AutoItem().AlignMiddle().Text($"{text.HeldItem}: ").FontSize(8);
                if (entry.HeldItemIcon != null)
                {
                    try
                    {
                        var image = images.GetOrAdd(entry.HeldItemIcon);
                    row.ConstantItem(16).Height(16).AlignMiddle().Image(image).FitArea();
                    }
                    catch { }
                }
                row.AutoItem().AlignMiddle().Text($"{entry.HeldItem}  ").FontSize(8);
            }

            row.AutoItem().AlignMiddle().Text($"{text.Ball}: ").FontSize(8);
            if (entry.BallIcon != null)
            {
                try
                {
                    var image = images.GetOrAdd(entry.BallIcon);
                    row.ConstantItem(16).Height(16).AlignMiddle().Image(image).FitArea();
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
                table.Cell().Row(1).Column(2).AlignCenter().Text(statLabels[0]).FontSize(7).FontColor(Colors.Grey.Medium);
                table.Cell().Row(1).Column(3).AlignCenter().Text(statLabels[1]).FontSize(7).FontColor(Colors.Grey.Medium);
                table.Cell().Row(1).Column(4).AlignCenter().Text(statLabels[2]).FontSize(7).FontColor(Colors.Grey.Medium);
                table.Cell().Row(1).Column(5).AlignCenter().Text(statLabels[3]).FontSize(7).FontColor(Colors.Grey.Medium);
                table.Cell().Row(1).Column(6).AlignCenter().Text(statLabels[4]).FontSize(7).FontColor(Colors.Grey.Medium);
                table.Cell().Row(1).Column(7).AlignCenter().Text(statLabels[5]).FontSize(7).FontColor(Colors.Grey.Medium);

                // Base stats
                table.Cell().Row(2).Column(1).Text($"{text.BaseStats}:").FontSize(7);
                table.Cell().Row(2).Column(2).AlignCenter().Text($"{entry.BaseStats.HP}").FontSize(7);
                table.Cell().Row(2).Column(3).AlignCenter().Text($"{entry.BaseStats.ATK}").FontSize(7);
                table.Cell().Row(2).Column(4).AlignCenter().Text($"{entry.BaseStats.DEF}").FontSize(7);
                table.Cell().Row(2).Column(5).AlignCenter().Text($"{entry.BaseStats.SPA}").FontSize(7);
                table.Cell().Row(2).Column(6).AlignCenter().Text($"{entry.BaseStats.SPD}").FontSize(7);
                table.Cell().Row(2).Column(7).AlignCenter().Text($"{entry.BaseStats.SPE}").FontSize(7);

                uint statRow = 3;
                if (entry.FieldCapabilities.ModernIV)
                {
                    // IVs
                    table.Cell().Row(statRow).Column(1).Text($"{text.IVs}:").FontSize(7);
                    table.Cell().Row(statRow).Column(2).AlignCenter().Text($"{entry.IV_HP}").FontSize(7);
                    table.Cell().Row(statRow).Column(3).AlignCenter().Text($"{entry.IV_ATK}").FontSize(7);
                    table.Cell().Row(statRow).Column(4).AlignCenter().Text($"{entry.IV_DEF}").FontSize(7);
                    table.Cell().Row(statRow).Column(5).AlignCenter().Text($"{entry.IV_SPA}").FontSize(7);
                    table.Cell().Row(statRow).Column(6).AlignCenter().Text($"{entry.IV_SPD}").FontSize(7);
                    table.Cell().Row(statRow).Column(7).AlignCenter().Text($"{entry.IV_SPE}").FontSize(7);
                    statRow++;
                }

                if (entry.FieldCapabilities.ModernEV)
                {
                    // EVs
                    table.Cell().Row(statRow).Column(1).Text($"{text.EVs}:").FontSize(7);
                    table.Cell().Row(statRow).Column(2).AlignCenter().Text($"{entry.EV_HP}").FontSize(7);
                    table.Cell().Row(statRow).Column(3).AlignCenter().Text($"{entry.EV_ATK}").FontSize(7);
                    table.Cell().Row(statRow).Column(4).AlignCenter().Text($"{entry.EV_DEF}").FontSize(7);
                    table.Cell().Row(statRow).Column(5).AlignCenter().Text($"{entry.EV_SPA}").FontSize(7);
                    table.Cell().Row(statRow).Column(6).AlignCenter().Text($"{entry.EV_SPD}").FontSize(7);
                    table.Cell().Row(statRow).Column(7).AlignCenter().Text($"{entry.EV_SPE}").FontSize(7);
                    statRow++;
                }

                // Actual stats
                table.Cell().Row(statRow).Column(1).Text($"{text.ActualStats}:").FontSize(7);
                table.Cell().Row(statRow).Column(2).AlignCenter().Text($"{entry.ActualStats.HP}").FontSize(7);
                table.Cell().Row(statRow).Column(3).AlignCenter().Text($"{entry.ActualStats.ATK}").FontSize(7);
                table.Cell().Row(statRow).Column(4).AlignCenter().Text($"{entry.ActualStats.DEF}").FontSize(7);
                table.Cell().Row(statRow).Column(5).AlignCenter().Text($"{entry.ActualStats.SPA}").FontSize(7);
                table.Cell().Row(statRow).Column(6).AlignCenter().Text($"{entry.ActualStats.SPD}").FontSize(7);
                table.Cell().Row(statRow).Column(7).AlignCenter().Text($"{entry.ActualStats.SPE}").FontSize(7);
            });
        }

        col.Item().Text($"{text.Trainer}: {entry.OT} ({entry.OriginalTrainerGender}) | {text.Language}: {entry.TrainerLanguageName}").FontSize(8);
    }

    private void ComposeQuestAdvancedInfo(ColumnDescriptor col, PokemonReportEntry entry)
    {
        var text = ReportText;
        var includeDetailed = _options.VerboseLegalityReport || _options.Has(ReportAdvancedFields.DetailedLegality);
        if (!_options.HasRenderableAdvanced(entry))
            return;

        col.Item().Text(text.AdvancedInfo).FontSize(9).Bold().FontColor(Colors.Blue.Darken2);

        if (_options.Has(ReportAdvancedFields.Identity))
        {
            col.Item().Text($"{text.Identity}: {text.PID} {entry.PID:X8} | {text.EC} {entry.EncryptionConstant:X8}").FontSize(8);
            col.Item().Text($"TID / SID / TSV: {entry.TID} / {entry.SID} / {entry.TSV}").FontSize(8);
            if (entry.HomeTracker > 0)
                col.Item().Text($"{text.HomeTracker}: {entry.HomeTracker}").FontSize(8).FontColor(Colors.Teal.Darken1);
        }

        if (_options.Has(ReportAdvancedFields.Rng) && !string.IsNullOrEmpty(entry.PIDIVMethod))
            col.Item().Text($"{text.Rng}: {entry.PIDIVMethod}").FontSize(8);

        if (_options.Has(ReportAdvancedFields.Encounter) && (!string.IsNullOrEmpty(entry.EncounterName) || !string.IsNullOrEmpty(entry.EncounterType)))
        {
            col.Item().Text($"{text.EncounterName}: {entry.EncounterName}").FontSize(8);
            if (!string.IsNullOrEmpty(entry.EncounterType))
                col.Item().Text($"{text.EncounterType}: {entry.EncounterType}").FontSize(8);
        }

        if (includeDetailed && !string.IsNullOrEmpty(entry.LegalityReportVerbose))
        {
            col.Item().Text($"{text.Legality}: ").FontSize(8).Bold();
            foreach (var line in entry.LegalityReportVerbose.Split('\n'))
            {
                var trimmed = line.Trim();
                if (!string.IsNullOrWhiteSpace(trimmed))
                    col.Item().PaddingLeft(20).Text(trimmed).FontSize(7).FontColor(Colors.Grey.Medium);
            }
        }
    }

    private void ComposeQuestMoves(ColumnDescriptor col, PokemonReportEntry entry)
    {
        var text = ReportText;
        var validMoves = entry.Moves!.Where(m => m.MoveId != 0).ToList();
        if (validMoves.Count == 0) return;

        var moveTexts = new List<string>();
        foreach (var move in validMoves)
        {
            var pp = move.PPUps > 0 ? $"{move.CurrentPP}/{move.MaxPP}(+{move.PPUps})" : $"{move.CurrentPP}/{move.MaxPP}";
            moveTexts.Add($"{move.Name} PP:{pp}");
        }
        col.Item().Text($"{text.Moves}: {string.Join(" | ", moveTexts)}").FontSize(8);
    }

    private void ComposeQuestGameSpecific(ColumnDescriptor col, PokemonReportEntry entry)
    {
        var text = ReportText;
        var parts = new List<string>();
        if ((entry.HasScale || entry.Scale > 0))
            parts.Add($"{text.Scale}: {entry.Scale}");
        if (entry.HasHeightWeight || entry.HeightScalar > 0 || entry.WeightScalar > 0)
            parts.Add($"{text.HeightWeight}: {entry.HeightScalar}/{entry.WeightScalar}");

        if (parts.Count > 0)
            col.Item().Text(string.Join(" | ", parts)).FontSize(8).FontColor(Colors.Purple.Medium);

        if (!string.IsNullOrEmpty(entry.TeraTypeCurrentName))
        {
            var teraText = entry.HasTeraTypeOverride
                ? $"{text.TeraType}: {entry.TeraTypeOriginalName} → {entry.TeraTypeCurrentName}"
                : $"{text.TeraType}: {entry.TeraTypeCurrentName}";
            col.Item().Text(teraText).FontSize(8).FontColor(Colors.Purple.Medium);
        }

        if (entry.GenerationStats is { } generationStats)
            foreach (var line in generationStats.GetDisplayLines(_languageId))
                col.Item().Text(line).FontSize(8).FontColor(Colors.Purple.Medium);

        var otherParts = new List<string>();
        if ((entry.HasDynamaxLevel || entry.DynamaxLevel > 0 || entry.CanGigantamax))
        {
            otherParts.Add($"{text.DynamaxLevel}: {entry.DynamaxLevel}");
            if (entry.CanGigantamax) otherParts.Add(text.Gigantamax);
        }
        if (entry.IsAlpha) otherParts.Add(text.Alpha);
        if (otherParts.Count > 0)
            col.Item().Text(string.Join(" | ", otherParts)).FontSize(8).FontColor(Colors.Purple.Medium);
    }

    private void ComposeQuestAdditionalInfo(ColumnDescriptor col, PokemonReportEntry entry)
    {
        var text = ReportText;
        col.Item().Text($"{text.OriginGame}: {entry.OriginGame} | {text.MetLocation}: {entry.MetLocation} Lv.{entry.MetLevel}").FontSize(8).FontColor(Colors.Grey.Medium);
        var dateStr = entry.MetDate.HasValue ? entry.MetDate.Value.ToString("yyyy/MM/dd") : "-";
        var fateful = entry.FatefulEncounter ? $" | {text.FatefulEncounter}" : "";
        col.Item().Text($"{text.MetDate}: {dateStr} | {text.Friendship}: {entry.Friendship}{fateful}").FontSize(8).FontColor(Colors.Grey.Medium);
    }

    private void ComposeQuestRibbons(ColumnDescriptor col, PokemonReportEntry entry, QuestPdfImageCache images)
    {
        var text = ReportText;
        col.Item().Text($"{text.Ribbons}({entry.RibbonCount}): ").FontSize(8).FontColor(Colors.Orange.Darken2);

        var ribbonImages = entry.RibbonInfos!
            .Select(ribbon =>
            {
                try
                {
                    if (ribbon.Icon == null)
                        return null;

                    return images.GetOrAdd(ribbon.Icon);
                }
                catch
                {
                    return null;
                }
            })
            .OfType<QuestPDF.Infrastructure.Image>()
            .ToList();

        const int iconsPerRow = 12;
        foreach (var chunk in ribbonImages.Chunk(iconsPerRow))
        {
            col.Item().Row(row =>
            {
                foreach (var image in chunk)
                    row.ConstantItem(16).Height(16).Image(image).FitArea();
            });
        }

        // Ribbon names
        if (entry.Ribbons != null && entry.Ribbons.Count > 0)
            col.Item().PaddingLeft(20).Text(string.Join(", ", entry.Ribbons)).FontSize(7).FontColor(Colors.Grey.Medium);
    }

    private void ComposeQuestLegality(ColumnDescriptor col, PokemonReportEntry entry)
    {
        var text = ReportText;
        var legalColor = entry.IsLegal ? Colors.Green.Darken1 : Colors.Red.Darken1;
        var legalText = entry.IsLegal ? text.LegalStatus : text.IllegalStatus;
        col.Item().Text($"{text.Legality}: {legalText}").FontSize(8).FontColor(legalColor);

    }
}
