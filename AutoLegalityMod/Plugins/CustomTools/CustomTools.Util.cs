using System;
using System.Reflection;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    // ===================================================================
    // Display / i18n Helpers (显示/国际化辅助)
    // ===================================================================

    /// <summary>
    /// Gets the version pair information string for display.
    /// 获取版本对信息字符串用于显示。
    /// </summary>
    internal static string GetVersionPairInfo(GameVersion version)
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
    internal static string GetLanguageName(int language)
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

    // ===================================================================
    // Version / Generation Helpers (版本/世代辅助)
    // ===================================================================

    /// <summary>
    /// Checks if the Pokémon's version belongs to the same version pair as the save.
    /// 检查宝可梦版本是否与存档属于同一版本对。
    /// </summary>
    internal static bool IsSameVersionPair(PKM pk, SaveFile sav)
    {
        return IsSameVersionPair(pk.Version, sav.Version);
    }

    /// <summary>
    /// Checks if two GameVersion values belong to the same version pair.
    /// 检查两个版本值是否属于同一版本对。
    /// </summary>
    internal static bool IsSameVersionPair(GameVersion v1, GameVersion v2)
    {
        if (v1 is not (GameVersion.Any or GameVersion.Invalid) && v1 == v2) return true;
        if ((v1 is GameVersion.RD or GameVersion.GN or GameVersion.BU or GameVersion.RB) && (v2 is GameVersion.RD or GameVersion.GN or GameVersion.BU or GameVersion.RB)) return true;
        if ((v1 is GameVersion.GD or GameVersion.SI or GameVersion.GS) && (v2 is GameVersion.GD or GameVersion.SI or GameVersion.GS)) return true;
        if ((v1 is GameVersion.D or GameVersion.P or GameVersion.DP) && (v2 is GameVersion.D or GameVersion.P or GameVersion.DP)) return true;
        if ((v1 is GameVersion.HG or GameVersion.SS or GameVersion.HGSS) && (v2 is GameVersion.HG or GameVersion.SS or GameVersion.HGSS)) return true;
        if ((v1 is GameVersion.B or GameVersion.W or GameVersion.BW) && (v2 is GameVersion.B or GameVersion.W or GameVersion.BW)) return true;
        if ((v1 is GameVersion.B2 or GameVersion.W2 or GameVersion.B2W2) && (v2 is GameVersion.B2 or GameVersion.W2 or GameVersion.B2W2)) return true;
        if ((v1 is GameVersion.X or GameVersion.Y or GameVersion.XY) && (v2 is GameVersion.X or GameVersion.Y or GameVersion.XY)) return true;
        if ((v1 is GameVersion.OR or GameVersion.AS or GameVersion.ORAS) && (v2 is GameVersion.OR or GameVersion.AS or GameVersion.ORAS)) return true;
        if ((v1 is GameVersion.SN or GameVersion.MN or GameVersion.SM) && (v2 is GameVersion.SN or GameVersion.MN or GameVersion.SM)) return true;
        if ((v1 is GameVersion.US or GameVersion.UM or GameVersion.USUM) && (v2 is GameVersion.US or GameVersion.UM or GameVersion.USUM)) return true;
        if ((v1 is GameVersion.R or GameVersion.S or GameVersion.RS) && (v2 is GameVersion.R or GameVersion.S or GameVersion.RS)) return true;
        if ((v1 is GameVersion.FR or GameVersion.LG or GameVersion.FRLG) && (v2 is GameVersion.FR or GameVersion.LG or GameVersion.FRLG)) return true;
        if (v1 == GameVersion.E && v2 == GameVersion.E) return true;
        if ((v1 is GameVersion.SW or GameVersion.SH) && (v2 is GameVersion.SW or GameVersion.SH)) return true;
        if ((v1 is GameVersion.BD or GameVersion.SP) && (v2 is GameVersion.BD or GameVersion.SP)) return true;
        if (v1 == GameVersion.PLA && v2 == GameVersion.PLA) return true;
        if ((v1 is GameVersion.GP or GameVersion.GE) && (v2 is GameVersion.GP or GameVersion.GE)) return true;
        if ((v1 is GameVersion.SL or GameVersion.VL) && (v2 is GameVersion.SL or GameVersion.VL)) return true;
        if (v1 == GameVersion.ZA && v2 == GameVersion.ZA) return true;

        return false;
    }

    /// <summary>
    /// Returns true if the save is a pre-Switch generation (Gen 1–7 except LGPE).
    /// 判断存档是否为Switch前世代（Gen 1-7，LGPE除外）。
    /// </summary>
    internal static bool IsPreSwitchGeneration(SaveFile sav)
    {
        return sav.Generation < 7 || (sav.Generation == 7 && sav.Version is not (GameVersion.GP or GameVersion.GE));
    }

    /// <summary>
    /// Gets the PKM file extension for a save's generation.
    /// 获取存档对应世代的宝可梦文件扩展名。
    /// </summary>
    internal static string GetFileExtensionForGeneration(SaveFile sav)
    {
        return sav.Generation switch
        {
            1 => "pk1",
            2 => "pk2",
            3 => "pk3",
            4 => "pk4",
            5 => "pk5",
            6 => "pk6",
            7 => sav.Version switch
            {
                GameVersion.GP or GameVersion.GE or GameVersion.GO => "pb7",
                _ => "pk7"
            },
            8 => sav.Version switch
            {
                GameVersion.PLA => "pa8",
                GameVersion.BD or GameVersion.SP => "pb8",
                _ => "pk8"
            },
            9 => sav.Version switch
            {
                GameVersion.ZA => "pa9",
                _ => "pk9"
            },
            _ => string.Empty
        };
    }

    // ===================================================================
    // HOME Tracker Helpers (HOME追踪码辅助)
    // ===================================================================

    /// <summary>
    /// Checks if a Pokémon's HOME tracker can be safely cleared (same version pair + not HOME special distribution).
    /// 判断一个宝可梦的HOME追踪码是否可以安全清除。
    /// </summary>
    internal static bool CanClearHomeTracker(PKM pk, SaveFile sav)
    {
        if (!IsSameVersionPair(pk, sav))
            return false;

        if (IsHomeSpecialDistribution(pk))
            return false;

        return true;
    }

    /// <summary>
    /// Gets tracker processing strategy for OT replacement.
    /// 获取自ID替换时的追踪码处理策略。
    /// </summary>
    /// <remarks>
    /// false = keep original tracker, true = clear tracker before legality check.
    /// false = 保留追踪码，true = 合法性判定前先清除追踪码。
    /// </remarks>
    internal static bool[] GetTrackerProcessingModes(PKM pk, SaveFile sav)
    {
        if (pk is not IHomeTrack ht || !ht.HasTracker)
            return [false];

        return CanClearHomeTracker(pk, sav)
            ? [false, true]
            : [false];
    }

    /// <summary>
    /// Checks if a Pokémon is a HOME-exclusive special distribution.
    /// 检查宝可梦是否为HOME独占特殊配信。
    /// </summary>
    internal static bool IsHomeSpecialDistribution(PKM pk)
    {
        if (pk is not IHomeTrack ht || !ht.HasTracker)
            return false;

        if (pk.Species == (int)Species.Magearna && pk.MetLocation == 30018)
        {
            if (pk.Version is GameVersion.SW or GameVersion.SH)
                return false;
            return true;
        }

        if ((pk.Species == (int)Species.Meloetta && pk.IsShiny) || pk.MetLocation == 40078) return true;
        if ((pk.Species == (int)Species.Keldeo && pk.IsShiny) || pk.MetLocation == 40086) return true;
        if ((pk.Species == (int)Species.Manaphy && pk.IsShiny) || pk.MetLocation == 40086) return true;
        if ((pk.Species == (int)Species.Enamorus && pk.IsShiny) || pk.MetLocation == 40086) return true;

        return false;
    }

    // ===================================================================
    // Trainer Matching Helpers (训练家匹配辅助)
    // ===================================================================

    /// <summary>
    /// Checks if a PKM's trainer info matches the save's trainer.
    /// 检查宝可梦的训练家信息是否匹配存档的训练家。
    /// </summary>
    internal static bool IsMatchingSaveTrainer(PKM pk, SaveFile sav)
    {
        return pk.OriginalTrainerName == sav.OT &&
               pk.TID16 == sav.TID16 &&
               pk.SID16 == sav.SID16 &&
               pk.OriginalTrainerGender == sav.Gender;
    }

    // ===================================================================
    // Trainer Info Operations (训练家信息操作)
    // ===================================================================

    /// <summary>
    /// Applies trainer data to a PKM.
    /// 将训练家数据应用到宝可梦。
    /// </summary>
    internal static void ApplyTrainerInfo(PKM pk, TrainerData trainerData)
    {
        pk.OriginalTrainerName = trainerData.OT;
        pk.TID16 = trainerData.TID16;
        pk.SID16 = trainerData.SID16;
        pk.OriginalTrainerGender = (byte)trainerData.Gender;

        ClearOTTrash(pk, trainerData.OT);
    }

    /// <summary>
    /// Clears handler (HT) name and gender via reflection.
    /// 通过反射清除处理训练家名称和性别。
    /// </summary>
    internal static void ClearHandlerInfo(PKM pk)
    {
        if (pk is not IHandlerUpdate)
            return;

        SetPropertyValue(pk, "HandlerName", string.Empty);
        SetPropertyValue(pk, "HandlerGender", 0);
    }

    /// <summary>
    /// Property names used by HT (Handler Trainer) memory system.
    /// 处理训练家记忆系统涉及的属性名。
    /// </summary>
    private static readonly string[] HandlerMemoryProperties =
    [
        // Newer PKHeX naming convention
        "HandlerMemory", "HandlerMemoryIntensity", "HandlerMemoryFeeling",
        "HandlerMemoryVariable", "HandlerFriendship", "HandlerAffection", "HandlerLanguage",
        // Legacy PKHeX naming convention (HT_ prefix)
        "HT_Memory", "HT_Intensity", "HT_Feeling",
        "HT_TextVar", "HT_Friendship", "HT_Affection", "HT_Language"
    ];

    /// <summary>
    /// Resets all handler memory properties to zero via reflection.
    /// 通过反射将所有处理训练家记忆属性重置为零。
    /// </summary>
    internal static void ResetHandlerMemories(PKM pk)
    {
        foreach (var name in HandlerMemoryProperties)
            SetPropertyValue(pk, name, 0);
    }

    // ===================================================================
    // Reflection Helpers (反射辅助)
    // ===================================================================

    /// <summary>
    /// Safely sets a property value via reflection.
    /// 通过反射安全地设置属性值。
    /// </summary>
    internal static void SetPropertyValue(object obj, string? propName, object value)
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
    internal static object? GetPropertyValue(object obj, string? propName)
    {
        if (propName == null) return null;
        var prop = obj.GetType().GetProperty(propName);
        if (prop == null || !prop.CanRead) return null;
        try { return prop.GetValue(obj); }
        catch { return null; }
    }

    // ===================================================================
    // Trash Byte Operations (垃圾字节操作)
    // ===================================================================

    /// <summary>
    /// Clears OT trash bytes and writes the given name.
    /// 清除OT垃圾数据并写入指定名称。
    /// </summary>
    internal static void ClearOTTrash(PKM pk, string otName)
    {
        Span<byte> trash = pk.OriginalTrainerTrash;

        if (pk is PK3 pk3)
        {
            // GBA OT data uses the one-byte Gen3 character table, not UTF-16.
            // Japanese PK3 data has a zero-filled final byte after the FF-prefill region.
            trash.Clear();
            var prefillLength = pk3.Japanese ? Math.Min(6, trash.Length) : trash.Length;
            trash[..prefillLength].Fill(StringConverter3.TerminatorByte);
            pk3.OriginalTrainerName = otName;
            return;
        }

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

    /// <summary>
    /// Clears HT trash bytes and writes the given name.
    /// 清除HT垃圾数据并写入指定名称。
    /// </summary>
    internal static void ClearHTTrash(PKM pk, string htName)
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

    // ===================================================================
    // Data Classes (数据类)
    // ===================================================================

    /// <summary>
    /// Trainer data for OT replacement operations.
    /// 用于自ID替换操作的训练家数据。
    /// </summary>
    internal class TrainerData
    {
        public string OT { get; set; } = string.Empty;
        public ushort TID16 { get; set; }
        public ushort SID16 { get; set; }
        public int Gender { get; set; }
        public int Language { get; set; }
    }

    /// <summary>
    /// Result of trainer data retrieval, optionally with warnings.
    /// 训练家数据获取结果，可能携带警告信息。
    /// </summary>
    internal class TrainerDataResult
    {
        public TrainerData? Data { get; set; }
        public string SourceVersion { get; set; } = string.Empty;
        public string? Warning { get; set; }
    }
}
