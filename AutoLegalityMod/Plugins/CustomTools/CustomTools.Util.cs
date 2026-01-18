using System;
using System.Reflection;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    /// <summary>
    /// Gets the version pair information string for display.
    /// 获取版本对信息字符串用于显示。
    /// </summary>
    private static string GetVersionPairInfo(GameVersion version)
    {
        return version switch
        {
            GameVersion.SW => "剑（剑盾版本对）",
            GameVersion.SH => "盾（剑盾版本对）",
            GameVersion.BD => "晶灿钻石（BDSP版本对）",
            GameVersion.SP => "明亮珍珠（BDSP版本对）",
            GameVersion.PLA => "传说 阿尔宙斯（单版本）",
            GameVersion.GP => "Let's Go 皮卡丘（LGPE版本对）",
            GameVersion.GE => "Let's Go 伊布（LGPE版本对）",
            GameVersion.SL => "朱（朱紫版本对）",
            GameVersion.VL => "紫（朱紫版本对）",
            GameVersion.ZA => "传说 Z-A（单版本）",
            _ => version.ToString()
        };
    }

    /// <summary>
    /// Gets the language name from the ID.
    /// 获取语言ID对应的名称。
    /// </summary>
    private static string GetLanguageName(int language)
    {
        return language switch
        {
            1 => "日文",
            2 => "英文",
            3 => "法文",
            4 => "意大利文",
            5 => "德文",
            7 => "西班牙文",
            8 => "韩文",
            9 => "简体中文",
            10 => "繁体中文",
            _ => "未知"
        };
    }

    /// <summary>
    /// Safely sets a property value via reflection.
    /// 通过反射安全地设置属性值。
    /// </summary>
    private static void SetPropertyValue(object obj, string? propName, object value)
    {
        if (propName == null) return;
        var prop = obj.GetType().GetProperty(propName);
        if (prop == null || !prop.CanWrite) return;
        try
        {
            var type = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
            var convertedValue = Convert.ChangeType(value, type);
            prop.SetValue(obj, convertedValue);
        }
        catch { /* ignore */ }
    }

    /// <summary>
    /// Safely gets a property value via reflection.
    /// 通过反射安全地获取属性值。
    /// </summary>
    private static object? GetPropertyValue(object obj, string? propName)
    {
        if (propName == null) return null;
        var prop = obj.GetType().GetProperty(propName);
        if (prop == null || !prop.CanRead) return null;
        try { return prop.GetValue(obj); }
        catch { return null; }
    }

    /// <summary>
    /// Clears OT trash bytes.
    /// 清除OT垃圾数据。
    /// </summary>
    private static void ClearOTTrash(PKM pk, string otName)
    {
        Span<byte> trash = pk.OriginalTrainerTrash;
        trash.Clear();

        int maxLength = trash.Length / 2;
        int actualLength = Math.Min(otName.Length, maxLength);

        for (int i = 0; i < actualLength; i++)
        {
            char value = otName[i];
            trash[i * 2] = (byte)value;
            trash[(i * 2) + 1] = (byte)(value >> 8);
        }

        if (actualLength < maxLength)
        {
            trash[actualLength * 2] = 0x00;
            trash[(actualLength * 2) + 1] = 0x00;
        }
    }

    private static void ClearHTTrash(PKM pk, string htName)
    {
        var t = pk.GetType();
        var propTrash = t.GetProperty("HandlerTrash") ?? t.GetProperty("HT_Trash");

        if (propTrash == null || !propTrash.CanWrite)
            return;

        var trash = propTrash.GetValue(pk) as byte[];
        if (trash == null)
            return;

        Array.Clear(trash, 0, trash.Length);

        int maxLength = trash.Length / 2;
        int actualLength = Math.Min(htName.Length, maxLength);

        for (int i = 0; i < actualLength; i++)
        {
            char value = htName[i];
            trash[i * 2] = (byte)value;
            trash[(i * 2) + 1] = (byte)(value >> 8);
        }

        if (actualLength < maxLength)
        {
            trash[actualLength * 2] = 0x00;
            trash[(actualLength * 2) + 1] = 0x00;
        }

        propTrash.SetValue(pk, trash);
    }
}
