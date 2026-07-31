using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// 提供与再生成（regeneration）相关的工具方法集合。
/// 包含从文本行解析训练家信息、处理过滤器指令、OT/昵称的语言变换，以及根据世代获取游戏版本等辅助函数。
/// 所有方法均为静态，设计用于解析与构建再生模板相关的数据。
/// </summary>
public static class RegenUtil
{
    /// <summary>
    /// Ingests lines from <see cref="lines"/> and removes any that were consumed.
    /// </summary>
    
    /// <summary>
    /// 从给定的 <paramref name="lines"/> 中提取训练家信息并移除已被消费的行。
    /// 会尝试解析键值对（例如 "OT: Name"、"TID: 123"、"SID: 456"、"OTGender: F" 等）。
    /// </summary>
    /// <param name="lines">输入的解析行集合；方法会在成功解析某行后将该行从集合中移除。</param>
    /// <param name="format">目标格式/世代（以字节表示），用于决定最终 TID/SID 的打包方式。</param>
    /// <param name="tr">输出解析得到的训练家信息（实现为 <see cref="ITrainerInfo"/>）。</param>
    /// <returns>如果至少解析出一项有意义的信息并且包含 TID 或 SID（或两者），则返回 <c>true</c>；否则返回 <c>false</c>（并可能仍返回部分解析的 <see cref="ITrainerInfo"/>）。</returns>
    public static bool GetTrainerInfo(IList<BattleTemplateParseError> lines, byte format, out ITrainerInfo tr)
    {
        var sti = new SimpleTrainerInfo(GetConcreteVersionFromFormat(format)) { Generation = format };

        bool any = false;
        int TID7 = -1;
        int SID7 = -1;

        for (int i = 0; i < lines.Count;)
        {
            if (lines[i].Type != BattleTemplateParseErrorType.TokenUnknown)
            {
                i++;
                continue;
            }
            if (!TrySplit(lines[i].Value, out var split))
            {
                i++;
                continue;
            }
            var key = split.Key;
            var value = split.Value;
            switch (key)
            {
                case "OT":
                    sti = sti with { OT = value };
                    break;
                case "TID" when int.TryParse(value, out int tid) && tid >= 0:
                    TID7 = tid;
                    break;
                case "SID" when int.TryParse(value, out int sid) && sid >= 0:
                    SID7 = sid;
                    break;
                case "OTGender":
                    sti = sti with { Gender = value is "Female" or "F" ? (byte)1 : (byte)0 };
                    break;
                default:
                    i++; //increment to avoid infinite loop
                    continue;
            }

            any = true;
            lines.RemoveAt(i);
        }

        tr = sti;
        if (!any || (TID7 < 0 && SID7 < 0))
            return any;

        TID7 = Math.Max(TID7, 0);
        SID7 = Math.Max(SID7, 0);
        const int mil = 1_000_000;
        uint repack = ((uint)SID7 * mil) + (uint)TID7;
        tr = sti with { TID16 = format < 7 ? (ushort)TID7 : (ushort)(repack & 0xFFFF), SID16 = format < 7 ? (ushort)SID7 : (ushort)(repack >> 16) };
        return true;
    }

    /// <summary>
    /// 用于键值对分隔的字符（例如 "Key: Value" 中的 ':'）。
    /// </summary>
    private const char Splitter = ':';
    
    /// <summary>
    /// 过滤器行的前缀字符。以此字符开头的行会被视为过滤器/指令行（如 "~p=1"）。
    /// </summary>
    public const char EncounterFilterPrefix = '~';

    /// <summary>
    /// 判断给定的行是否为遭遇过滤器指令（非版本相关）。
    /// 行必须以 <see cref="EncounterFilterPrefix"/> 开头且不以 "Version=" 开始（第 2 个字符之后）。
    /// 如果解析成功，返回相应的 <see cref="StringInstruction"/> 实例。
    /// </summary>
    /// <param name="line">输入行的字符切片。</param>
    /// <param name="result">解析出的 <see cref="StringInstruction"/>（在返回 <c>true</c> 时不为 <c>null</c>）。</param>
    /// <returns>如果该行为有效的遭遇过滤器指令并成功解析，则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
    public static bool IsEncounterFilter(ReadOnlySpan<char> line, [NotNullWhen(true)] out StringInstruction? result)
    {
        result = null;
        if (!line.StartsWith(EncounterFilterPrefix))
            return false;
        if (line[2..].StartsWith("Version="))
            return false;
        var replaced = line[1..];
        return StringInstruction.TryParseFilter(replaced, out result);
    }

