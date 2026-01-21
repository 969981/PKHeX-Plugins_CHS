using System;
using System.Collections.Generic;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// 表示单个再生（Regen）设置的容器，包含球、闪光设置、语言、特性请求、阿尔法/蛋标志等。
/// 提供从解析行集合中导入设置并生成摘要字符串的功能。
/// </summary>
public sealed class RegenSetting
{
    public Ball Ball { get; set; }
    public Shiny ShinyType { get; set; } = Shiny.Never;
    public LanguageID? Language { get; set; }
    public AbilityRequest Ability { get; set; } = AbilityRequest.Any;
    public bool Alpha { get; set; }
    public bool Egg { get; set; }
    public bool IsShiny => ShinyType != Shiny.Never;

    /// <summary>
    /// 从给定解析行集合中读取并应用再生设置。
    /// 该方法会遍历 <paramref name="lines"/>，尝试将形如 "Key: Value" 的行导入为设置并在成功导入后将该行从集合中移除。
    /// </summary>
    /// <param name="lines">要解析并可能移除的行集合，每行为 <see cref="BattleTemplateParseError"/>。</param>
    /// <returns>如果有至少一项设置被成功导入且相应行被移除则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
    public bool SetRegenSettings(IList<BattleTemplateParseError> lines)
    {
        bool any = false;

        for (int i = 0; i < lines.Count;)
        {
            if (RegenUtil.TrySplit(lines[i].Value, out var split))
            {
                var key = split.Key;
                var value = split.Value;
                bool imported = IngestSetting(key, value);
                if (imported)
                {
                    lines.RemoveAt(i);
                    any = true;
                    continue;
                }
            }
            i++; // ignore line
        }
        return any;
    }

    /// <summary>
    /// 将单个键值对导入到当前设置中。
    /// 支持的键名与行为：
    /// - "Ball"：使用 <see cref="Aesthetics.GetBallFromString(ReadOnlySpan{char})"/> 解析，若解析为 <see cref="Ball.Strange"/> 则视为失败。
    /// - "Shiny"：使用 <see cref="Aesthetics.GetShinyType(ReadOnlySpan{char})"/> 解析。
    /// - "Language"：使用 <see cref="Aesthetics.GetLanguageId(ReadOnlySpan{char})"/> 解析。
    /// - "Ability"：尝试 Enum 解析为 <see cref="AbilityRequest"/>，失败则设为 <see cref="AbilityRequest.Any"/>。
    /// - "Alpha"、"Egg"：当值为 "Yes" 时设置为 true。
    /// </summary>
    /// <param name="key">设置键（如 "Ball"、"Shiny" 等）。</param>
    /// <param name="value">设置值的字符切片。</param>
    /// <returns>如果识别并成功应用该设置则返回 <c>true</c>，否则返回 <c>false</c>（表示该键未被识别或值无效）。</returns>
    private bool IngestSetting(ReadOnlySpan<char> key, ReadOnlySpan<char> value)
    {
        switch (key)
        {
            case nameof(Ball):
                var ball = Aesthetics.GetBallFromString(value);
                if (ball == Ball.Strange)
                    return false;
                Ball = ball;
                return true;
            case nameof(Shiny):
                ShinyType = Aesthetics.GetShinyType(value);
                return true;
            case nameof(Language):
                Language = Aesthetics.GetLanguageId(value);
                return true;
            case nameof(Ability):
                Ability = Enum.TryParse(value, out AbilityRequest ar) ? ar : AbilityRequest.Any;
                return true;
            case nameof(Alpha):
                Alpha = value is "Yes";
                return true;
            case nameof(Egg):
                Egg = value is "Yes";
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// 生成描述当前再生设置的多行摘要字符串。
    /// 包含球、闪光类型、语言与特性等非默认项；若无设置则返回空字符串。
    /// </summary>
    /// <returns>多行摘要，行间以环境换行符分隔。</returns>
    public string GetSummary()
    {
        var result = new List<string>();
        if (Ball != Ball.None)
            result.Add($"Ball: {Ball} Ball");

        if (ShinyType == Shiny.AlwaysStar)
            result.Add("Shiny: Star");
        else if (ShinyType == Shiny.AlwaysSquare)
            result.Add("Shiny: Square");
        else if (ShinyType == Shiny.Always)
            result.Add("Shiny: Yes");

        if (Language != null)
            result.Add($"Language: {Language}");

        if (Ability != AbilityRequest.Any)
            result.Add($"Ability: {Ability}");

        if (Alpha)
            result.Add("Alpha: Yes");

        if (Egg)
            result.Add("Egg: Yes");

        return string.Join(Environment.NewLine, result);
    }
}
