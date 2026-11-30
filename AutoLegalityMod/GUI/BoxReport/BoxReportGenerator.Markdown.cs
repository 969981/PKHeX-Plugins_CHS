using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using PKHeX.Core;

namespace AutoModPlugins.GUI;

public partial class BoxReportGenerator
{
    /// <summary>
    /// Generates a Markdown report.
    /// 生成 Markdown 报告。
    /// </summary>
    private void GenerateMarkdown(List<PokemonReportEntry> entries, string path, string timestamp, ReportSummary? summary)
    {
        using var writer = new StreamWriter(path, append: false, Encoding.UTF8);
        WriteMarkdownHeader(writer, entries.Count, summary, (w, text) => AppendMarkdownContents(w, entries, text));
        for (var i = 0; i < entries.Count; i++)
            GenerateMarkdownEntry(writer, entries[i], i);
    }

    private void WriteMarkdownHeader(TextWriter writer, int count, ReportSummary? summary,
        Action<TextWriter, BoxReportText> writeContents)
    {
        var text = ReportText;
        var generatedAt = summary?.GeneratedAt ?? DateTime.Now;
        writer.WriteLine($"# {text.Title}");
        writer.WriteLine();
        writer.WriteLine($"> {text.GeneratedAt}: {generatedAt:yyyy-MM-dd HH:mm:ss}");
        writer.WriteLine();

        // Summary section
        if (summary != null && _options.IncludeSummary)
        {
            writer.WriteLine($"## {text.SaveSummary}");
            writer.WriteLine();
            writer.WriteLine($"| {text.Item} | {text.Value} |");
            writer.WriteLine($"|------|-----|");
            writer.WriteLine($"| **{text.Trainer}** | {summary.TrainerName} ({summary.TrainerGender}) |");
            writer.WriteLine($"| **TID/SID** | {summary.TID16} / {summary.SID16} |");
            if (summary.TrainerTID7 > 0)
                writer.WriteLine($"| **{text.FullId}** | {summary.TrainerTID7} / {summary.TrainerSID7} |");
            writer.WriteLine($"| **{text.GameVersion}** | {summary.GameVersion} |");
            writer.WriteLine($"| **{text.Language}** | {summary.Language} |");
            writer.WriteLine($"| **{text.GeneratedAt}** | {summary.GeneratedAt:yyyy-MM-dd HH:mm:ss} |");
            writer.WriteLine();

            writer.WriteLine($"### {text.Statistics}");
            writer.WriteLine();
            writer.WriteLine($"| {text.TotalPokemon} | {text.Shiny} | {text.Legal} | {text.Illegal} |");
            writer.WriteLine("|---:|---:|---:|---:|");
            writer.WriteLine($"| {summary.TotalCount} | {summary.ShinyCount} | {summary.LegalCount} | {summary.IllegalCount} |");
            writer.WriteLine();
            writer.WriteLine($"| {text.Male} | {text.Female} | {text.Genderless} |");
            writer.WriteLine("|---:|---:|---:|");
            writer.WriteLine($"| {summary.MaleCount} | {summary.FemaleCount} | {summary.GenderlessCount} |");
            writer.WriteLine();

            if (summary.OriginGameCounts.Count > 0)
            {
                writer.WriteLine($"### {text.OriginGameDistribution}");
                writer.WriteLine();
                writer.WriteLine($"| {text.GameVersion} | {text.TotalPokemon} |");
                writer.WriteLine("|---|---:|");
                foreach (var kvp in summary.OriginGameCounts.OrderByDescending(x => x.Value))
                    writer.WriteLine($"| {EscapeMarkdownTable(kvp.Key)} | {kvp.Value} |");
                writer.WriteLine();
            }

            writeContents(writer, text);

            writer.WriteLine("---");
            writer.WriteLine();
        }
        else
        {
            writer.WriteLine($"{text.GeneratedAt}: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            writer.WriteLine($"{text.TotalPokemon}: {count}");
            writer.WriteLine();
            writeContents(writer, text);
            writer.WriteLine("---");
            writer.WriteLine();
        }

    }

    private void GenerateStreamingMarkdown(IEnumerable<PokemonReportEntry> entries, string path,
        ReportSummary? summary, Action collectionCompleted, CancellationToken cancellationToken)
    {
        // Scratch files are private, delete on close, and never become visible report outputs.
        using var contents = OpenMarkdownScratch();
        using var body = OpenMarkdownScratch();
        var utf8 = new UTF8Encoding(false);
        int count = 0;
        using (var tocWriter = new StreamWriter(contents, utf8, 4096, leaveOpen: true))
        using (var bodyWriter = new StreamWriter(body, utf8, 4096, leaveOpen: true))
        {
            var text = ReportText;
            foreach (var entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                AppendMarkdownContentsRow(tocWriter, entry, count, text);
                GenerateMarkdownEntry(bodyWriter, entry, count);
                count++;
            }
        }
        collectionCompleted();
        cancellationToken.ThrowIfCancellationRequested();

        WriteReportFile(path, tempPath =>
        {
            using var writer = new StreamWriter(tempPath, append: false, Encoding.UTF8);
            WriteMarkdownHeader(writer, count, summary, (w, text) =>
            {
                if (count == 0) return;
                WriteMarkdownContentsHeading(w, text);
                CopyMarkdownScratch(contents, w, cancellationToken);
                w.WriteLine();
            });
            CopyMarkdownScratch(body, writer, cancellationToken);
        }, cancellationToken);
    }

    private static FileStream OpenMarkdownScratch()
    {
        var path = Path.Combine(Path.GetTempPath(), $"box-report-markdown-{Guid.NewGuid():N}.tmp");
        return new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite,
            FileShare.None, 4096, FileOptions.DeleteOnClose);
    }

