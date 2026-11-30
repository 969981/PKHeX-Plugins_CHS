using System;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

public partial class CustomTools
{
    private void RunAttributeBatch(string operation, Func<PKM, PKM?> compute)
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
        int? count = RunStagedCandidateBatch(sav, operation, (source, _) => compute(source));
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

    internal static PKM? GetHistoricalAttributeCandidate(PKM source, bool shiny, Nature nature,
        int gender, HistoricalAttributeMode mode = HistoricalAttributeMode.Exact)
    {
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
        if (source is PK3 or PK4)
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

    internal static PKM? GetAbilityCandidate(PKM source, int index)
    {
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
