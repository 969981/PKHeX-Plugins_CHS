using System;
using System.Collections.Generic;
using PKHeX.Core;

namespace AutoModPlugins.GUI;

/// <summary>Values in their native generation semantics, independent of modern IV/EV columns.</summary>
public sealed class GenerationSpecificStats
{
    public const int ColumnCount = 6;
    public string? DVs { get; init; }
    public string? StatExperience { get; init; }
    public string? Awakening { get; init; }
    public int? CombatPower { get; init; }
    public string? GanbaruRaw { get; init; }
    public string? EffortLevels { get; init; }

    internal static GenerationSpecificStats? FromPokemon(PKM pk)
    {
        if (pk is GBPKM gb)
            return new()
            {
                DVs = $"{gb.IV_HP}/{gb.IV_ATK}/{gb.IV_DEF}/{gb.IV_SPC}/{gb.IV_SPE}",
                StatExperience = $"{gb.EV_HP}/{gb.EV_ATK}/{gb.EV_DEF}/{gb.EV_SPC}/{gb.EV_SPE}",
            };
        if (pk is IAwakened av)
            return new()
            {
                Awakening = $"{av.AV_HP}/{av.AV_ATK}/{av.AV_DEF}/{av.AV_SPA}/{av.AV_SPD}/{av.AV_SPE}",
                CombatPower = pk is ICombatPower cp ? cp.Stat_CP : null,
            };
        if (pk is IGanbaru gv)
            return new()
            {
                GanbaruRaw = $"{gv.GV_HP}/{gv.GV_ATK}/{gv.GV_DEF}/{gv.GV_SPA}/{gv.GV_SPD}/{gv.GV_SPE}",
                EffortLevels = $"{Effort(gv.GV_HP, pk.IV_HP)}/{Effort(gv.GV_ATK, pk.IV_ATK)}/{Effort(gv.GV_DEF, pk.IV_DEF)}/{Effort(gv.GV_SPA, pk.IV_SPA)}/{Effort(gv.GV_SPD, pk.IV_SPD)}/{Effort(gv.GV_SPE, pk.IV_SPE)}",
            };
        return null;
    }

    private static int Effort(byte raw, int iv) => Math.Min(raw + GanbaruExtensions.GetBias(iv), GanbaruExtensions.TrueMax);

    internal static string[] GetColumnLabels(int language) => language switch
    {
        9 => ["DV (HP/ATK/DEF/SPC/SPE)", "能力经验 (HP/ATK/DEF/SPC/SPE)", "觉醒值 AV", "CP", "原始 GV", "奋斗等级"],
        10 => ["DV (HP/ATK/DEF/SPC/SPE)", "能力經驗 (HP/ATK/DEF/SPC/SPE)", "覺醒值 AV", "CP", "原始 GV", "奮鬥等級"],
        _ => ["DV (HP/ATK/DEF/SPC/SPE)", "Stat experience (HP/ATK/DEF/SPC/SPE)", "AV (HP/ATK/DEF/SPA/SPD/SPE)", "CP", "GV (raw)", "Effort levels"],
    };

    internal string[] GetColumnValues() => [DVs ?? "", StatExperience ?? "", Awakening ?? "",
        CombatPower?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "", GanbaruRaw ?? "", EffortLevels ?? ""];

    internal IEnumerable<string> GetDisplayLines(int language)
    {
        var labels = GetColumnLabels(language);
        var values = GetColumnValues();
        for (int i = 0; i < ColumnCount; i++)
            if (values[i].Length > 0)
                yield return $"{labels[i]}: {values[i]}";
    }
}