    private static void CopyMarkdownScratch(Stream source, TextWriter destination, CancellationToken cancellationToken)
    {
        source.Position = 0;
        using var reader = new StreamReader(source, Encoding.UTF8, false, 4096, leaveOpen: true);
        var buffer = new char[8192];
        int read;
        while ((read = reader.Read(buffer, 0, buffer.Length)) != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            destination.Write(buffer, 0, read);
        }
    }

    /// <summary>
    /// Generates Markdown content for a single Pokémon entry.
    /// 为单只宝可梦生成 Markdown 内容。
    /// </summary>
    private void GenerateMarkdownEntry(TextWriter writer, PokemonReportEntry entry, int index)
    {
        var text = ReportText;
        var statLabels = GetReportStatLabels();
        var anchor = GetMarkdownAnchor(entry, index);
        writer.WriteLine($"<a id=\"{anchor}\"></a>");

        // Header with sprite
        if (_options.IncludeSprite && !string.IsNullOrEmpty(entry.SpriteRelativePath))
        {
            writer.WriteLine($"<p align=\"center\"><img src=\"{EscapeMarkdownAttribute(entry.SpriteRelativePath.Replace('\\', '/'))}\" alt=\"{EscapeMarkdownAttribute(entry.SpeciesName)}\" width=\"112\" /></p>");
            writer.WriteLine();
        }

        var shinyMark = entry.IsShiny ? " ★" : "";
        var alphaMark = entry.IsAlpha ? " α" : "";
        var eggMark = entry.IsEgg ? " 🥚" : "";
        var formDisplay = !string.IsNullOrEmpty(entry.FormName) ? $" ({entry.FormName})" : "";
        writer.WriteLine($"## #{entry.Species:D4} {EscapeMarkdownText(entry.SpeciesName)}{EscapeMarkdownText(formDisplay)}{shinyMark}{alphaMark}{eggMark} (Lv.{entry.Level})");

        var typeDisplay = !string.IsNullOrEmpty(entry.Type2Name)
            ? $"{entry.Type1Name} / {entry.Type2Name}"
            : entry.Type1Name;
        writer.WriteLine($"> **{text.Type}**: {EscapeMarkdownText(typeDisplay)}");

        if (!string.IsNullOrEmpty(entry.Nickname) && entry.Nickname != entry.SpeciesName)
        {
            writer.WriteLine($"> **{text.Nickname}**: {EscapeMarkdownText(entry.Nickname)}");
        }

        // Location info
        if (_options.IncludeLocationInfo && entry.BoxIndex >= 0)
        {
            writer.WriteLine($"> **{text.Location}**: {EscapeMarkdownText(entry.BoxName)} - {text.Slot} {entry.SlotIndex + 1}");
        }

        if (_options.IncludeBasicInfo)
        {
            writer.WriteLine();
            writer.WriteLine($"### {text.BasicInfo}");
            writer.WriteLine($"- **{text.Gender}**: {entry.Gender}");

            // Nature with mint
            if (entry.FieldCapabilities.Nature)
            {
                if (entry.HasMintNature)
                    writer.WriteLine($"- **{text.Nature}**: {entry.Nature} → {entry.StatNature} ({text.MintAdjusted})");
                else
                    writer.WriteLine($"- **{text.Nature}**: {entry.Nature}");
            }

            if (entry.FieldCapabilities.Characteristic && !string.IsNullOrEmpty(entry.Characteristic))
                writer.WriteLine($"- **{text.Characteristic}**: {entry.Characteristic}");

            if (entry.FieldCapabilities.Ability)
            {
                var abilityDisplay = entry.AbilityNumber > 0 ? $"{entry.Ability} ({entry.AbilityNumber})" : entry.Ability;
                writer.WriteLine($"- **{text.Ability}**: {EscapeMarkdownText(abilityDisplay)}");
            }

            if (!string.IsNullOrEmpty(entry.HeldItem))
            {
                if (!string.IsNullOrEmpty(entry.HeldItemIconPath))
                    writer.WriteLine($"- **{text.HeldItem}**: ![item]({entry.HeldItemIconPath.Replace('\\', '/')}) {entry.HeldItem}");
                else
                    writer.WriteLine($"- **{text.HeldItem}**: {entry.HeldItem}");
            }
            writer.WriteLine($"- **{text.Ball}**: {entry.Ball}");

            // Stats - separate lines format
            writer.WriteLine();
            writer.WriteLine($"**{text.Stats}** ({string.Join("/", statLabels)}):");
            if (entry.BaseStats != null && entry.ActualStats != null)
            {
                writer.WriteLine($"- **{text.BaseStats}**: {entry.BaseStats.HP} / {entry.BaseStats.ATK} / {entry.BaseStats.DEF} / {entry.BaseStats.SPA} / {entry.BaseStats.SPD} / {entry.BaseStats.SPE} ({text.Total}: {entry.BST})");
                if (entry.FieldCapabilities.ModernIV)
                    writer.WriteLine($"- **{text.IVs}**: {entry.IV_HP} / {entry.IV_ATK} / {entry.IV_DEF} / {entry.IV_SPA} / {entry.IV_SPD} / {entry.IV_SPE}");
                if (entry.FieldCapabilities.ModernEV)
                    writer.WriteLine($"- **{text.EVs}**: {entry.EV_HP} / {entry.EV_ATK} / {entry.EV_DEF} / {entry.EV_SPA} / {entry.EV_SPD} / {entry.EV_SPE}");
                writer.WriteLine($"- **{text.ActualStats}**: {entry.ActualStats.HP} / {entry.ActualStats.ATK} / {entry.ActualStats.DEF} / {entry.ActualStats.SPA} / {entry.ActualStats.SPD} / {entry.ActualStats.SPE}");
            }
            else
            {
                if (entry.FieldCapabilities.ModernIV)
                    writer.WriteLine($"- **{text.IVs}**: {entry.IVs}");
                if (entry.FieldCapabilities.ModernEV)
                    writer.WriteLine($"- **{text.EVs}**: {entry.EVs}");
            }

            writer.WriteLine();
            writer.WriteLine($"- **{text.Trainer}**: {entry.OT} ({entry.OriginalTrainerGender})");
            writer.WriteLine($"- **{text.Language}**: {EscapeMarkdownText(entry.TrainerLanguageName)}");
        }

        AppendMarkdownAdvancedInfo(writer, entry);

        if (_options.IncludeMoves && entry.Moves != null)
        {
            writer.WriteLine();
            writer.WriteLine($"### {text.Moves}");
            writer.WriteLine($"| # | {text.Moves} | {text.Type} | PP |");
            writer.WriteLine("|---|------|------|-----|");
            for (int i = 0; i < entry.Moves.Length; i++)
            {
                var move = entry.Moves[i];
                if (move.MoveId != 0)
                {
                    var ppUpMark = move.PPUps > 0 ? $" (+{move.PPUps})" : "";
                    var typeName = !string.IsNullOrEmpty(move.TypeName) ? move.TypeName : "-";
                    writer.WriteLine($"| {i + 1} | {move.Name} | {typeName} | {move.CurrentPP}/{move.MaxPP}{ppUpMark} |");
                }
            }
        }

        // Relearn moves
        if (_options.IncludeRelearnMoves && entry.RelearnMoves != null)
        {
            var validRelearns = entry.RelearnMoves.Where(m => m != "-" && !string.IsNullOrEmpty(m)).ToList();
            if (validRelearns.Count > 0)
            {
                writer.WriteLine();
                writer.WriteLine($"### {text.RelearnMoves}");
                writer.WriteLine(string.Join(", ", validRelearns));
            }
        }

        // Game-specific info
        if (_options.IncludeGameSpecific)
        {
            var hasGameSpecific = entry.GenerationStats != null || !string.IsNullOrEmpty(entry.TeraTypeCurrentName) || (entry.HasDynamaxLevel || entry.DynamaxLevel > 0 || entry.CanGigantamax) || entry.IsAlpha || (entry.HasScale || entry.Scale > 0) || entry.HasHeightWeight || entry.HeightScalar > 0 || entry.WeightScalar > 0;
            if (hasGameSpecific)
            {
                writer.WriteLine();
                writer.WriteLine($"### {text.GameSpecific}");
                if (entry.GenerationStats is { } generationStats)
                    foreach (var line in generationStats.GetDisplayLines(_languageId))
                        writer.WriteLine($"- {EscapeMarkdownText(line)}");

                // Size/Scale info
                if ((entry.HasScale || entry.Scale > 0))
                    writer.WriteLine($"- **{text.Scale}**: {entry.Scale}");
                if (entry.HasHeightWeight || entry.HeightScalar > 0 || entry.WeightScalar > 0)
                    writer.WriteLine($"- **{text.HeightWeight}**: {entry.HeightScalar} / {entry.WeightScalar}");

                // Tera Type (SV)
                if (!string.IsNullOrEmpty(entry.TeraTypeCurrentName))
                {
                    if (entry.HasTeraTypeOverride)
                        writer.WriteLine($"- **{text.TeraType}**: {entry.TeraTypeOriginalName} → {entry.TeraTypeCurrentName}");
                    else
                        writer.WriteLine($"- **{text.TeraType}**: {entry.TeraTypeCurrentName}");
                }

                // Dynamax (SwSh)
                if ((entry.HasDynamaxLevel || entry.DynamaxLevel > 0 || entry.CanGigantamax))
                {
                    writer.WriteLine($"- **{text.DynamaxLevel}**: {entry.DynamaxLevel}");
                    if (entry.CanGigantamax)
                        writer.WriteLine($"- **{text.Gigantamax}**: {text.Yes}");
                }

                // Alpha (PLA)
                if (entry.IsAlpha)
                    writer.WriteLine($"- **{text.Alpha}**: {text.Yes}");
            }
        }

        // Additional info
        if (_options.IncludeAdditionalInfo)
        {
            writer.WriteLine();
            writer.WriteLine($"### {text.AdditionalInfo}");
            writer.WriteLine($"- **{text.OriginGame}**: {entry.OriginGame}");
            if (!string.IsNullOrEmpty(entry.MetLocation))
                writer.WriteLine($"- **{text.MetLocation}**: {entry.MetLocation}");
            writer.WriteLine($"- **{text.MetLevel}**: Lv.{entry.MetLevel}");
            if (entry.MetDate.HasValue)
                writer.WriteLine($"- **{text.MetDate}**: {entry.MetDate.Value:yyyy/MM/dd}");
            if (!string.IsNullOrEmpty(entry.EggLocation))
                writer.WriteLine($"- **{text.EggLocation}**: {EscapeMarkdownText(entry.EggLocation)}");
            writer.WriteLine($"- **{text.Language}**: {EscapeMarkdownText(entry.LanguageName)}");
            writer.WriteLine($"- **{text.Friendship}**: {entry.Friendship}");
            if (entry.OriginalTrainerFriendship != entry.Friendship)
                writer.WriteLine($"- **{text.OriginalTrainerFriendship}**: {entry.OriginalTrainerFriendship}");
            if (entry.FatefulEncounter)
                writer.WriteLine($"- **{text.FatefulEncounter}**: {text.Yes}");
        }

        // Ribbons
        if (_options.IncludeRibbons && entry.RibbonInfos != null && entry.RibbonInfos.Count > 0)
        {
            writer.WriteLine();
            writer.WriteLine($"### {text.Ribbons} ({entry.RibbonCount})");
            // Display ribbon icons if paths available
            var ribbonIcons = entry.RibbonInfos
                .Where(r => !string.IsNullOrEmpty(r.IconPath))
                .Select(r => $"![{r.Name}]({r.IconPath!.Replace('\\', '/')})");
            if (ribbonIcons.Any())
                writer.WriteLine(string.Join(" ", ribbonIcons));
            // Also list names
            writer.WriteLine(string.Join(", ", entry.Ribbons!));
        }


        // Legality
        if (_options.IncludeLegalityReport)
        {
            writer.WriteLine();
            var legalText = entry.IsLegal ? text.LegalStatus : text.IllegalStatus;
            writer.WriteLine($"### {text.Legality}: {legalText}");
        }

        writer.WriteLine();
        writer.WriteLine("---");
        writer.WriteLine();
    }

