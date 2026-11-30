using System;
using System.Collections.Generic;
using PKHeX.Core;

namespace AutoModPlugins.GUI;

/// <summary>Values in their native generation semantics, independent of modern IV/EV columns.</summary>
public sealed record GenerationSpecificStats
{
    public const int ColumnCount = 14;
    public string? DVs { get; init; }
    public string? StatExperience { get; init; }
    public string? Awakening { get; init; }
    public int? CombatPower { get; init; }
    public string? GanbaruRaw { get; init; }
    public string? EffortLevels { get; init; }

    public string? HiddenPowerType { get; init; }
    public int? HiddenPowerDamage { get; init; }
    public string? HyperTraining { get; init; }
    public string? EffectiveIVs { get; init; }
    public int? ObedienceLevel { get; init; }
    public int? PlusMoveCount { get; init; }
    public string? StoredAbility { get; init; }
    public string? CurrentPlusMoves { get; init; }

    internal static GenerationSpecificStats? FromPokemon(PKM pk, string[]? typeNames = null, string[]? moveNames = null)
    {
        var stats = CollectNative(pk);
        if (pk is PA9 za)
        {
            var permit = (IPermitPlus)za.PersonalInfo;
            var indexes = permit.PlusMoveIndexes;
            int count = 0;
            int used = Math.Min(permit.PlusCountUsed, indexes.Length);
            for (int i = 0; i < used; i++)
                if (za.GetMovePlusFlag(i)) count++;
            List<string> currentPlus = [];
            foreach (ushort move in new ushort[] { za.Move1, za.Move2, za.Move3, za.Move4 })
            {
                if (move == 0) continue;
                int index = indexes.IndexOf(move);
                if (index < 0 || index >= used || !za.GetMovePlusFlag(index)) continue;
                string name = moveNames != null && move < moveNames.Length ? moveNames[move] : ((Move)move).ToString();
                if (!currentPlus.Contains(name)) currentPlus.Add(name);
            }
            stats = (stats ?? new()) with
            {
                ObedienceLevel = za.ObedienceLevel,
                PlusMoveCount = count,
                StoredAbility = $"{za.Ability} / {za.AbilityNumber}",
                CurrentPlusMoves = currentPlus.Count == 0 ? null : string.Join(" / ", currentPlus),
            };
        }
        // Classic IV/DV-derived Hidden Power, not the different PLA move mechanic.
        if (pk.Format is >= 2 and <= 7 && pk is not PB7 &&
            HiddenPower.TryGetTypeIndex(pk.HPType, out byte type))
        {
            stats = (stats ?? new()) with
            {
                HiddenPowerType = typeNames != null && type < typeNames.Length ? typeNames[type] : ((MoveType)type).ToString(),
                HiddenPowerDamage = pk.HPPower,
            };
        }
        // Only report active hyper-training mechanics; do not relabel the raw IVs.
        if (pk is (PK7 or PB7 or PK8 or PB8 or PK9 or PA9) && pk is IHyperTrain ht && ht.HyperTrainFlags != 0)
        {
            List<string> trained = [];
            if (ht.HT_HP) trained.Add("HP");
            if (ht.HT_ATK) trained.Add("ATK");
            if (ht.HT_DEF) trained.Add("DEF");
            if (ht.HT_SPA) trained.Add("SPA");
            if (ht.HT_SPD) trained.Add("SPD");
            if (ht.HT_SPE) trained.Add("SPE");
            stats = (stats ?? new()) with
            {
                HyperTraining = string.Join("/", trained),
                EffectiveIVs = $"{Effective(pk.IV_HP, ht.HT_HP)}/{Effective(pk.IV_ATK, ht.HT_ATK)}/{Effective(pk.IV_DEF, ht.HT_DEF)}/{Effective(pk.IV_SPA, ht.HT_SPA)}/{Effective(pk.IV_SPD, ht.HT_SPD)}/{Effective(pk.IV_SPE, ht.HT_SPE)}",
            };
        }
        return stats;
    }

    private static int Effective(int raw, bool trained) => trained ? 31 : raw;

    private static GenerationSpecificStats? CollectNative(PKM pk)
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

    // The fixed labels are read-only and reused across entries and formats.
    private static readonly IReadOnlyList<string> ChineseLabels = Array.AsReadOnly<string>(["DV (HP/ATK/DEF/SPC/SPE)", "能力经验 (HP/ATK/DEF/SPC/SPE)", "觉醒值 AV", "CP", "原始 GV", "奋斗等级", "觉醒力量属性", "觉醒力量威力", "极限特训", "有效 IV", "听话等级（存储值）", "招式 Plus 记录数", "存储特性（ID / 槽位）", "当前 Plus 招式"]);
    private static readonly IReadOnlyList<string> TraditionalLabels = Array.AsReadOnly<string>(["DV (HP/ATK/DEF/SPC/SPE)", "能力經驗 (HP/ATK/DEF/SPC/SPE)", "覺醒值 AV", "CP", "原始 GV", "奮鬥等級", "覺醒力量屬性", "覺醒力量威力", "極限特訓", "有效 IV", "聽話等級（儲存值）", "招式 Plus 紀錄數", "儲存特性（ID / 欄位）", "目前 Plus 招式"]);
    private static readonly IReadOnlyList<string> EnglishLabels = Array.AsReadOnly<string>(["DV (HP/ATK/DEF/SPC/SPE)", "Stat experience (HP/ATK/DEF/SPC/SPE)", "AV (HP/ATK/DEF/SPA/SPD/SPE)", "CP", "GV (raw)", "Effort levels", "Hidden Power type", "Hidden Power power", "Hyper Training", "Effective IVs", "Obedience level (stored)", "Plus move records", "Stored ability (ID / slot)", "Current Plus moves"]);

    internal static IReadOnlyList<string> GetColumnLabels(int language) => language switch
    {
        9 => ChineseLabels,
        10 => TraditionalLabels,
        _ => EnglishLabels,
    };

    // Pagination only needs the number of populated fields. Avoid building strings/arrays.
    internal int DisplayLineCount =>
        Present(DVs) + Present(StatExperience) + Present(Awakening) + Present(CombatPower) +
        Present(GanbaruRaw) + Present(EffortLevels) + Present(HiddenPowerType) + Present(HiddenPowerDamage) +
        Present(HyperTraining) + Present(EffectiveIVs) + Present(ObedienceLevel) +
        Present(PlusMoveCount) + Present(StoredAbility) + Present(CurrentPlusMoves);

    private static int Present(string? value) => string.IsNullOrEmpty(value) ? 0 : 1;
    private static int Present(int? value) => value.HasValue ? 1 : 0;

    internal string[] GetColumnValues() => [DVs ?? "", StatExperience ?? "", Awakening ?? "",
        CombatPower?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "", GanbaruRaw ?? "", EffortLevels ?? "",
        HiddenPowerType ?? "", HiddenPowerDamage?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "",
        HyperTraining ?? "", EffectiveIVs ?? "",
        ObedienceLevel?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "",
        PlusMoveCount?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "", StoredAbility ?? "", CurrentPlusMoves ?? ""];

    internal IEnumerable<string> GetDisplayLines(int language)
    {
        var labels = GetColumnLabels(language);
        var values = GetColumnValues();
        for (int i = 0; i < ColumnCount; i++)
            if (values[i].Length > 0)
                yield return $"{labels[i]}: {values[i]}";
    }
}
