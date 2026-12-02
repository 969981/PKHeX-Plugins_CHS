using System;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

public partial class CustomTools
{
    private void RunAttributeBatch(string operation, Func<PKM, PKM?> compute,
        BatchMutationPolicy mutationPolicy = BatchMutationPolicy.Unrestricted)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }
        if (MessageBox.Show($"是否执行{operation}？\n仅修改能保留来源及身份并通过完整合法性检查的个体；无解时跳过。",
            operation, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        int? count = RunStagedCandidateBatch(sav, operation, (source, _) => compute(source),
            importSettings: mutationPolicy == BatchMutationPolicy.Unrestricted ? null : EntityImportSettings.None,
            mutationPolicy: mutationPolicy);
        if (count is null)
            return;
        if (count > 0)
            SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"{operation}完成！实际修改：{count} 只。");
    }

    internal enum HistoricalAttributeMode
    {
        Exact,
        NearestSingleIV,
        FullShinyDomain,
    }

    private static HistoricalAttributeMode? SelectHistoricalAttributeMode(bool allowFullShiny)
    {
        var choice = MessageBox.Show(
            "历史世代 RNG 求解：是否允许调整原始 IV？\n\n" +
            "否（默认）：严格保留六项 IV。\n" +
            "是：允许调整，原有 0 IV 保持不变。\n取消：停止操作。",
            "历史世代 IV 模式", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (choice == DialogResult.Cancel)
            return null;
        if (choice == DialogResult.No)
            return HistoricalAttributeMode.Exact;
        if (!allowFullShiny)
            return HistoricalAttributeMode.NearestSingleIV;
        var full = MessageBox.Show(
            "是否允许完整闪光 PID 域搜索？\n\n" +
            "否（默认）：三、四代支持的遭遇最多调整一项 IV，变化不超过 3。\n" +
            "是：支持的三、四代目标闪光个体可调整多项 IV，最小化总变化。\n" +
            "非闪光目标仍只尝试最近单项调整。取消：停止操作。",
            "历史世代 IV 调整范围", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        return full == DialogResult.Cancel ? null : full == DialogResult.Yes
            ? HistoricalAttributeMode.FullShinyDomain : HistoricalAttributeMode.NearestSingleIV;
    }

    private void RunShinyAttributeBatch(bool shiny)
    {
        var mode = SelectHistoricalAttributeMode(shiny);
        if (mode is null)
            return;
        RunAttributeBatch(shiny ? "批量闪光" : "批量取消闪光",
            source => GetShinyCandidate(source, shiny, mode.Value));
    }

    // Gen5 ordinary wild PID correlations are independent of IVs and nature.
    // Enumerate gender bytes and shiny XOR values, keeping the ability slot
    // (PID bit 16) and wild trainer parity (PID bits 0/31) unchanged.
    internal static PKM? GetNativeGen5AttributeCandidate(PKM source, bool shiny, Nature nature, int gender, int? targetAbility = null)
    {
        if (source is PK5 && source.AbilityNumber == 4)
            return GetNativeGen5GrottoNatureCandidate(source, shiny, nature, gender, targetAbility);
        if (source is not PK5 || source.Generation != 5 || source.IsEgg || source.FatefulEncounter ||
            (uint)nature >= 25 || (uint)gender > 2 || source.AbilityNumber is not (1 or 2) ||
            (source.IsShiny == shiny && source.Nature == nature && source.Gender == gender &&
                (targetAbility is null || source.AbilityNumber == 1 << targetAbility.Value)))
            return null;
        int desiredAbility = targetAbility ?? (int)((source.PID >> 16) & 1);
        if ((uint)desiredAbility > 1 || desiredAbility >= source.PersonalInfo.AbilityCount)
            return null;
        var original = new LegalityAnalysis(source);
        if (!original.Valid || original.EncounterOriginal is IFixedTrainer { IsFixedTrainer: true } ||
            original.EncounterOriginal is not (EncounterSlot5 { IsHiddenGrotto: false } or EncounterStatic5 { IsWildCorrelationPID: true }) ||
            original.EncounterOriginal.Species != source.Species || original.EncounterOriginal.Form != source.Form)
            return null;
        uint xor = (uint)(source.TID16 ^ source.SID16);
        uint ability = (uint)desiredAbility;
        uint oldLow = source.PID & 0xFFFF;
        uint oldHigh = source.PID >> 16;
        for (uint offset = 0; offset < 256; offset++)
        {
            uint low = (oldLow & 0xFF00) | ((oldLow + offset) & 0xFF);
            if (EntityGender.GetFromPIDAndRatio(low, source.PersonalInfo.Gender) != gender)
                continue;
            uint high = (oldHigh & 0x7FFEu) | ability | (((xor ^ low) & 1) << 15);
            if (shiny)
            {
                // The low16 top bit may need to change to satisfy wild
                // parity while retaining the low-byte gender and bit16 ability.
                for (uint flip = 0; flip < 2; flip++)
                {
                    uint shinyLow = low ^ (flip << 15);
                    for (uint sx = 0; sx < 8; sx++)
                    {
                        uint shinyHigh = shinyLow ^ xor ^ sx;
                        if ((shinyHigh & 1) != ability || ((shinyHigh ^ high) & 0x8000) != 0)
                            continue;
                        var result = Check((shinyHigh << 16) | shinyLow);
                        if (result is not null)
                            return result;
                    }
                }
            }
            else
            {
                uint pid = (high << 16) | low;
                if (ShinyUtil.GetIsShiny3(source.ID32, pid))
                    pid ^= 0x10000000;
                var result = Check(pid);
                if (result is not null)
                    return result;
            }
        }
        return null;

        PKM? Check(uint pid)
        {
            if (MonochromeRNG.GetBitXor(source, pid) != 0)
                return null;
            var pk = source.Clone();
            pk.PID = pid;
            pk.Gender = (byte)gender;
            pk.Nature = nature;
            if (targetAbility is not null)
                pk.RefreshAbility(desiredAbility);
            pk.ResetPartyStats();
            pk.RefreshChecksum();
            if (pk.IsShiny != shiny || pk.Nature != nature || pk.Gender != gender ||
                pk.AbilityNumber != 1 << desiredAbility ||
                pk.Ability != (targetAbility is null ? source.Ability : source.PersonalInfo.GetAbilityAtIndex(desiredAbility)) ||
                pk.ID32 != source.ID32 || pk.Form != source.Form || !HasSameIVs(source, pk))
                return null;
            var final = new LegalityAnalysis(pk);
            return final.Valid && Equals(final.EncounterOriginal, original.EncounterOriginal) ? pk : null;
        }
    }

    // Grotto encounters are shiny-locked and require the hidden ability.
    // Nature is independent of PID in Gen5. Do not alter gender or PID
    // until the native grotto-specific gender restrictions are audited.
    private static PKM? GetNativeGen5GrottoNatureCandidate(PKM source, bool shiny, Nature nature,
        int gender, int? targetAbility)
    {
        if (source is not PK5 || source.Generation != 5 || source.IsEgg || source.FatefulEncounter ||
            source.Version is not (GameVersion.B2 or GameVersion.W2) || source.IsShiny || shiny ||
            source.AbilityNumber != 4 || (targetAbility is not null && targetAbility != 2) ||
            (uint)nature >= 25 || nature == source.Nature || gender != source.Gender)
            return null;
        var original = new LegalityAnalysis(source);
        if (!original.Valid || original.EncounterOriginal is not EncounterSlot5 { IsHiddenGrotto: true } enc ||
            enc.Species != source.Species || enc.Form != source.Form)
            return null;
        var candidate = source.Clone();
        candidate.Nature = nature;
        candidate.ResetPartyStats();
        candidate.RefreshChecksum();
        if (candidate.Nature != nature || candidate.PID != source.PID ||
            candidate.EncryptionConstant != source.EncryptionConstant || candidate.ID32 != source.ID32 ||
            candidate.IsShiny || candidate.Gender != source.Gender || candidate.Ability != source.Ability ||
            candidate.AbilityNumber != 4 || candidate.Form != source.Form || !HasSameIVs(source, candidate) ||
            candidate.MetLevel != source.MetLevel || candidate.CurrentLevel != source.CurrentLevel)
            return null;
        var final = new LegalityAnalysis(candidate);
        return final.Valid && Equals(final.EncounterOriginal, original.EncounterOriginal) ? candidate : null;
    }

    internal static PKM? GetHistoricalAttributeCandidate(PKM source, bool shiny, Nature nature,
        int gender, HistoricalAttributeMode mode = HistoricalAttributeMode.Exact)
    {
        if (source is PK5)
            return GetNativeGen5AttributeCandidate(source, shiny, nature, gender);
        if (source is not (PK3 or PK4) || source.IsEgg || source.FatefulEncounter ||
            source.Generation != source.Format ||
            (source.IsShiny == shiny && source.Nature == nature && source.Gender == gender))
            return null;
        PKM? exact = source is PK3
            ? APILegality.TryChangeNativeGen3Attributes(source, shiny, nature, gender, out _)
            : APILegality.TryChangeNativeGen4GrassAttributes(source, shiny, nature, gender, out _);
        if (exact is null && source is PK4 && nature == source.Nature && gender == source.Gender &&
            shiny != source.IsShiny)
            exact = APILegality.TryToggleNativeStaticShiny(source, shiny, out _);
        if (exact is not null || mode == HistoricalAttributeMode.Exact)
            return exact;
        if (mode == HistoricalAttributeMode.FullShinyDomain && shiny)
            return APILegality.TryChangeNativeStaticShinyClosestIV(source, nature, gender, out _, out _) ??
                APILegality.TryChangeNativeWildShinyClosestIV(source, nature, gender, out _, out _);
        return source is PK3
            ? APILegality.TryChangeNativeGen3AttributesClosest(source, shiny, nature, gender, 3, out _, out _)
            : APILegality.TryChangeNativeGen4WildAttributesClosest(source, shiny, nature, gender, 3, out _, out _);
    }

    internal static PKM? GetShinyCandidate(PKM source, bool shiny) =>
        GetShinyCandidate(source, shiny, HistoricalAttributeMode.Exact);

    internal static PKM? GetShinyCandidate(PKM source, bool shiny, HistoricalAttributeMode mode)
    {
        if (source.IsShiny == shiny || source.IsEgg || source.FatefulEncounter ||
            source.Generation != source.Format || source is IHomeTrack { Tracker: not 0 })
            return null;
        if (source is PK3 or PK4 or PK5)
            return GetHistoricalAttributeCandidate(source, shiny, source.Nature, source.Gender, mode);
        // Modern PID high-half edit only. Correlated raids, fixed shiny
        // encounters and other unsupported cases must pass the original
        // encounter's legality constraints or be rejected.
        if (source is not (PK6 or PK7 or PK8 or PB8 or PK9))
            return null;
        var original = new LegalityAnalysis(source);
        if (!original.Valid || original.EncounterOriginal is IFixedTrainer { IsFixedTrainer: true })
            return null;
        var candidate = source.Clone();
        candidate.PID = ShinyUtil.GetShinyPID(source.TID16, source.SID16, source.PID, shiny ? 0u : 16u);
        candidate.RefreshChecksum();
        if (candidate.IsShiny != shiny || candidate.ID32 != source.ID32 ||
            candidate.EncryptionConstant != source.EncryptionConstant || candidate.Nature != source.Nature ||
            candidate.StatAlignment != source.StatAlignment || candidate.Gender != source.Gender ||
            candidate.Ability != source.Ability || candidate.Form != source.Form || !HasSameIVs(source, candidate))
            return null;
        var final = new LegalityAnalysis(candidate);
        return final.Valid && Equals(final.EncounterOriginal, original.EncounterOriginal) ? candidate : null;
    }

    // Preserve native IVs, PID and identity. Only add valid training flags;
    // never clear an existing flag or silently raise the current level.
    internal static PKM? GetHyperTrainingCandidate(PKM source, bool preserveLowAttackSpeed = true)
    {
        if (source is not IHyperTrain || source.IsEgg || source.MaxIV != 31)
            return null;
        var original = new LegalityAnalysis(source);
        if (!original.Valid || !source.IsHyperTrainingAvailable(original.Info.EvoChainsAllGens))
            return null;
        var candidate = source.Clone();
        var trained = (IHyperTrain)candidate;
        bool changed = false;
        for (int stat = 0; stat < 6; stat++)
        {
            int iv = source.GetIV(stat);
            if (iv >= source.MaxIV || trained.IsHyperTrained(stat) ||
                (preserveLowAttackSpeed && stat is 1 or 3 && iv <= 2))
                continue;
            trained.HyperTrainInvert(stat);
            changed = true;
        }
        if (!changed)
            return null;
        candidate.ResetPartyStats();
        if (candidate is ICombatPower cp)
            cp.ResetCP();
        candidate.RefreshChecksum();
        if (candidate.ID32 != source.ID32 || candidate.PID != source.PID ||
            candidate.EncryptionConstant != source.EncryptionConstant ||
            candidate.CurrentLevel != source.CurrentLevel || candidate.MetLevel != source.MetLevel ||
            candidate.IsShiny != source.IsShiny || candidate.Nature != source.Nature ||
            candidate.Gender != source.Gender || candidate.Ability != source.Ability ||
            candidate.Form != source.Form || !HasSameIVs(source, candidate))
            return null;
        var final = new LegalityAnalysis(candidate);
        return final.Valid && Equals(final.EncounterOriginal, original.EncounterOriginal) ? candidate : null;
    }

    private void RunHyperTrainingBatch()
    {
        var choice = MessageBox.Show(
            "极限训练只添加合法标记，不修改原始 IV 或等级。\n\n" +
            "是（默认）：保留攻击、速度的 0~2 IV，其他不足31的项目尝试训练。\n" +
            "否：尝试训练全部不足31的项目（包括低攻击和低速度）。\n取消：停止操作。",
            "一键合法极限训练", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
        if (choice == DialogResult.Cancel)
            return;
        RunAttributeBatch("一键合法极限训练", source => GetHyperTrainingCandidate(source, choice == DialogResult.Yes));
    }

    internal static PKM? GetAbilityCandidate(PKM source, int index)
    {
        if (source is PK5)
        {
            if ((uint)index > 1 || index >= source.PersonalInfo.AbilityCount ||
                source.AbilityNumber == 1 << index || source.Ability == source.PersonalInfo.GetAbilityAtIndex(index))
                return null;
            return GetNativeGen5AttributeCandidate(source, source.IsShiny, source.Nature, source.Gender, index);
        }
        if (source is not (PK6 or PK7 or PK8 or PB8 or PK9) || source.IsEgg ||
            index < 0 || index > 2 || index >= source.PersonalInfo.AbilityCount ||
            source.AbilityNumber == 1 << index)
            return null;
        var original = new LegalityAnalysis(source);
        if (!original.Valid)
            return null;
        var candidate = source.Clone();
        candidate.RefreshAbility(index);
        candidate.RefreshChecksum();
        if (candidate.AbilityNumber != 1 << index ||
            candidate.Ability != source.PersonalInfo.GetAbilityAtIndex(index) ||
            candidate.Ability == source.Ability ||
            candidate.PID != source.PID || candidate.EncryptionConstant != source.EncryptionConstant ||
            candidate.ID32 != source.ID32 || candidate.IsShiny != source.IsShiny ||
            candidate.Gender != source.Gender || candidate.Form != source.Form ||
            !HasSameIVs(source, candidate))
            return null;
        var final = new LegalityAnalysis(candidate);
        return final.Valid && Equals(final.EncounterOriginal, original.EncounterOriginal) ? candidate : null;
    }
}
