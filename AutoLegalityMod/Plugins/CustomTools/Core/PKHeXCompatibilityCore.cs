using PKHeX.Core;

namespace AutoModPlugins;

// Centralize pinned-Core format and version semantics; legacy callers use wrappers.
internal static class PKHeXCompatibilityCore
{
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

    internal static bool SupportsBlockSnapshotRollback(SaveFile save)
        => save is SAV8SWSH or SAV8LA or SAV9SV or SAV9ZA;
}