    /// <summary>
    /// 判断给定的行是否为版本过滤器指令（以 "Version=" 开头）。
    /// 行必须以 <see cref="EncounterFilterPrefix"/> 开头且第 2 个字符之后以 "Version=" 开始。
    /// 如果解析成功，返回相应的 <see cref="StringInstruction"/> 实例。
    /// </summary>
    /// <param name="line">输入行的字符切片。</param>
    /// <param name="result">解析出的 <see cref="StringInstruction"/>（在返回 <c>true</c> 时不为 <c>null</c>）。</param>
    /// <returns>如果该行为有效的版本过滤器指令并成功解析，则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
    public static bool IsVersionFilter(ReadOnlySpan<char> line, [NotNullWhen(true)] out StringInstruction? result)
    {
        result = null;
        if (!line.StartsWith(EncounterFilterPrefix))
            return false;
        if (!line[2..].StartsWith("Version="))
            return false;
        var replaced = line[1..];
        return StringInstruction.TryParseFilter(replaced, out result);
    }
    
    /// <summary>
    /// 判断给定的行是否为种子（Seed）过滤器指令（以 "Seed=" 开头）。
    /// 返回格式化为十六进制字符串（前缀 "0x"）的种子值（不含行首的过滤器前缀）。
    /// </summary>
    /// <param name="line">输入行的字符切片。</param>
    /// <param name="result">解析出的种子字符串（例如 "0x1234"）；在返回 <c>true</c> 时不为 <c>null</c>。</param>
    /// <returns>如果该行为有效的种子过滤器并包含非空种子值则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
    public static bool IsSeedFilter(ReadOnlySpan<char> line, [NotNullWhen(true)] out string? result)
    {
        result = null;
        if (!line.StartsWith(EncounterFilterPrefix))
            return false;
        if (!line[2..].StartsWith("Seed="))
            return false;
        var replaced = line[7..];
        result = "0x"+replaced.ToString();
        return replaced != string.Empty;
    }
    
    /// <summary>
    /// 将形如 "Key: Value" 的行分割为键和值。
    /// 键为冒号前的部分，值为冒号后的部分并去除两端空白。
    /// </summary>
    /// <param name="line">输入要分割的字符切片。</param>
    /// <param name="result">输出的 (Key, Value) 元组（字符串形式）。</param>
    /// <returns>如果成功分割并找到分隔符则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
    public static bool TrySplit(ReadOnlySpan<char> line, out (string Key, string Value) result)
    {
        result = default;
        var index = line.IndexOf(Splitter);
        if (index < 0)
            return false;
        index = line.IndexOf(Splitter);
        if (index < 0)
            return false;
        var key = line[..index];
        var value = line[(index + 1)..].Trim();
        result = (key.ToString(), value.ToString());
        return true;
    }

    /// <summary>
    /// 获取给定额外再生设置的说明摘要（委派到该设置的 GetSummary 实现）。
    /// </summary>
    /// <param name="extra">要获取摘要的再生设置。</param>
    /// <returns>描述该设置的简短字符串。</returns>
    public static string GetSummary(RegenSetting extra) => extra.GetSummary();

    /// <summary>
    /// 生成并返回训练家的文本摘要，包含 OT、性别、TID 与 SID。
    /// 对于世代 >= 7 会按内部打包格式解包 TID/SID。
    /// </summary>
    /// <param name="trainer">要生成摘要的训练家信息。</param>
    /// <returns>多行字符串，包含 OT、OTGender、TID 与 SID 信息。</returns>
    public static string GetSummary(ITrainerInfo trainer)
    {
        int tid = trainer.TID16;
        int sid = trainer.SID16;
        if (trainer.Generation >= 7)
        {
            const int mil = 1_000_000;
            uint repack = ((uint)sid << 16) + (uint)tid;
            tid = (int)(repack % mil);
            sid = (int)(repack / mil);
        }

        var sb = new StringBuilder();
        sb.AppendLine($"OT: {trainer.OT}");
        sb.AppendLine($"OTGender: {(trainer.Gender == 1 ? "Female" : "Male")}");
        sb.AppendLine($"TID: {tid}");
        sb.AppendLine($"SID: {sid}");
        return sb.ToString();
    }

    /// <summary>
    /// 将给定的 <see cref="StringInstructionSet"/> 转换为多行文本摘要。
    /// 每个过滤器以其比较前缀与属性名/值的形式输出，每个指令以 '.' 开头。
    /// </summary>
    /// <param name="set">要生成摘要的指令集合。</param>
    /// <returns>多行字符串，表示该指令集合的每个条目。</returns>
    public static string GetSummary(StringInstructionSet set)
    {
        var result = new List<string>();
        foreach (var s in set.Filters)
            result.Add($"{StringInstruction.Prefixes[(int)s.Comparer]}{s.PropertyName}={s.PropertyValue}");

        foreach (var s in set.Instructions)
            result.Add($".{s.PropertyName}={s.PropertyValue}");

        return string.Join(Environment.NewLine, result);
    }

