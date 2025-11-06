using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PKHeX.Core.Enhancements;

/// <summary>
/// PKM 预览类，继承自 <see cref="EntitySummary"/>，用于以简化形式表示 PKM 实体并导出预览数据。
/// 此类使用主构造函数接收原始 <see cref="PKM"/> 对象与本地化字符串集合 <see cref="GameStrings"/>。
/// </summary>
/// <remarks>
/// 该类型主要用于 UI 预览与批量导出（例如 CSV 导出）的场景，包含对若干显示字段的聚合与格式化逻辑（继承自基类）。
/// </remarks>
public sealed class PKMPreview(PKM p, GameStrings strings) : EntitySummary(p, strings)
{
    /// <summary>
    /// 将给定的 PKMPreview 列表导出为 CSV 文件并写入到指定路径下的 `boxdump.csv`。
    /// </summary>
    /// <param name="pklist">要导出的 PKMPreview 枚举。会按物种 (Species) 升序排序后导出。</param>
    /// <param name="path">导出文件所在目录路径。函数会在该目录下创建或覆盖 `boxdump.csv`。</param>
    /// <remarks>
    /// 当前为示范性实现（POC），仅导出常用字段并以 UTF-8 编码写入。
    /// 注意：字段中若包含逗号或换行可能需额外转义/包裹，当前实现未做 CSV 字段转义处理。
    /// </remarks>
    public static void ExportCSV(IEnumerable<PKMPreview> pklist, string path)
    {
        // 按 Species 排序，生成容易阅读的输出顺序
        var sortedprev = pklist.OrderBy(p => p.Species).ToList();
        // Todo: Complete function. POC
        var sb = new StringBuilder();
        // CSV 头部字段列表（注意：字段顺序应与下面的 AppendJoin 保持一致）
        const string headers = "Nickname, Species, Nature, Gender, ESV, Hidden Power, Ability, Move 1, Move 2, Move 3, Move 4, Held Item, HP, ATK, DEF, SPA, SPD, SPE, Met Location, Egg Location, Ball, OT, Version, OT Language, Legal, Country, Region, 3DS Region, PID, EC, HP IVs, ATK IVs, DEF IVs, SPA IVs, SPD IVs, SPE IVs, EXP, Level, Markings, Handling Trainer, Met Level, Shiny, TID, SID, Friendship, Met Year, Met Month, Met Day";
        sb.AppendLine(headers);
        foreach (PKMPreview p in sortedprev)
        {
            // 默认地域/控制台区域信息为 N/A，若实体实现了 IGeoTrack 则填充实际数据
            var country = "N/A";
            var region = "N/A";
            var DSRegion = "N/A";
            if (p.Entity is IGeoTrack gt)
            {
                country = gt.Country.ToString();
                region = gt.Region.ToString();
                DSRegion = gt.ConsoleRegion.ToString();
            }
            
            // 将各列按顺序连接为一行 CSV（当前未对包含逗号的字段做引号包裹）
            sb.AppendJoin(",",
                p.Nickname,
                p.Species,
                p.Nature,
                p.Gender,
                p.ESV,
                p.HP_Type,
                p.Ability,
                p.Move1,
                p.Move2,
                p.Move3,
                p.Move4,
                p.HeldItem,
                p.HP,
                p.ATK,
                p.DEF,
                p.SPA,
                p.SPD,
                p.SPE,
                p.MetLoc,
                p.EggLoc,
                p.Ball,
                p.OT,
                p.Version,
                p.OTLang,
                p.Legal,
                country,
                region,
                DSRegion,
                p.PID,
                p.EC,
                p.IV_HP.ToString(),
                p.IV_ATK.ToString(),
                p.IV_DEF.ToString(),
                p.IV_SPA.ToString(),
                p.IV_SPD.ToString(),
                p.IV_SPE.ToString(),
                p.EXP.ToString(),
                p.Level.ToString(),
                p.NotOT,
                p.MetLevel.ToString(),
                p.IsShiny.ToString(),
                p.TID16.ToString(),
                p.SID16.ToString(),
                p.Friendship.ToString(),
                p.MetYear.ToString(),
                p.MetMonth.ToString(),
                p.MetDay.ToString()).AppendLine();
        }

        // 将生成的 CSV 内容写入目标文件（使用 UTF-8 编码）
        File.WriteAllText(Path.Combine(path, "boxdump.csv"), sb.ToString(), Encoding.UTF8);
    }
}
