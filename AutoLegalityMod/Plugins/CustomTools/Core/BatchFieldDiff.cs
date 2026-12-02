using System;
using System.Collections.Generic;
using System.Linq;
using PKHeX.Core;

namespace AutoModPlugins;

internal static class BatchFieldDiff
{
    internal static IReadOnlyList<string> Describe(PKM before, PKM after)
    {
        var result = new List<string>();
        if (after.Species == 0 && before.Species != 0)
            return [$"清空槽位：#{before.Species} {before.Nickname} → 空位"];
        void Add<T>(string field, T a, T b)
        {
            if (!EqualityComparer<T>.Default.Equals(a, b))
                result.Add($"{field}: {a} → {b}");
        }
        Add("物种", before.Species, after.Species);
        Add("形态", before.Form, after.Form);
        Add("昵称", before.Nickname, after.Nickname);
        Add("等级", before.CurrentLevel, after.CurrentLevel);
        Add("性别", before.Gender, after.Gender);
        Add("闪光", before.IsShiny, after.IsShiny);
        Add("蛋", before.IsEgg, after.IsEgg);
        Add("性格", before.Nature, after.Nature);
        Add("实际性格修正", before.StatAlignment, after.StatAlignment);
        Add("特性", before.Ability, after.Ability);
        Add("特性槽", before.AbilityNumber, after.AbilityNumber);
        Add("PID", before.PID.ToString("X8"), after.PID.ToString("X8"));
        Add("EC", before.EncryptionConstant.ToString("X8"), after.EncryptionConstant.ToString("X8"));
        Add("OT", before.OriginalTrainerName, after.OriginalTrainerName);
        Add("TID16", before.TID16, after.TID16);
        Add("SID16", before.SID16, after.SID16);
        Add("HT", before.HandlingTrainerName, after.HandlingTrainerName);
        Add("语言", before.Language, after.Language);
        Add("球种", before.Ball, after.Ball);
        Add("道具", before.HeldItem, after.HeldItem);
        Add("来源版本", before.Version, after.Version);
        Add("遭遇等级", before.MetLevel, after.MetLevel);
        Add("遭遇地点", before.MetLocation, after.MetLocation);
        Add("蛋地点", before.EggLocation, after.EggLocation);
        Add("遭遇日期", before.MetDate, after.MetDate);
        Add("蛋日期", before.EggMetDate, after.EggMetDate);
        Add("IV", IV(before), IV(after));
        Add("EV", EV(before), EV(after));
        Add("技能", Moves(before), Moves(after));
        Add("重学技能", string.Join("/", before.RelearnMoves), string.Join("/", after.RelearnMoves));
        Add("技能PP", $"{before.Move1_PP}/{before.Move2_PP}/{before.Move3_PP}/{before.Move4_PP}", $"{after.Move1_PP}/{after.Move2_PP}/{after.Move3_PP}/{after.Move4_PP}");
        Add("PP提升", $"{before.Move1_PPUps}/{before.Move2_PPUps}/{before.Move3_PPUps}/{before.Move4_PPUps}", $"{after.Move1_PPUps}/{after.Move2_PPUps}/{after.Move3_PPUps}/{after.Move4_PPUps}");
        if (before is IHomeTrack a && after is IHomeTrack b)
            Add("HOME Tracker", a.Tracker.ToString("X16"), b.Tracker.ToString("X16"));
        var x = before.Data;
        var y = after.Data;
        int bytes = Math.Abs(x.Length - y.Length);
        for (int i = 0; i < Math.Min(x.Length, y.Length); i++)
            if (x[i] != y[i]) bytes++;
        if (bytes != 0)
            result.Add($"原始数据差异：{bytes} 字节（含校验和及未单列字段）");
        return result;
    }

    private static string IV(PKM p) => $"{p.IV_HP}/{p.IV_ATK}/{p.IV_DEF}/{p.IV_SPA}/{p.IV_SPD}/{p.IV_SPE}";
    private static string EV(PKM p) => $"{p.EV_HP}/{p.EV_ATK}/{p.EV_DEF}/{p.EV_SPA}/{p.EV_SPD}/{p.EV_SPE}";
    private static string Moves(PKM p) => $"{p.Move1}/{p.Move2}/{p.Move3}/{p.Move4}";
}
