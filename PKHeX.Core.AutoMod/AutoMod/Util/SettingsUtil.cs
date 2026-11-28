using System;
using System.Collections.Generic;
using System.Linq;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// 提供与设置相关的辅助方法。
/// 目前包含用于规范化游戏版本优先级顺序的工具方法。
/// </summary>
public static class SettingsUtil
{
    // Core may define saved IDs before their encounter/evolution context is implemented.
    internal static bool IsSupportedEncounterVersion(GameVersion version) =>
        version.IsValidSavedVersion() && version.Context.IsValid;

    /// <summary>
    /// 清理并规范化优先顺序列表：确保包含所有已实现遭遇上下文的有效存档版本（按降序），
    /// 并移除列表中非有效版本与重复项。
    /// </summary>
    /// <param name="versionList">要被规范化的版本列表；方法会在该列表中添加缺失的合法版本并返回清理后的结果集合。</param>
    /// <returns>
    /// 返回一个已规范化的 <see cref="List{GameVersion}"/>，其中包含所有支持遭遇搜索的有效存档版本（按 Reverse 得到的顺序）且不包含非法或重复项。
    /// </returns>
    /// <remarks>
    /// 注：方法会在传入的 <paramref name="versionList"/> 上添加任何缺失的合法版本（保留原有元素顺序再追加缺失项），
    /// 最终通过与合法版本集合取交集并清理重复项后返回结果。感谢 Anubis 与 Koi 提供思路。
    /// </remarks>
    public static List<GameVersion> SanitizePriorityOrder(List<GameVersion> versionList) // Thank you Anubis and Koi
    {
        var validVersions = Enum.GetValues<GameVersion>()
            .Where(IsSupportedEncounterVersion).Reverse()
            .ToList();

        foreach (var ver in validVersions)
        {
            if (!versionList.Contains(ver))
                versionList.Add(ver); // Add any missing versions.
        }

        // Remove any versions in cfg.PriorityOrder that are not in validVersions and clean up duplicates in the process.
        return [.. versionList.Intersect(validVersions)];
    }
}