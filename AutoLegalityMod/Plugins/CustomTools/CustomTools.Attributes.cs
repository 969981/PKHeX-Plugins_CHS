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

    internal static PKM? GetShinyCandidate(PKM source, bool shiny)
    {
        if (source.IsShiny == shiny || source.IsEgg || source.FatefulEncounter ||
            source.Generation != source.Format || source is IHomeTrack { Tracker: not 0 })
            return null;
        if (source is PK3 or PK4)
            return APILegality.TryToggleNativeStaticShiny(source, shiny, out _);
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
