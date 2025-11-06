using System;
using System.Collections.Generic;
using System.Linq;

namespace PKHeX.Core.Enhancements;

/// <summary>
/// Logic for handling <see cref="ShowdownSet"/> data.
/// </summary>

/// <summary>
/// 处理 <see cref="ShowdownSet"/> 相关文本/粘贴数据的工具类。
/// 提供检测是否为 Showdown 队伍备份、从粘贴文本解析出 Set 列表以及判断文本是否包含 Showdown 数据的辅助方法。
/// </summary>
public static class ShowdownUtil
{
    /// <summary>
    /// Checks whether a paste is a showdown team backup
    /// </summary>
    /// <param name="paste">paste to check</param>
    /// <returns>Returns bool</returns>
    
    /// <summary>
    /// 检查给定粘贴文本是否以 Showdown 队伍备份的标记开头（即是否为团队备份格式）。
    /// </summary>
    /// <param name="paste">要检查的粘贴文本切片。</param>
    /// <returns>若文本以团队备份标记开头则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
    public static bool IsTeamBackup(ReadOnlySpan<char> paste) => paste.StartsWith(ShowdownTeamSet.MagicMark);

    /// <summary>
    /// A method to get a list of ShowdownSet(s) from a string paste
    /// Needs to be extended to hold several teams
    /// </summary>
    /// <param name="paste"></param>
    
    /// <summary>
    /// 从粘贴文本中获取一组 <see cref="ShowdownSet"/> 实体列表。
    /// 方法会在检测到团队备份（由 <see cref="ShowdownTeamSet.MagicMark"/> 标记）时，
    /// 将所有团队中的 Set 合并后返回；否则直接调用 <see cref="ShowdownParsing.GetShowdownSets(string)"/> 解析单个或多组 Set。
    /// </summary>
    /// <param name="paste">包含 Showdown 格式队伍或 Sets 的原始粘贴文本。</param>
    /// <returns>返回解析得到的 <see cref="ShowdownSet"/> 列表（可能为空）。</returns>
    public static List<ShowdownSet> ShowdownSets(string paste)
    {
        paste = paste.Trim(); // Remove White Spaces
        if (IsTeamBackup(paste))
            return [.. ShowdownTeamSet.GetTeams(paste).SelectMany(z => z.Team)];
        return [.. ShowdownParsing.GetShowdownSets(paste)];
    }

    /// <summary>
    /// Checks the input text is a showdown set or not
    /// </summary>
    /// <param name="source">Concatenated showdown strings</param>
    /// <returns>boolean of the summary</returns>
    
    /// <summary>
    /// 检查给定文本是否为 Showdown 实体数据（用于快速判断复制板内容是否包含可解析的 Pokemon）。
    /// </summary>
    /// <param name="source">要检测的文本切片（可能是多行的拼接字符串）。</param>
    /// <returns>若文本看起来为 Showdown 数据则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
    /// <remarks>
    /// 判定逻辑：若文本为团队备份直接返回 true；否则取首行并尝试以 <see cref="ShowdownSet"/> 的构造逻辑解析其物种字段来判断是否有效。
    /// </remarks>
    public static bool IsTextShowdownData(ReadOnlySpan<char> source)
    {
        source = source.Trim();
        if (IsTeamBackup(source))
            return true;

        int first = source.IndexOf('\n');
        if (first < 0)
            first = source.Length;
        var slice = source[..first].Trim();
        return new ShowdownSet(slice).Species != 0;
    }
}
