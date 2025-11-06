using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// 提供全角/半角字符检测与转换的静态工具类，支持日文片假名、英数字以及常见标点的全半角互转。
/// </summary>
public static class GlyphLegality
{
    private static readonly Dictionary<char, char> CharDictionary = [];

    /// <summary>
    /// 静态构造函数：初始化 <see cref="CharDictionary"/> 的映射数据。
    /// </summary>
    static GlyphLegality()
    {
        const string full = "アイウエオカキクケコサシスセソタチツテトナニヌネノハヒフヘホマミムメモヤユヨラリルレロワヲンッァィゥェォャュョ゙゚ー０１２３４５６７８９ＡＢＣＤＥＦＧＨＩＪＫＬＭＮＯＰＱＲＳＴＵＶＷＸＹＺａｂｃｄｅｆｇｈｉｊｋｌｍｎｏｐｑｒｓｔｕｖｗｘｙｚ～！＠＃＄％＾＆＊（）＿＋－＝｛｝［］｜＼：；＂＇＜＞，．？／";
        const string half = "ｱｲｳｴｵｶｷｸｹｺｻｼｽｾｿﾀﾁﾂﾃﾄﾅﾆﾇﾈﾉﾊﾋﾌﾍﾎﾏﾐﾑﾒﾓﾔﾕﾖﾗﾘﾙﾚﾛﾜｦﾝｯｧｨｩｪｫｬｭｮﾞﾟｰ0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz~!@#$%^&*()_+-={}[]|\\:;\"'<>,.?/";
        for (int i = 0; i < full.Length; i++)
            CharDictionary.Add(half[i], full[i]);
    }

    /// <summary>
    /// 判断给定字符切片中是否包含任意全角字符（根据映射表中出现的值判断）。
    /// </summary>
    /// <param name="val">要检测的字符切片。</param>
    /// <returns>若包含至少一个全角字符则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
    public static bool ContainsFullWidth(ReadOnlySpan<char> val)
    {
        foreach (var c in val)
        {
            if (CharDictionary.ContainsValue(c))
                return true;
        }
        return false;
    }

    /// <summary>
    /// 判断给定字符切片中是否包含任意半角字符（根据映射表中的键判断）。
    /// </summary>
    /// <param name="val">要检测的字符切片。</param>
    /// <returns>若包含至少一个半角字符则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
    public static bool ContainsHalfWidth(ReadOnlySpan<char> val)
    {
        foreach (var c in val)
        {
            if (CharDictionary.ContainsKey(c))
                return true;
        }
        return false;
    }

    /// <summary>
    /// 将字符串按指定转换类型进行全/半角转换。
    /// </summary>
    /// <param name="val">待转换的字符串。</param>
    /// <param name="type">转换类型：<see cref="StringConversionType.HalfWidth"/> 或 <see cref="StringConversionType.FullWidth"/>。</param>
    /// <returns>返回转换后的字符串；若类型为未知则返回原始字符串。</returns>
    public static string StringConvert(string val, StringConversionType type) => type switch
    {
        // 使用标准化将全角字符规范化为半角（兼容组合字符）
        StringConversionType.HalfWidth => val.Normalize(NormalizationForm.FormKC),
        // 将半角字符映射为全角，未在映射表中的字符保持原样
        StringConversionType.FullWidth => string.Concat(val.Select(c => CharDictionary.GetValueOrDefault(c, c))),
        _ => val,
    };
}

/// <summary>
/// 指示字符串转换的目标类型：半角或全角。
/// </summary>
public enum StringConversionType
{
    /// <summary>转换为半角（NormalizationForm.FormKC）。</summary>
    HalfWidth,
    /// <summary>转换为全角（根据 <see cref="GlyphLegality"/> 的映射表）。</summary>
    FullWidth,
}