    private void AppendMarkdownAdvancedInfo(TextWriter writer, PokemonReportEntry entry)
    {
        var text = ReportText;
        var includeDetailed = _options.VerboseLegalityReport || _options.Has(ReportAdvancedFields.DetailedLegality);
        if (!_options.HasRenderableAdvanced(entry))
            return;

        writer.WriteLine();
        writer.WriteLine($"### {text.AdvancedInfo}");

        if (_options.Has(ReportAdvancedFields.Identity))
        {
            writer.WriteLine($"- **{text.PID}**: `{entry.PID:X8}` | **{text.EC}**: `{entry.EncryptionConstant:X8}`");
            writer.WriteLine($"- **TID / SID / TSV**: {entry.TID} / {entry.SID} / {entry.TSV}");
            if (entry.HomeTracker > 0)
                writer.WriteLine($"- **{text.HomeTracker}**: {entry.HomeTracker}");
        }

        if (_options.Has(ReportAdvancedFields.Rng) && !string.IsNullOrEmpty(entry.PIDIVMethod))
            writer.WriteLine($"- **{text.Rng}**: {EscapeMarkdownText(entry.PIDIVMethod)}");

        if (_options.Has(ReportAdvancedFields.Encounter) && (!string.IsNullOrEmpty(entry.EncounterName) || !string.IsNullOrEmpty(entry.EncounterType)))
        {
            writer.WriteLine($"- **{text.EncounterName}**: {EscapeMarkdownText(entry.EncounterName)}");
            if (!string.IsNullOrEmpty(entry.EncounterType))
                writer.WriteLine($"- **{text.EncounterType}**: {EscapeMarkdownText(entry.EncounterType)}");
        }

        if (includeDetailed && !string.IsNullOrEmpty(entry.LegalityReportVerbose))
        {
            writer.WriteLine($"- **{text.Legality}**:");
            writer.WriteLine();
            writer.WriteLine("<details>");
            writer.WriteLine($"<summary>{text.ExpandDetailedReport}</summary>");
            writer.WriteLine();
            writer.WriteLine("```");
            foreach (var line in entry.LegalityReportVerbose.Split('\n'))
            {
                var trimmed = line.Trim();
                if (!string.IsNullOrEmpty(trimmed))
                    writer.WriteLine(trimmed);
            }
            writer.WriteLine("```");
            writer.WriteLine("</details>");
        }
    }

