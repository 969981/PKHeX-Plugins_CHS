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
        var sb = new StringBuilder();
        sb.AppendLine("# 宝可梦盒子报告 (Pokémon Box Report)");
        sb.AppendLine();

        // Summary section
        if (summary != null && _options.IncludeSummary)
        {
            sb.AppendLine("## 存档摘要 (Save Summary)");
            sb.AppendLine();
            sb.AppendLine($"| 项目 | 值 |");
            sb.AppendLine($"|------|-----|");
            sb.AppendLine($"| **训练家** | {summary.TrainerName} ({summary.TrainerGender}) |");
            sb.AppendLine($"| **TID/SID** | {summary.TID16} / {summary.SID16} |");
            if (summary.TrainerTID7 > 0)
                sb.AppendLine($"| **完整ID** | {summary.TrainerTID7} / {summary.TrainerSID7} |");
            sb.AppendLine($"| **游戏版本** | {summary.GameVersion} |");
            sb.AppendLine($"| **语言** | {summary.Language} |");
            sb.AppendLine($"| **生成时间** | {summary.GeneratedAt:yyyy-MM-dd HH:mm:ss} |");
            sb.AppendLine();

            sb.AppendLine("### 统计 (Statistics)");
            sb.AppendLine();
            sb.AppendLine($"- **宝可梦总数**: {summary.TotalCount}");
            sb.AppendLine($"  - 公 (♂): {summary.MaleCount}");
            sb.AppendLine($"  - 母 (♀): {summary.FemaleCount}");
            sb.AppendLine($"  - 无性别: {summary.GenderlessCount}");
            sb.AppendLine($"- **闪光 (Shiny)**: {summary.ShinyCount}");
            sb.AppendLine($"- **合法 (Legal)**: {summary.LegalCount}");
            sb.AppendLine($"- **非法 (Illegal)**: {summary.IllegalCount}");
            sb.AppendLine();

            if (summary.OriginGameCounts.Count > 0)
            {
                sb.AppendLine("### 来源版本分布 (Origin Games)");
                sb.AppendLine();
                foreach (var kvp in summary.OriginGameCounts.OrderByDescending(x => x.Value))
                {
                    sb.AppendLine($"- {kvp.Key}: {kvp.Value}");
                }
                sb.AppendLine();
            }

            sb.AppendLine("---");
            sb.AppendLine();
        }
        else
        {
            sb.AppendLine($"生成时间: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"共 {entries.Count} 只宝可梦");
            sb.AppendLine();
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
        // Header with sprite
        if (_options.IncludeSprite && !string.IsNullOrEmpty(entry.SpriteRelativePath))
        {
            sb.AppendLine($"![{entry.SpeciesName}]({entry.SpriteRelativePath.Replace('\\', '/')})");
            sb.AppendLine();
        }

        var shinyMark = entry.IsShiny ? " ★" : "";
        var alphaMark = entry.IsAlpha ? " α" : "";
        var formDisplay = !string.IsNullOrEmpty(entry.FormName) ? $" ({entry.FormName})" : "";
        sb.AppendLine($"## #{entry.Species:D4} {entry.SpeciesName}{formDisplay}{shinyMark}{alphaMark} (Lv.{entry.Level})");

        if (!string.IsNullOrEmpty(entry.Nickname) && entry.Nickname != entry.SpeciesName)
        {
            sb.AppendLine($"**昵称**: {entry.Nickname}");
        }

        // Location info
        if (_options.IncludeLocationInfo && entry.BoxIndex >= 0)
        {
            sb.AppendLine($"**位置**: {entry.BoxName} - 槽位 {entry.SlotIndex + 1}");
        }

        // Type info
        var typeDisplay = !string.IsNullOrEmpty(entry.Type2Name)
            ? $"{entry.Type1Name} / {entry.Type2Name}"
            : entry.Type1Name;
        sb.AppendLine($"**属性**: {typeDisplay}");

        if (_options.IncludeBasicInfo)
        {
            sb.AppendLine();
            sb.AppendLine("### 基础信息");
            sb.AppendLine($"- **PID**: `{entry.PID:X8}` | **EC**: `{entry.EncryptionConstant:X8}`");
            sb.AppendLine($"- **性别**: {entry.Gender}");

            // Nature with mint
            if (entry.HasMintNature)
                sb.AppendLine($"- **性格**: {entry.Nature} → {entry.StatNature} (薄荷修正)");
            else
                sb.AppendLine($"- **性格**: {entry.Nature}");

            sb.AppendLine($"- **特性**: {entry.Ability}");
            if (!string.IsNullOrEmpty(entry.HeldItem))
            {
                if (!string.IsNullOrEmpty(entry.HeldItemIconPath))
                    sb.AppendLine($"- **携带物**: ![item]({entry.HeldItemIconPath.Replace('\\', '/')}) {entry.HeldItem}");
                else
                    sb.AppendLine($"- **携带物**: {entry.HeldItem}");
            }
            sb.AppendLine($"- **精灵球**: {entry.Ball}");

            // Stats - separate lines format
            sb.AppendLine();
            sb.AppendLine("**能力值** (HP/攻击/防御/特攻/特防/速度):");
            if (entry.BaseStats != null && entry.ActualStats != null)
            {
                sb.AppendLine($"- **种族值**: {entry.BaseStats.HP} / {entry.BaseStats.ATK} / {entry.BaseStats.DEF} / {entry.BaseStats.SPA} / {entry.BaseStats.SPD} / {entry.BaseStats.SPE} (总计: {entry.BST})");
                sb.AppendLine($"- **个体值**: {entry.IV_HP} / {entry.IV_ATK} / {entry.IV_DEF} / {entry.IV_SPA} / {entry.IV_SPD} / {entry.IV_SPE}");
                sb.AppendLine($"- **努力值**: {entry.EV_HP} / {entry.EV_ATK} / {entry.EV_DEF} / {entry.EV_SPA} / {entry.EV_SPD} / {entry.EV_SPE}");
                sb.AppendLine($"- **实际值**: {entry.ActualStats.HP} / {entry.ActualStats.ATK} / {entry.ActualStats.DEF} / {entry.ActualStats.SPA} / {entry.ActualStats.SPD} / {entry.ActualStats.SPE}");
            }
            else
            {
                sb.AppendLine($"- **个体值**: {entry.IVs}");
                sb.AppendLine($"- **努力值**: {entry.EVs}");
            }

            sb.AppendLine();
            sb.AppendLine($"- **训练家**: {entry.OT} ({entry.OriginalTrainerGender}) (TID: {entry.TID}, SID: {entry.SID})");
            if (entry.HomeTracker > 0)
                sb.AppendLine($"- **HOME追踪码**: {entry.HomeTracker}");
        }

        if (_options.IncludeMoves && entry.Moves != null)
        {
            sb.AppendLine();
            sb.AppendLine("### 招式");
            sb.AppendLine("| # | 招式 | 属性 | PP |");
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
                sb.AppendLine("### 回忆技能");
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
                sb.AppendLine("### 游戏特殊属性");

                // Size/Scale info
                if (entry.Scale > 0)
                    sb.AppendLine($"- **体型 (Scale)**: {entry.Scale}");
                else if (entry.HeightScalar > 0 || entry.WeightScalar > 0)
                    sb.AppendLine($"- **身高/体重标量**: {entry.HeightScalar} / {entry.WeightScalar}");

                // Tera Type (SV)
                if (!string.IsNullOrEmpty(entry.TeraTypeCurrentName))
                {
                    if (entry.HasTeraTypeOverride)
                        sb.AppendLine($"- **太晶属性**: {entry.TeraTypeOriginalName} → {entry.TeraTypeCurrentName}");
                    else
                        sb.AppendLine($"- **太晶属性**: {entry.TeraTypeCurrentName}");
                }

                // Dynamax (SwSh)
                if (entry.DynamaxLevel > 0)
                {
                    sb.AppendLine($"- **极巨化等级**: {entry.DynamaxLevel}");
                    if (entry.CanGigantamax)
                        sb.AppendLine($"- **超极巨化**: 是");
                }

                // Alpha (PLA)
                if (entry.IsAlpha)
                    sb.AppendLine($"- **头目 (Alpha)**: 是");
            }
        }

        // Additional info
        if (_options.IncludeAdditionalInfo)
        {
            sb.AppendLine();
            sb.AppendLine("### 附加信息");
            sb.AppendLine($"- **来源版本**: {entry.OriginGame}");
            if (!string.IsNullOrEmpty(entry.MetLocation))
                sb.AppendLine($"- **相遇地点**: {entry.MetLocation}");
            sb.AppendLine($"- **相遇等级**: Lv.{entry.MetLevel}");
            if (entry.MetDate.HasValue)
                sb.AppendLine($"- **相遇日期**: {entry.MetDate.Value:yyyy/MM/dd}");
            sb.AppendLine($"- **亲密度**: {entry.Friendship}");
            if (entry.FatefulEncounter)
                sb.AppendLine($"- **命中注定**: 是");
        }

        // Ribbons
        if (_options.IncludeRibbons && entry.RibbonInfos != null && entry.RibbonInfos.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"### 缎带 ({entry.RibbonCount})");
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
            var legalText = entry.IsLegal ? "✓ 合法 (Legal)" : "✗ 非法 (Illegal)";
            sb.AppendLine($"### 合法性: {legalText}");
            if (_options.VerboseLegalityReport || !entry.IsLegal)
            {
                // Show detailed legality report
                if (!string.IsNullOrEmpty(entry.LegalityReportVerbose))
                {
                    sb.AppendLine();
                    sb.AppendLine("<details>");
                    sb.AppendLine("<summary>点击展开详细报告 / Click to expand details</summary>");
                    sb.AppendLine();
                    sb.AppendLine("```");
                    // Format the legality report for better readability
                    var lines = entry.LegalityReportVerbose.Split('\n');
                    foreach (var line in lines)
                    {
                        var trimmed = line.Trim();
                        if (!string.IsNullOrEmpty(trimmed))
                        {
                            sb.AppendLine(trimmed);
                        }
                    }
                    sb.AppendLine("```");
                    sb.AppendLine();
                    sb.AppendLine("</details>");
                }
            }
        }

        sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendLine();
    }
}
