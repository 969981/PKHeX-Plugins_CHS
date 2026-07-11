using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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
        var text = ReportText;
        var generatedAt = summary?.GeneratedAt ?? DateTime.Now;
        var sb = new StringBuilder();
        sb.AppendLine($"# {text.Title}");
        sb.AppendLine();
        sb.AppendLine($"> {text.GeneratedAt}: {generatedAt:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine();

        // Summary section
        if (summary != null && _options.IncludeSummary)
        {
            sb.AppendLine($"## {text.SaveSummary}");
            sb.AppendLine();
            sb.AppendLine($"| {text.Item} | {text.Value} |");
            sb.AppendLine($"|------|-----|");
            sb.AppendLine($"| **{text.Trainer}** | {summary.TrainerName} ({summary.TrainerGender}) |");
            sb.AppendLine($"| **TID/SID** | {summary.TID16} / {summary.SID16} |");
            if (summary.TrainerTID7 > 0)
                sb.AppendLine($"| **{text.FullId}** | {summary.TrainerTID7} / {summary.TrainerSID7} |");
            sb.AppendLine($"| **{text.GameVersion}** | {summary.GameVersion} |");
            sb.AppendLine($"| **{text.Language}** | {summary.Language} |");
            sb.AppendLine($"| **{text.GeneratedAt}** | {summary.GeneratedAt:yyyy-MM-dd HH:mm:ss} |");
            sb.AppendLine();

            sb.AppendLine($"### {text.Statistics}");
            sb.AppendLine();
            sb.AppendLine($"| {text.TotalPokemon} | {text.Shiny} | {text.Legal} | {text.Illegal} |");
            sb.AppendLine("|---:|---:|---:|---:|");
            sb.AppendLine($"| {summary.TotalCount} | {summary.ShinyCount} | {summary.LegalCount} | {summary.IllegalCount} |");
            sb.AppendLine();
            sb.AppendLine($"| {text.Male} | {text.Female} | {text.Genderless} |");
            sb.AppendLine("|---:|---:|---:|");
            sb.AppendLine($"| {summary.MaleCount} | {summary.FemaleCount} | {summary.GenderlessCount} |");
            sb.AppendLine();

            if (summary.OriginGameCounts.Count > 0)
            {
                sb.AppendLine($"### {text.OriginGameDistribution}");
                sb.AppendLine();
                sb.AppendLine($"| {text.GameVersion} | {text.TotalPokemon} |");
                sb.AppendLine("|---|---:|");
                foreach (var kvp in summary.OriginGameCounts.OrderByDescending(x => x.Value))
                    sb.AppendLine($"| {EscapeMarkdownTable(kvp.Key)} | {kvp.Value} |");
                sb.AppendLine();
            }

            AppendMarkdownContents(sb, entries, text);

            sb.AppendLine("---");
            sb.AppendLine();
        }
        else
        {
            sb.AppendLine($"{text.GeneratedAt}: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"{text.TotalPokemon}: {entries.Count}");
            sb.AppendLine();
            AppendMarkdownContents(sb, entries, text);
            sb.AppendLine("---");
            sb.AppendLine();
        }

        // Individual entries
        foreach (var entry in entries)
        {
            GenerateMarkdownEntry(sb, entry);
        }

        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
    }

    /// <summary>
    /// Generates Markdown content for a single Pokémon entry.
    /// 为单只宝可梦生成 Markdown 内容。
    /// </summary>
    private void GenerateMarkdownEntry(StringBuilder sb, PokemonReportEntry entry)
    {
        var text = ReportText;
        var statLabels = GetReportStatLabels();
        var anchor = $"pokemon-{entry.Species}-{entry.PID:X8}".ToLowerInvariant();
        sb.AppendLine($"<a id=\"{anchor}\"></a>");

        // Header with sprite
        if (_options.IncludeSprite && !string.IsNullOrEmpty(entry.SpriteRelativePath))
        {
            sb.AppendLine($"<p align=\"center\"><img src=\"{EscapeMarkdownAttribute(entry.SpriteRelativePath.Replace('\\', '/'))}\" alt=\"{EscapeMarkdownAttribute(entry.SpeciesName)}\" width=\"112\" /></p>");
            sb.AppendLine();
        }

        var shinyMark = entry.IsShiny ? " ★" : "";
        var alphaMark = entry.IsAlpha ? " α" : "";
        var eggMark = entry.IsEgg ? " 🥚" : "";
        var formDisplay = !string.IsNullOrEmpty(entry.FormName) ? $" ({entry.FormName})" : "";
        sb.AppendLine($"## #{entry.Species:D4} {EscapeMarkdownText(entry.SpeciesName)}{EscapeMarkdownText(formDisplay)}{shinyMark}{alphaMark}{eggMark} (Lv.{entry.Level})");

        var typeDisplay = !string.IsNullOrEmpty(entry.Type2Name)
            ? $"{entry.Type1Name} / {entry.Type2Name}"
            : entry.Type1Name;
        sb.AppendLine($"> **{text.Type}**: {EscapeMarkdownText(typeDisplay)}");

        if (!string.IsNullOrEmpty(entry.Nickname) && entry.Nickname != entry.SpeciesName)
        {
            sb.AppendLine($"> **{text.Nickname}**: {EscapeMarkdownText(entry.Nickname)}");
        }

        // Location info
        if (_options.IncludeLocationInfo && entry.BoxIndex >= 0)
        {
            sb.AppendLine($"> **{text.Location}**: {EscapeMarkdownText(entry.BoxName)} - {text.Slot} {entry.SlotIndex + 1}");
        }

        if (_options.IncludeBasicInfo)
        {
            sb.AppendLine();
            sb.AppendLine($"### {text.BasicInfo}");
            sb.AppendLine($"- **{text.Gender}**: {entry.Gender}");

            // Nature with mint
            if (entry.HasMintNature)
                sb.AppendLine($"- **{text.Nature}**: {entry.Nature} → {entry.StatNature} ({text.MintAdjusted})");
            else
                sb.AppendLine($"- **{text.Nature}**: {entry.Nature}");

            if (!string.IsNullOrEmpty(entry.Characteristic))
                sb.AppendLine($"- **{text.Characteristic}**: {entry.Characteristic}");

            var abilityDisplay = entry.AbilityNumber > 0 ? $"{entry.Ability} ({entry.AbilityNumber})" : entry.Ability;
            sb.AppendLine($"- **{text.Ability}**: {EscapeMarkdownText(abilityDisplay)}");
            if (!string.IsNullOrEmpty(entry.HeldItem))
            {
                if (!string.IsNullOrEmpty(entry.HeldItemIconPath))
                    sb.AppendLine($"- **{text.HeldItem}**: ![item]({entry.HeldItemIconPath.Replace('\\', '/')}) {entry.HeldItem}");
                else
                    sb.AppendLine($"- **{text.HeldItem}**: {entry.HeldItem}");
            }
            sb.AppendLine($"- **{text.Ball}**: {entry.Ball}");

            // Stats - separate lines format
            sb.AppendLine();
            sb.AppendLine($"**{text.Stats}** ({string.Join("/", statLabels)}):");
            if (entry.BaseStats != null && entry.ActualStats != null)
            {
                sb.AppendLine($"- **{text.BaseStats}**: {entry.BaseStats.HP} / {entry.BaseStats.ATK} / {entry.BaseStats.DEF} / {entry.BaseStats.SPA} / {entry.BaseStats.SPD} / {entry.BaseStats.SPE} ({text.Total}: {entry.BST})");
                sb.AppendLine($"- **{text.IVs}**: {entry.IV_HP} / {entry.IV_ATK} / {entry.IV_DEF} / {entry.IV_SPA} / {entry.IV_SPD} / {entry.IV_SPE}");
                sb.AppendLine($"- **{text.EVs}**: {entry.EV_HP} / {entry.EV_ATK} / {entry.EV_DEF} / {entry.EV_SPA} / {entry.EV_SPD} / {entry.EV_SPE}");
                sb.AppendLine($"- **{text.ActualStats}**: {entry.ActualStats.HP} / {entry.ActualStats.ATK} / {entry.ActualStats.DEF} / {entry.ActualStats.SPA} / {entry.ActualStats.SPD} / {entry.ActualStats.SPE}");
            }
            else
            {
                sb.AppendLine($"- **{text.IVs}**: {entry.IVs}");
                sb.AppendLine($"- **{text.EVs}**: {entry.EVs}");
            }

            sb.AppendLine();
            sb.AppendLine($"- **{text.Trainer}**: {entry.OT} ({entry.OriginalTrainerGender})");
            sb.AppendLine($"- **{text.Language}**: {EscapeMarkdownText(entry.TrainerLanguageName)}");
        }

        AppendMarkdownAdvancedInfo(sb, entry);

        if (_options.IncludeMoves && entry.Moves != null)
        {
            sb.AppendLine();
            sb.AppendLine($"### {text.Moves}");
            sb.AppendLine($"| # | {text.Moves} | {text.Type} | PP |");
            sb.AppendLine("|---|------|------|-----|");
            for (int i = 0; i < entry.Moves.Length; i++)
            {
                var move = entry.Moves[i];
                if (move.MoveId != 0)
                {
                    var ppUpMark = move.PPUps > 0 ? $" (+{move.PPUps})" : "";
                    var typeName = !string.IsNullOrEmpty(move.TypeName) ? move.TypeName : "-";
                    sb.AppendLine($"| {i + 1} | {move.Name} | {typeName} | {move.CurrentPP}/{move.MaxPP}{ppUpMark} |");
                }
            }
        }

        // Relearn moves
        if (_options.IncludeRelearnMoves && entry.RelearnMoves != null)
        {
            var validRelearns = entry.RelearnMoves.Where(m => m != "-" && !string.IsNullOrEmpty(m)).ToList();
            if (validRelearns.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine($"### {text.RelearnMoves}");
                sb.AppendLine(string.Join(", ", validRelearns));
            }
        }

        // Game-specific info
        if (_options.IncludeGameSpecific)
        {
            var hasGameSpecific = entry.TeraTypeCurrent > 0 || entry.DynamaxLevel > 0 || entry.IsAlpha || entry.Scale > 0 || entry.HeightScalar > 0 || entry.WeightScalar > 0;
            if (hasGameSpecific)
            {
                sb.AppendLine();
                sb.AppendLine($"### {text.GameSpecific}");

                // Size/Scale info
                if (entry.Scale > 0)
                    sb.AppendLine($"- **{text.Scale}**: {entry.Scale}");
                else if (entry.HeightScalar > 0 || entry.WeightScalar > 0)
                    sb.AppendLine($"- **{text.HeightWeight}**: {entry.HeightScalar} / {entry.WeightScalar}");

                // Tera Type (SV)
                if (!string.IsNullOrEmpty(entry.TeraTypeCurrentName))
                {
                    if (entry.HasTeraTypeOverride)
                        sb.AppendLine($"- **{text.TeraType}**: {entry.TeraTypeOriginalName} → {entry.TeraTypeCurrentName}");
                    else
                        sb.AppendLine($"- **{text.TeraType}**: {entry.TeraTypeCurrentName}");
                }

                // Dynamax (SwSh)
                if (entry.DynamaxLevel > 0)
                {
                    sb.AppendLine($"- **{text.DynamaxLevel}**: {entry.DynamaxLevel}");
                    if (entry.CanGigantamax)
                        sb.AppendLine($"- **{text.Gigantamax}**: {text.Yes}");
                }

                // Alpha (PLA)
                if (entry.IsAlpha)
                    sb.AppendLine($"- **{text.Alpha}**: {text.Yes}");
            }
        }

        // Additional info
        if (_options.IncludeAdditionalInfo)
        {
            sb.AppendLine();
            sb.AppendLine($"### {text.AdditionalInfo}");
            sb.AppendLine($"- **{text.OriginGame}**: {entry.OriginGame}");
            if (!string.IsNullOrEmpty(entry.MetLocation))
                sb.AppendLine($"- **{text.MetLocation}**: {entry.MetLocation}");
            sb.AppendLine($"- **{text.MetLevel}**: Lv.{entry.MetLevel}");
            if (entry.MetDate.HasValue)
                sb.AppendLine($"- **{text.MetDate}**: {entry.MetDate.Value:yyyy/MM/dd}");
            if (!string.IsNullOrEmpty(entry.EggLocation))
                sb.AppendLine($"- **{text.EggLocation}**: {EscapeMarkdownText(entry.EggLocation)}");
            sb.AppendLine($"- **{text.Language}**: {EscapeMarkdownText(entry.LanguageName)}");
            sb.AppendLine($"- **{text.Friendship}**: {entry.Friendship}");
            if (entry.OriginalTrainerFriendship != entry.Friendship)
                sb.AppendLine($"- **{text.OriginalTrainerFriendship}**: {entry.OriginalTrainerFriendship}");
            if (entry.FatefulEncounter)
                sb.AppendLine($"- **{text.FatefulEncounter}**: {text.Yes}");
        }

        // Ribbons
        if (_options.IncludeRibbons && entry.RibbonInfos != null && entry.RibbonInfos.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"### {text.Ribbons} ({entry.RibbonCount})");
            // Display ribbon icons if paths available
            var ribbonIcons = entry.RibbonInfos
                .Where(r => !string.IsNullOrEmpty(r.IconPath))
                .Select(r => $"![{r.Name}]({r.IconPath!.Replace('\\', '/')})");
            if (ribbonIcons.Any())
                sb.AppendLine(string.Join(" ", ribbonIcons));
            // Also list names
            sb.AppendLine(string.Join(", ", entry.Ribbons!));
        }


        // Legality
        if (_options.IncludeLegalityReport)
        {
            sb.AppendLine();
            var legalText = entry.IsLegal ? text.LegalStatus : text.IllegalStatus;
            sb.AppendLine($"### {text.Legality}: {legalText}");
        }

        sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendLine();
    }

    private void AppendMarkdownAdvancedInfo(StringBuilder sb, PokemonReportEntry entry)
    {
        var text = ReportText;
        var includeDetailed = _options.VerboseLegalityReport || _options.Has(ReportAdvancedFields.DetailedLegality);
        if (!_options.HasRenderableAdvanced(entry))
            return;

        sb.AppendLine();
        sb.AppendLine($"### {text.AdvancedInfo}");

        if (_options.Has(ReportAdvancedFields.Identity))
        {
            sb.AppendLine($"- **{text.PID}**: `{entry.PID:X8}` | **{text.EC}**: `{entry.EncryptionConstant:X8}`");
            sb.AppendLine($"- **TID / SID / TSV**: {entry.TID} / {entry.SID} / {entry.TSV}");
            if (entry.HomeTracker > 0)
                sb.AppendLine($"- **{text.HomeTracker}**: {entry.HomeTracker}");
        }

        if (_options.Has(ReportAdvancedFields.Rng) && !string.IsNullOrEmpty(entry.PIDIVMethod))
            sb.AppendLine($"- **{text.Rng}**: {EscapeMarkdownText(entry.PIDIVMethod)}");

        if (_options.Has(ReportAdvancedFields.Encounter) && (!string.IsNullOrEmpty(entry.EncounterName) || !string.IsNullOrEmpty(entry.EncounterType)))
        {
            sb.AppendLine($"- **{text.EncounterName}**: {EscapeMarkdownText(entry.EncounterName)}");
            if (!string.IsNullOrEmpty(entry.EncounterType))
                sb.AppendLine($"- **{text.EncounterType}**: {EscapeMarkdownText(entry.EncounterType)}");
        }

        if (includeDetailed && !string.IsNullOrEmpty(entry.LegalityReportVerbose))
        {
            sb.AppendLine($"- **{text.Legality}**:");
            sb.AppendLine();
            sb.AppendLine("<details>");
            sb.AppendLine($"<summary>{text.ExpandDetailedReport}</summary>");
            sb.AppendLine();
            sb.AppendLine("```");
            foreach (var line in entry.LegalityReportVerbose.Split('\n'))
            {
                var trimmed = line.Trim();
                if (!string.IsNullOrEmpty(trimmed))
                    sb.AppendLine(trimmed);
            }
            sb.AppendLine("```");
            sb.AppendLine("</details>");
        }
    }

    private void AppendMarkdownContents(StringBuilder sb, List<PokemonReportEntry> entries, BoxReportText text)
    {
        if (entries.Count == 0)
            return;

        sb.AppendLine($"### {text.Contents}");
        sb.AppendLine();
        sb.AppendLine($"| # | {text.Title} | {text.Type} | {text.Legality} |");
        sb.AppendLine("|---:|---|---|---|");
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var anchor = $"pokemon-{entry.Species}-{entry.PID:X8}".ToLowerInvariant();
            var form = string.IsNullOrEmpty(entry.FormName) ? "" : $" ({entry.FormName})";
            var shiny = entry.IsShiny ? " ★" : "";
            var status = entry.IsLegal ? text.LegalStatus : text.IllegalStatus;
            sb.AppendLine($"| {i + 1} | [{EscapeMarkdownTable(entry.SpeciesName + form + shiny)}](#{anchor}) | Lv.{entry.Level} | {status} |");
        }
        sb.AppendLine();
    }

    private static string EscapeMarkdownText(string? value) => string.IsNullOrEmpty(value)
        ? string.Empty
        : value.Replace("\\", "\\\\").Replace("`", "\\`").Replace("\r", " ").Replace("\n", " ");

    private static string EscapeMarkdownTable(string? value) => EscapeMarkdownText(value).Replace("|", "\\|");

    private static string EscapeMarkdownAttribute(string? value) => EscapeMarkdownText(value).Replace("\"", "&quot;");
}