    private void AppendMarkdownContents(TextWriter writer, List<PokemonReportEntry> entries, BoxReportText text)
    {
        if (entries.Count == 0)
            return;

        WriteMarkdownContentsHeading(writer, text);
        for (int i = 0; i < entries.Count; i++)
            AppendMarkdownContentsRow(writer, entries[i], i, text);
        writer.WriteLine();
    }

    private static void WriteMarkdownContentsHeading(TextWriter writer, BoxReportText text)
    {
        writer.WriteLine($"### {text.Contents}");
        writer.WriteLine();
        writer.WriteLine($"| # | {text.Title} | {text.Type} | {text.Legality} |");
        writer.WriteLine("|---:|---|---|---|");
    }

    private static void AppendMarkdownContentsRow(TextWriter writer, PokemonReportEntry entry, int index, BoxReportText text)
    {
        var anchor = GetMarkdownAnchor(entry, index);
        var form = string.IsNullOrEmpty(entry.FormName) ? "" : $" ({entry.FormName})";
        var shiny = entry.IsShiny ? " ★" : "";
        var status = entry.IsLegal ? text.LegalStatus : text.IllegalStatus;
        writer.WriteLine($"| {index + 1} | [{EscapeMarkdownTable(entry.SpeciesName + form + shiny)}](#{anchor}) | Lv.{entry.Level} | {status} |");
    }

    private static string GetMarkdownAnchor(PokemonReportEntry entry, int index) =>
        $"pokemon-{entry.Species}-{entry.PID:X8}-{index + 1}".ToLowerInvariant();

    private static string EscapeMarkdownText(string? value) => string.IsNullOrEmpty(value)
        ? string.Empty
        : value.Replace("\\", "\\\\").Replace("`", "\\`").Replace("\r", " ").Replace("\n", " ");

    private static string EscapeMarkdownTable(string? value) => EscapeMarkdownText(value).Replace("|", "\\|");

    private static string EscapeMarkdownAttribute(string? value) => EscapeMarkdownText(value).Replace("\"", "&quot;");
}
