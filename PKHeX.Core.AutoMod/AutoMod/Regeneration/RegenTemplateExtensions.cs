using System;
using System.Collections.Generic;
using System.Linq;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// 为再生成（Regen）相关的模板类型提供的扩展方法集合。
/// 包含用于规范形态、修正战斗招式、调整 Tera 类型与性别等的预处理工具方法，以及从 PKM 数据生成再生成文本的方法。
/// </summary>
public static class RegenTemplateExtensions
{
    /// <summary>
    /// 修正模板的形态（Form）。
    /// 对于仅在战斗中存在的形态（battle-only forms），将其转换为非战斗状态下的对应形态。
    /// </summary>
    /// <param name="set">要修正的再生成模板（扩展目标）。</param>
    /// <param name="gen">目标世代（用于形态判定）。</param>
    public static void SanitizeForm(this RegenTemplate set, byte gen)
    {
        // Core uses Average/Super before Gen 9 and Medium/Jumbo in newer contexts.
        // Normalize the retained input name rather than trusting a zero form from an older parser.
        if (set.Species is (ushort)Species.Pumpkaboo or (ushort)Species.Gourgeist)
        {
            set.Form = set.FormName.ToUpperInvariant() switch
            {
                "AVERAGE" or "MEDIUM" => 0,
                "SMALL" => 1,
                "LARGE" => 2,
                "SUPER" or "JUMBO" => 3,
                _ => set.Form,
            };
        }

        //Zygarde can only be forms 2 or 3 until HOME compatibility
        if (set.Species == (ushort)Species.Zygarde && set.Context == EntityContext.Gen9a)
            set.Form = set.Form == 0 ? (byte)3 : set.Form == 1 ? (byte)2 : set.Form;
        // Scatterbug must be Meadow, Spewpa must be Meadow or Marine (M&Ms only) until HOME compatibility
        if (set.Context == EntityContext.Gen9a && ((set.Species == (ushort)Species.Scatterbug && set.Form is not 4) || (set.Species == (ushort)Species.Spewpa && set.Form is not 8 && set.Form is not 4) || (set.Species == (ushort)Species.Vivillon && set.Form is not 8 && set.Form is not 4)))
            set.Form = 6;
        
        if (!FormInfo.IsBattleOnlyForm(set.Species, set.Form, gen))
            return;

        set.Form = FormInfo.GetOutOfBattleForm(set.Species, set.Form, gen);
    }

    /// <summary>
    /// Showdown quirks lets you have battle only moves in battle only forms. Transform back to base move.
    /// </summary>
    
    /// <summary>
    /// 修正战斗模板中的招式，移除或替换仅存在于战斗专用形态/规则下的异常招式。
    /// 例如将 Zacian / Zamazenta 的 Behemoth Blade/Behemoth Bash 替换为 Iron Head。
    /// </summary>
    /// <param name="set">实现 <see cref="IBattleTemplate"/> 的战斗模板实例（扩展目标）。</param>
    public static void SanitizeBattleMoves(this IBattleTemplate set)
    {
        switch (set.Species)
        {
            case (ushort)Species.Zacian:
            case (ushort)Species.Zamazenta:
                {
                    // Behemoth Blade and Behemoth Bash -> Iron Head
                    // Duplicate moves aren't worth considering, so just replace once for each.
                    var moves = set.Moves.AsSpan();
                    var indexBlade = moves.IndexOf<ushort>(781);
                    if (indexBlade != -1)
                        moves[indexBlade] = 442;
                    var indexBash = moves.IndexOf<ushort>(782);
                    if (indexBash != -1)
                        moves[indexBash] = 442;
                    break;
                }
        }
    }

    /// <summary>
    /// TeraType restrictions being fixed before the set is even generated
    /// </summary>
    
    /// <summary>
    /// 在生成之前修正 Tera 类型限制。
    /// 对于 Ogerpon（特殊物种），若当前 TeraType 与形态不匹配则替换为一个有效的 TeraType。
    /// </summary>
    /// <param name="set">要修正的再生成模板（扩展目标）。</param>
    public static void SanitizeTeraTypes(this RegenTemplate set)
    {
        if (set.Species == (int)Species.Ogerpon && !TeraTypeUtil.IsValidOgerpon((byte)set.TeraType, set.Form))
            set.TeraType = ShowdownEdits.GetValidOpergonTeraType(set.Form);
    }

    /// <summary>
    /// General method to preprocess sets excluding invalid forms. (handled in a future method)
    /// </summary>
    /// <param name="set">Showdown set passed to the function</param>
    /// <param name="personal">Personal data for the desired form</param>
    
    /// <summary>
    /// 根据物种的个人信息修正模板的性别字段。
    /// 若物种为仅雌性/仅雄性/无性别类型，则将模板的 Gender 设置为对应值。
    /// </summary>
    /// <param name="set">要修正的再生成模板（扩展目标）。</param>
    /// <param name="personal">目标物种的个人信息（用于判断性别约束）。</param>
    public static void FixGender(this RegenTemplate set, PersonalInfo personal)
    {
        if (personal.OnlyFemale && set.Gender != 1)
            set.Gender = 1;
        else if (personal.OnlyMale && set.Gender != 0)
            set.Gender = 0;
        else if (personal.Genderless && set.Gender != 2)
            set.Gender = 2;
    }

    /// <summary>
    /// 从单个 <see cref="PKM"/> 对象生成对应的再生成（Regen）文本表示。
    /// 若 <see cref="PKM.Species"/> 为 0 则返回空字符串。
    /// </summary>
    /// <param name="pk">要转换的 <see cref="PKM"/> 实例（扩展目标）。</param>
    /// <returns>生成的再生成文本，或在物种为 0 时返回空字符串。</returns>
    public static string GetRegenText(this PKM pk) => pk.Species == 0 ? string.Empty : new RegenTemplate(pk).Text;
    
    /// <summary>
    /// 从一段 <see cref="PKM"/> 数据（Span）中生成所有非空物种的再生成文本序列。
    /// </summary>
    /// <param name="data">包含若干 <see cref="PKM"/> 实例的 Span（扩展目标）。</param>
    /// <returns>一个可枚举序列，包含每个非空物种的再生成文本。</returns>
    public static IEnumerable<string> GetRegenSets(this Span<PKM> data) => data.ToArray().Where(p => p.Species != 0).Select(GetRegenText);

    /// <summary>
    /// 将从 <see cref="PKM"/> 数据生成的再生成文本集合以指定分隔符连接为单个字符串。
    /// </summary>
    /// <param name="data">包含若干 <see cref="PKM"/> 实例的 Span（扩展目标）。</param>
    /// <param name="separator">用于连接各再生成文本的分隔符字符串。</param>
    /// <returns>由所有再生成文本通过 <paramref name="separator"/> 连接得到的单一字符串。</returns>
    public static string GetRegenSets(this Span<PKM> data, string separator) => string.Join(separator, data.GetRegenSets());
}