    /// <summary>
    /// 将一组 <see cref="StringInstruction"/> 过滤器转换为带有指定前缀的多行字符串表示。
    /// </summary>
    /// <param name="filters">过滤器序列。</param>
    /// <param name="prefix">前缀字符（默认使用 <see cref="EncounterFilterPrefix"/>）。</param>
    /// <returns>使用指定前缀的多行字符串，每行为一个过滤器表达式。</returns>
    public static string GetSummary(IEnumerable<StringInstruction> filters, char prefix = EncounterFilterPrefix)
    {
        var result = new List<string>();
        foreach (var s in filters)
            result.Add($"{prefix}{StringInstruction.Prefixes[(int)s.Comparer]}{s.PropertyName}={s.PropertyValue}");

        return string.Join(Environment.NewLine, result);
    }

    /// <summary>
    /// Clone trainerdata and mutate the language and then return the clone
    /// </summary>
    /// <param name="tr">Trainerdata to clone</param>
    /// <param name="lang">language to mutate</param>
    /// <param name="ver"></param>
    
    
    /// <summary>
    /// 克隆并修改训练家的语言属性，返回修改后的训练家信息副本。
    /// 对于不同的训练家实现（如 <see cref="PokeTrainerDetails"/> 或 <see cref="SimpleTrainerInfo"/>）会采用不同的克隆策略。
    /// </summary>
    /// <param name="tr">要克隆并修改的训练家信息。</param>
    /// <param name="lang">目标语言（若为 <c>null</c> 或无效值则返回原对象）。</param>
    /// <param name="ver">目标游戏版本，用于决定某些默认值或字符变换行为。</param>
    /// <returns>修改语言并返回新的 <see cref="ITrainerInfo"/> 实例（或原始实例）。</returns>
    public static ITrainerInfo MutateLanguage(this ITrainerInfo tr, LanguageID? lang, GameVersion ver)
    {
        if (lang is LanguageID.UNUSED_6 or LanguageID.None or null)
            return tr;

        if (tr is PokeTrainerDetails p)
        {
            var clone = new PokeTrainerDetails(p.Entity.Clone()) { Language = (int)lang };
            clone.OT = MutateOT(clone.OT, lang, ver);
            return clone;
        }
        if (tr is SimpleTrainerInfo s)
        {
            var version = ver.IsValidSavedVersion()
                ? ver
                : Array.Find(GameUtil.GameVersions, z => ver.Contains(z) && z != GameVersion.BU);
            return new SimpleTrainerInfo(version)
            {
                OT = MutateOT(s.OT, lang, version),
                TID16 = s.TID16,
                SID16 = s.SID16,
                Gender = s.Gender,
                Language = (int)lang,
                Context = s.Context,
                ConsoleRegion = s.ConsoleRegion != 0 ? s.ConsoleRegion : (byte)1,
                Region = s.Region != 0 ? s.Region : (byte)7,
                Country = s.Country != 0 ? s.Country : (byte)49,
                Generation = s.Generation,
            };
        }
        return tr;
    }

    /// <summary>
    /// 根据目标语言与游戏版本对 OT（Original Trainer 名称）字符串进行必要的截断与全半角转换。
    /// - 若目标语言为日语/韩语/简体/繁体且存在半角字符，则转换为全角（FullWidth）。
    /// - 若目标语言为非上述语言且存在全角字符，则转换为半角（HalfWidth）。
    /// - 对于部分世代或 Switch（世代 >= 8 或特殊版本）可能不进行转换。
    /// </summary>
    /// <param name="OT">输入的 OT 字符串。</param>
    /// <param name="lang">目标语言（可为 <c>null</c> 表示不变）。</param>
    /// <param name="game">目标游戏版本，用于决定最大长度与是否允许转换。</param>
    /// <returns>经过截断与必要转换后的 OT 字符串。</returns>
    private static string MutateOT(string OT, LanguageID? lang, GameVersion game)
    {
        if (lang == null)
            return OT;

        // Gen 1 Japanese saves only expose the Japanese character table; a
        // Latin default OT cannot be converted by full-width remapping.
        if (game.Generation == 1 && lang == LanguageID.Japanese && !StringConverter1.GetIsJapanese(OT))
            return TrainerName.GameFreakJPN;

        var max = Legal.GetMaxLengthOT(game.Generation, (LanguageID)lang);
        OT = OT[..Math.Min(OT.Length, max)];
        if (GameVersion.GG.Contains(game) || game.Generation >= 8) // switch keyboard only has latin characters, --don't mutate
            return OT;

        var full = lang is LanguageID.Japanese or LanguageID.Korean or LanguageID.ChineseS or LanguageID.ChineseT;
        if (full && GlyphLegality.ContainsHalfWidth(OT))
            return GlyphLegality.StringConvert(OT, StringConversionType.FullWidth);

        return !full && GlyphLegality.ContainsFullWidth(OT) ? GlyphLegality.StringConvert(OT, StringConversionType.HalfWidth) : OT;
    }

