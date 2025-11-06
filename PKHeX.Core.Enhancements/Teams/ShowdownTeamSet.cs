using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;

namespace PKHeX.Core.Enhancements;

/// <summary>
/// Full party worth of <see cref="ShowdownSet"/> data, and page metadata.
/// </summary>

/// <summary>
/// 表示一整队由 <see cref="ShowdownSet"/> 组成的队伍及其页面元数据。
/// 包含队名（TeamName）、队伍实体列表（Team）与对战格式（Format），并提供导出与解析辅助方法。
/// </summary>
/// <remarks>
/// 此记录类型用于从粘贴内容中解析并表示以 Showdown 格式标记的多套队伍块（使用 MagicMark 分隔）。
/// </remarks>
public record ShowdownTeamSet(string TeamName, IReadOnlyList<ShowdownSet> Team, string Format)
{
    /// <summary>
    /// 标记分隔符常量，用于标识队伍区块的起止行（例如 `=== [Gen 8] OU ===`）。
    /// </summary>
    public const string MagicMark = "===";

    /// <summary>
    /// 简要摘要字符串，通常用于 UI 显示：格式 + 队名。
    /// </summary>
    public string Summary => $"{Format}: {TeamName}";

    /// <summary>
    /// 将当前队伍按指定的导出设置序列化为文本并返回字符串。
    /// </summary>
    /// <param name="settings">导出时使用的 <see cref="BattleTemplateExportSettings"/> 设置。</param>
    /// <returns>返回导出的文本内容（含标题行与每个 <see cref="ShowdownSet"/> 的文本表示）。</returns>
    public string Export(BattleTemplateExportSettings settings)
    {
        var sb = new StringBuilder();
        return Export(sb, settings);
    }

    /// <summary>
    /// 将当前队伍附加到传入的 <see cref="StringBuilder"/> 并返回最终文本。
    /// </summary>
    /// <param name="sb">用于累积导出文本的 <see cref="StringBuilder"/> 实例。</param>
    /// <param name="settings">导出时使用的 <see cref="BattleTemplateExportSettings"/> 设置。</param>
    /// <returns>返回 <paramref name="sb"/> 当前的字符串内容（包含本队伍导出内容）。</returns>
    public string Export(StringBuilder sb, BattleTemplateExportSettings settings)
    {
        sb.AppendLine(GetHeading(Format, TeamName));
        foreach (var set in Team)
            sb.AppendLine(set.GetText(settings));
        return sb.ToString();
    }
    
    /// <summary>
    /// 生成队伍区块的标题行（用于导出与识别），格式为：`=== [format] name ===`。
    /// </summary>
    /// <param name="format">对战格式的字符切片（例如 "Gen 8"）。</param>
    /// <param name="name">队伍名称的字符切片。</param>
    /// <returns>返回格式化后的标题行字符串。</returns>
    public static string GetHeading(ReadOnlySpan<char> format, ReadOnlySpan<char> name)
        => $"{MagicMark} [{format}] {name} {MagicMark}";

    
    /// <summary>
    /// 判断给定行是否为 Showdown 队伍区块的标题行（即使用 <see cref="MagicMark"/> 两端包裹且长度合理）。
    /// </summary>
    /// <param name="line">待检测的字符切片行文本。</param>
    /// <returns>若该行为队伍标题行则返回 true，否则返回 false。</returns>
    public static bool IsLineShowdownTeam(ReadOnlySpan<char> line)
    {
        var trim = line.Trim(); // Just to be sure.
        // Allow for `===*===`, and not `===` as the inner portion has Team details.
        return trim.Length > MagicMark.Length * 2 && trim.StartsWith(MagicMark) && trim.EndsWith(MagicMark);
    }

    /// <summary>
    /// 从给定的粘贴文本中解析并提取所有标记的 Showdown 队伍区块，返回对应的 <see cref="ShowdownTeamSet"/> 列表。
    /// </summary>
    /// <param name="paste">包含可能多个队伍区块的原始粘贴文本（按换行分割解析）。</param>
    /// <returns>返回解析得到的队伍列表；若未找到任何有效队伍则返回空列表。</returns>
    /// <remarks>
    /// 解析流程：遍历每一行，定位以 <see cref="MagicMark"/> 标记的标题行，收集标题与随后到下一个标题行之间的行作为队伍内容，
    /// 并调用 <see cref="ShowdownParsing.GetShowdownSets"/> 将队伍内容解析为 <see cref="ShowdownSet"/> 列表。
    /// </remarks>
    public static List<ShowdownTeamSet> GetTeams(string paste)
    {
        string[] lines = paste.Split('\n');
        var result = new List<ShowdownTeamSet>();
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (string.IsNullOrWhiteSpace(line))
                continue;

            if (!IsLineShowdownTeam(line))
                continue;

            if (!TryReadTeamLine(line, out var format, out var name))
                continue; // No name

            // find end
            int end = i + 1;
            while (end < lines.Length)
            {
                if (IsLineShowdownTeam(lines[end]))
                    break;
                end++;
            }

            var teamlines = lines.Skip(i + 1).Take(end - i - 1);
            var sets = ShowdownParsing.GetShowdownSets(teamlines).ToList();
            if (sets.Count == 0)
                continue;

            result.Add(new ShowdownTeamSet(name, sets, format));

            i = end - 1;
        }
        return result;
    }

    /// <summary>
    /// 尝试从完整的队伍标题行中读取格式与名称（例如 `=== [Gen 8] OU ===`）。
    /// </summary>
    /// <param name="line">包含完整分隔符的行文本切片。</param>
    /// <param name="format">输出参数：解析出的格式字符串（若返回 true 则非空）。</param>
    /// <param name="name">输出参数：解析出的队伍名称字符串（若返回 true 则非空）。</param>
    /// <returns>成功解析则返回 true；否则返回 false（包括格式不匹配或内容非法）。</returns>
    private static bool TryReadTeamLine(ReadOnlySpan<char> line,
        [NotNullWhen(true)] out string? format,
        [NotNullWhen(true)] out string? name)
    {
        // ===[Gen 8] OU===
        format = name = null;
        var start = line.IndexOf(MagicMark);
        if (start == -1) return false;
        var end = line.LastIndexOf(MagicMark);
        if (end == -1) return false;

        var inner = line[(start + 3)..end].Trim();
        if (inner.IndexOf(MagicMark) != -1)
            return false; // Shouldn't have.

        return TryGetFormatAndName(inner, out format, out name);
    }

    /// <summary>
    /// 从内层字符串（例如 `[Gen 8] OU`）提取格式与名称部分。
    /// </summary>
    /// <param name="line">去掉外部分隔符后的内层字符切片。</param>
    /// <param name="format">输出参数：方括号中的格式文本（去除两端空白）。</param>
    /// <param name="name">输出参数：方括号后剩余部分作为名称（去除两端空白）。</param>
    /// <returns>若成功提取并满足基本语法（以 `[` 开头并包含 `]`）则返回 true，否则返回 false。</returns>
    private static bool TryGetFormatAndName(ReadOnlySpan<char> line,
        [NotNullWhen(true)] out string? format,
        [NotNullWhen(true)] out string? name)
    {
        // [Gen 8] OU
        format = name = null;
        if (!line.StartsWith('['))
            return false;
        var formatEnd = line.IndexOf(']');
        if (formatEnd == -1)
            return false;

        var nameStart = formatEnd + 1;
        if (nameStart >= line.Length)
            return false;
        var end = line.Length - 1;

        format = line[1..formatEnd].Trim().ToString();
        name = line[nameStart..end].Trim().ToString();
        return true;
    }
}
