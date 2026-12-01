using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// 表示从 PKM 或解析的战斗模板行集合中提取并保存的再生成（Regen）设置集合。
/// 包含额外设置（球、闪光等）、训练家信息、批量指令与各类过滤器（遭遇过滤器、版本过滤器、种子过滤器）。
/// </summary>
public sealed class RegenSet
{
    /// <summary>
    /// 默认的空再生成设置，使用当前最新世代初始化。
    /// </summary>
    public static readonly RegenSet Default = new([], Latest.Generation);

    /// <summary>
    /// 额外的再生设置（球、闪光、语言、特性请求等）。
    /// </summary>
    public RegenSetting Extra { get; }
    
    /// <summary>
    /// 解析得到的训练家信息（若存在）。
    /// </summary>
    public ITrainerInfo? Trainer { get; }
    
    /// <summary>
    /// 批量指令与过滤器集合（包含 Filters 与 Instructions）。
    /// </summary>
    public StringInstructionSet Batch { get; }
    
    /// <summary>
    /// 遭遇过滤器列表（用于限制遭遇/属性的过滤器）。
    /// </summary>
    public IReadOnlyList<StringInstruction> EncounterFilters { get; }
    
    /// <summary>
    /// 版本过滤器列表（用于按游戏版本限制）。
    /// </summary>
    public IReadOnlyList<StringInstruction> VersionFilters { get; }
    
    /// <summary>
    /// 种子过滤器列表（以字符串形式保存，通常为十六进制字符串）。
    /// </summary>
    public IReadOnlyList<string> SeedFilters { get; }
    
    /// <summary>
    /// 指示是否存在额外设置（由 Extra.SetRegenSettings 解析得到）。
    /// </summary>
    public readonly bool HasExtraSettings;
    
    /// <summary>
    /// 指示是否存在训练家相关设置（由 RegenUtil.GetTrainerInfo 解析得到）。
    /// </summary>
    public readonly bool HasTrainerSettings;
    
    /// <summary>
    /// 指示是否存在批量设置（Batch 中是否包含 Filters 或 Instructions）。
    /// </summary>
    public bool HasBatchSettings => Batch.Filters.Count != 0 || Batch.Instructions.Count != 0;

    /// <summary>
    /// 使用 PKM 对象构造 <see cref="RegenSet"/>，从 PKM 中提取额外设置、训练家、版本过滤器与批量指令。
    /// </summary>
    /// <param name="pk">源 <see cref="PKM"/> 实例。</param>
    public RegenSet(PKM pk) : this(pk, preserveMetData: true) { }

    internal RegenSet(PKM pk, bool preserveMetData, bool preserveNativeTrainerLanguage = false) : this([], pk.Format)
    {
        Extra.Ball = (Ball)pk.Ball;
        Extra.ShinyType = pk.ShinyXor == 0 ? Shiny.AlwaysSquare : pk.IsShiny ? Shiny.AlwaysStar : Shiny.Never;
        if (pk is IAlphaReadOnly { IsAlpha: true })
            Extra.Alpha = true;
        HasExtraSettings = true;
        var tr = new SimpleTrainerInfo(pk.Version) { OT = pk.OriginalTrainerName, TID16 = pk.TID16, SID16 = pk.SID16, Gender = pk.OriginalTrainerGender };
        // The historical constructor defaulted SimpleTrainerInfo.Language
        // to English even for a Japanese Gen3 original. Repair can explicitly
        // retain a valid native language, without changing ordinary generation.
        if (preserveNativeTrainerLanguage && pk is PK3 &&
            pk.Version is GameVersion.R or GameVersion.S or GameVersion.E or GameVersion.FR or GameVersion.LG &&
            !pk.IsEgg && !pk.FatefulEncounter &&
            pk.Language is (int)LanguageID.Japanese or (int)LanguageID.English or
                (int)LanguageID.French or (int)LanguageID.Italian or (int)LanguageID.German or (int)LanguageID.Spanish)
        {
            tr = tr with { Language = pk.Language };
            Extra.Language = (LanguageID)pk.Language;
        }
        Trainer = tr;
        HasTrainerSettings = true;
        _ = StringInstruction.TryParseFilter($"=Version={pk.Version}", out var verFilter);
        VersionFilters = [verFilter!];

        List<string> modified = [];
        if (HasAnyRibbonOrMark(pk))
        {
            var ribbons = RibbonInfo.GetRibbonInfo(pk);
            foreach (var rib in ribbons)
            {
                if (rib.HasRibbon)
                    modified.Add($".{rib.Name}=true");
            }
        }

        if (preserveMetData)
            modified.Add($".MetLocation={pk.MetLocation}");
        modified.Add($".MetDate={pk.MetDate:yyyyMMdd}");
        if (preserveMetData)
            modified.Add($".MetLevel={pk.MetLevel}");
        if (pk is IFormArgument { FormArgument: not 0 } fa)
            modified.Add($".FormArgument={fa.FormArgument}");
        if (pk.IsEgg)
            modified.Add(".IsEgg=True");
        if (modified.Count > 0)
            Batch = new StringInstructionSet(modified.ToArray().AsSpan());
    }

    private static bool HasAnyRibbonOrMark(PKM pk) =>
        pk is IRibbonSetRibbons { RibbonCount: > 0 } ||
        pk is IRibbonSetMarks { RibbonMarkCount: > 0 };