    /// <summary>
    /// 根据语言与游戏版本对昵称进行必要的全/半角转换。
    /// - 对于世代 >= 8 或语言为空，不做任何修改（由键盘输入限制决定）。
    /// - 对于东亚语言会将半角转换为全角；对于非东亚语言会将全角转换为半角。
    /// </summary>
    /// <param name="nick">原始昵称字符串。</param>
    /// <param name="lang">目标语言（可为 <c>null</c>）。</param>
    /// <param name="game">目标游戏版本。</param>
    /// <returns>经过可能转换后的昵称字符串。</returns>
    public static string MutateNickname(string nick, LanguageID? lang, GameVersion game)
    {
        // Length checks are handled later in SetSpeciesLevel
        if (game.Generation >= 8 || lang == null)
            return nick;

        var full = lang is LanguageID.Japanese or LanguageID.Korean or LanguageID.ChineseS or LanguageID.ChineseT;
        return full switch
        {
            true when GlyphLegality.ContainsHalfWidth(nick) => GlyphLegality.StringConvert(nick, StringConversionType.FullWidth),
            false when GlyphLegality.ContainsFullWidth(nick) => GlyphLegality.StringConvert(nick, StringConversionType.HalfWidth),
            _ => nick,
        };
    }

    /// <summary>
    /// 根据物种编号与世代以及请求的能力类型返回应使用的能力（ability）编号。
    /// 会根据个人数据（personal info）和接口类型选择首选或隐藏能力。
    /// </summary>
    /// <param name="species">物种索引。</param>
    /// <param name="gen">世代编号（用于获取相应的游戏版本）。</param>
    /// <param name="ar">能力请求类型（如 First、Second、Hidden 等）。</param>
    /// <returns>返回对应的能力编号；在无效或不可用时返回 -1。</returns>
    /// <exception cref="Exception">当传入未知的 <paramref name="ar"/> 值时抛出异常。</exception>
    public static int GetRegenAbility(ushort species, byte gen, AbilityRequest ar)
    {
        var pi = GameData.GetPersonal(GetGameVersionFromGen(gen))[species];
        var abils_ct = pi.AbilityCount;
        return pi is not IPersonalAbility12 a ? -1 : ar switch
        {
            AbilityRequest.Any => -1,
            AbilityRequest.First => a.Ability1,
            AbilityRequest.Second => a.Ability2,
            AbilityRequest.NotHidden => a.Ability1,
            AbilityRequest.PossiblyHidden => a.Ability1,
            AbilityRequest.Hidden
                => abils_ct > 2 && pi is IPersonalAbility12H h ? h.AbilityH : -1,
            _ => throw new Exception($"Invalid AbilityRequest: {ar}"),
        };
    }

    /// <summary>
    /// 根据世代编号返回对应的 <see cref="GameVersion"/> 枚举值。
    /// 支持世代 1 到 9；对于无效的世代会抛出异常。
    /// </summary>
    /// <param name="gen">世代编号（1..9）。</param>
    /// <returns>对应的 <see cref="GameVersion"/>。</returns>
    /// <exception cref="Exception">当传入的 <paramref name="gen"/> 超出支持范围时抛出异常并包含无效世代的信息。</exception>
    public static GameVersion GetGameVersionFromGen(byte gen) => gen switch
    {
        1 => GameVersion.RB,
        2 => GameVersion.C,
        3 => GameVersion.E,
        4 => GameVersion.Pt,
        5 => GameVersion.B2W2,
        6 => GameVersion.ORAS,
        7 => GameVersion.USUM,
        8 => GameVersion.SWSH,
        9 => GameVersion.SV,
        _ => throw new Exception($"Invalid generation: {gen}"),
    };

    private static GameVersion GetConcreteVersionFromFormat(byte format)
    {
        var version = GetGameVersionFromGen(format);
        return version.IsValidSavedVersion() ? version : GameUtil.GameVersions.First(z => version.Contains(z));
    }
}