    /// <summary>
    /// 从解析得到的战斗模板行集合构造 <see cref="RegenSet"/>。
    /// 该构造函数会：
    /// - 从行中解析并应用 <see cref="RegenSetting"/>（Extra）；
    /// - 尝试解析训练家信息（Trainer）；
    /// - 解析并分类指令：批量指令、遭遇过滤器、版本过滤器与种子过滤器；
    /// - 解析后会将已消费的行从 <paramref name="lines"/> 中移除。
    /// </summary>
    /// <param name="lines">要解析的行集合（会在成功解析后移除对应项）。</param>
    /// <param name="format">目标格式/世代（用于训练家解析与某些默认值）。</param>
    /// <param name="shiny">用于初始化 Extra.ShinyType 的默认闪光设置（可选）。</param>
    public RegenSet(IList<BattleTemplateParseError> lines, byte format, Shiny shiny = Shiny.Never)
    {
        Extra = new RegenSetting { ShinyType = shiny };
        HasExtraSettings = Extra.SetRegenSettings(lines);
        HasTrainerSettings = RegenUtil.GetTrainerInfo(lines, format, out var tr);
        Trainer = tr;

        if (lines.Count == 0)
        {
            Batch = new StringInstructionSet(Array.Empty<string>());
            EncounterFilters = [];
            VersionFilters = [];
            SeedFilters = [];
            return;
        }

        List<StringInstruction> eFilter = [];
        List<StringInstruction> vFilter = [];
        List<StringInstruction> mods = [];
        List<string> sFilter = [];
        for (int i = 0; i < lines.Count;)
        {
            var line = lines[i];
            if (line.Type == BattleTemplateParseErrorType.LineLength && (line.Value is null || line.Value.Length == 0))
            {
                lines.RemoveAt(i);
                continue;
            }
            if (line.Type == BattleTemplateParseErrorType.TokenUnknown)
            {
                var sanitized = line.Value.Replace(">=", "≥").Replace("<=", "≤");
                if (StringInstruction.TryParseInstruction(sanitized, out var mod))
                {
                    mods.Add(mod);
                    lines.RemoveAt(i);
                    continue;
                }

                if (RegenUtil.IsEncounterFilter(sanitized, out var e))
                {
                    eFilter.Add(e);
                    lines.RemoveAt(i);
                    continue;
                }
                if (RegenUtil.IsVersionFilter(sanitized, out var v))
                {
                    vFilter.Add(v);
                    lines.RemoveAt(i);
                    continue;
                }
                if (RegenUtil.IsSeedFilter(sanitized, out var s))
                {
                    sFilter.Add(s);
                    lines.RemoveAt(i);
                    continue;
                }
            }
            i++;
        }
        Batch = new([], mods);
        EncounterFilters = eFilter;
        VersionFilters = vFilter;
        SeedFilters = sFilter;
    }

    /// <summary>
    /// 生成当前 <see cref="RegenSet"/> 的多行文本摘要，包含 Extra、Trainer、Batch、EncounterFilters、VersionFilters 与 SeedFilters（若存在）。
    /// </summary>
    /// <returns>描述各项设置的多行字符串摘要（可能包含空行）；若没有任何设置则返回空字符串。</returns>
    public string GetSummary()
    {
        var sb = new StringBuilder();
        if (HasExtraSettings)
            sb.AppendLine(RegenUtil.GetSummary(Extra));

        if (HasTrainerSettings && Trainer != null)
            sb.Append(RegenUtil.GetSummary(Trainer));

        if (HasBatchSettings)
            sb.AppendLine(RegenUtil.GetSummary(Batch));

        if (EncounterFilters.Any())
            sb.AppendLine(RegenUtil.GetSummary(EncounterFilters));

        if (VersionFilters.Any())
            sb.AppendLine(RegenUtil.GetSummary(VersionFilters));

        if (SeedFilters.Any())
            sb.AppendLine(SeedFilters[0]);

        return sb.ToString();
    }

    /// <summary>
    /// 检查批量指令中是否存在以指定名称前缀与指定值前缀开始的指令。
    /// </summary>
    /// <param name="name">指令属性名的前缀。</param>
    /// <param name="value">指令属性值的前缀。</param>
    /// <returns>若存在匹配的指令则返回 true，否则返回 false。</returns>
    public bool AnyInstructionStartsWith(string name, string value)
    {
        foreach (var z in Batch.Instructions)
        {
            if (!z.PropertyName.StartsWith(name))
                continue;
            if (!z.PropertyValue.StartsWith(value))
                continue;
            return true;
        }
        return false;
    }

    /// <summary>
    /// 在批量指令中查找与给定键完全匹配的指令并返回其值。
    /// </summary>
    /// <param name="key">要查找的属性名（以 <see cref="ReadOnlySpan{char}"/> 形式传入以避免额外分配）。</param>
    /// <param name="value">如果找到则输出对应的属性值（非空）；否则为 null。</param>
    /// <returns>若找到对应指令则返回 true 并通过 <paramref name="value"/> 返回其值；否则返回 false。</returns>
    public bool TryGetBatchValue(ReadOnlySpan<char> key, [NotNullWhen(true)] out string? value)
    {
        foreach (var instruction in Batch.Instructions)
        {
            if (!key.SequenceEqual(instruction.PropertyName))
                continue;

            value = instruction.PropertyValue;
            return true;
        }
        value = null;
        return false;
    }
}
