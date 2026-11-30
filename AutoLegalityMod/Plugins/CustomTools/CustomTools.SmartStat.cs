using System;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

public partial class CustomTools
{
    private void SetSmartEVsNatureBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否为所有盒子中的宝可梦批量设置“智能努力值与性格”？\n\n" +
            "系统将根据每只宝可梦的种族值自动判断其定位：\n" +
            "1. 物理/特殊速攻手：分配攻击与速度，对应性格/薄荷\n" +
            "2. 空间队手：低速宝可梦将分配 HP 与攻击，设置 0 速度个体，-速度性格\n" +
            "3. 坦克/盾牌：分配 HP 与双防，对应性格/薄荷\n\n" +
            "注意：此操作会覆盖现有的努力值；支持薄荷时仅调整能力性格，其他属性仅在合法时修改。无法安全修改的个体会跳过。");

        if (confirmResult != DialogResult.Yes)
            return;

        var ivMode = MessageBox.Show(
            "是否额外尝试全图鉴推荐的六项 IV？\n\n" +
            "是：尝试推荐 IV（通常31，特攻手0攻击、空间队0速度），只在完整合法且保持来源时接受。\n" +
            "否：保持原有智能努力值与性格策略（默认）。\n取消：不执行。",
            "推荐IV选择", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (ivMode == DialogResult.Cancel)
            return;
        bool recommendIVs = ivMode == DialogResult.Yes;
        int? count = RunStagedCandidateBatch(sav, "智能努力值与性格", (source, _) => GetSmartStatCandidate(source, recommendIVs));
        if (count is null)
            return;

        if (count > 0)
        {
            SaveFileEditor.ReloadSlots();
            WinFormsUtil.Alert($"智能分配完成！已处理 {count} 只宝可梦。");
        }
    }

    internal static void ApplySmartEVsNature(PKM pk)
    {
        var archetype = GetArchetype(pk);
        ApplyArchetype(pk, archetype);
        pk.Heal();
    }

    internal static Archetype GetArchetype(PKM pk) => LivingDexRecommendedBuild.GetProfile(pk).Nature switch
    {
        Nature.Jolly => Archetype.PhysicalSweeper,
        Nature.Timid => Archetype.SpecialSweeper,
        Nature.Brave => Archetype.TrickRoomPhysical,
        Nature.Quiet => Archetype.TrickRoomSpecial,
        Nature.Impish => Archetype.PhysicalTank,
        Nature.Careful => Archetype.SpecialTank,
        Nature.Hasty => Archetype.MixedSweeper,
        _ => Archetype.Balanced
    };

    // Traditional EV formats only. GB stat experience, Let's Go AVs and
    // Legends effort-level formats have different rules.
    private static bool SupportsTraditionalEVs(PKM pk) =>
        pk is PK3 or PK4 or PK5 or PK6 or PK7 or PK8 or PB8 or PK9;

    internal static PKM? GetSmartStatCandidate(PKM source, bool recommendIVs = false)
    {
        if (!SupportsTraditionalEVs(source) || source.IsEgg)
            return null;
        var original = new LegalityAnalysis(source);
        if (!original.Valid)
            return null;

        var candidate = source.Clone();
        Span<int> evs = stackalloc int[6];
        var profile = LivingDexRecommendedBuild.GetProfile(source);
        profile.CopyEVs(evs);
        var nature = profile.Nature;
        bool trickRoom = nature is Nature.Brave or Nature.Quiet;
        candidate.SetEVs(evs);
        candidate.RefreshChecksum();
        if (!new LegalityAnalysis(candidate).Valid)
            return null;

        if (trickRoom && candidate.IV_SPE != 0)
        {
            int originalSpeed = candidate.IV_SPE;
            candidate.IV_SPE = 0;
            candidate.RefreshChecksum();
            if (!new LegalityAnalysis(candidate).Valid)
                candidate.IV_SPE = originalSpeed;
        }
        // Never alter an original modern nature just to change stat bonuses.
        // Gen3/4 PID-derived nature must not be rewritten.
        if (candidate.Format >= 8)
        {
            var previous = candidate.StatAlignment;
            candidate.StatAlignment = nature;
            candidate.RefreshChecksum();
            if (!new LegalityAnalysis(candidate).Valid)
                candidate.StatAlignment = previous;
        }
        else if (candidate.Format >= 5)
        {
            var previous = candidate.Nature;
            candidate.Nature = nature;
            candidate.RefreshChecksum();
            if (!new LegalityAnalysis(candidate).Valid)
                candidate.Nature = previous;
        }
        candidate.RefreshChecksum();
        if (recommendIVs && source.Generation == source.Format && !source.FatefulEncounter &&
            original.EncounterOriginal is not IFixedTrainer { IsFixedTrainer: true })
        {
            var ivCandidate = candidate.Clone();
            Span<int> ivs = stackalloc int[6];
            profile.CopyIVs(ivs);
            ivCandidate.SetIVs(ivs);
            ivCandidate.RefreshChecksum();
            var ivAnalysis = new LegalityAnalysis(ivCandidate);
            if (ivAnalysis.Valid && Equals(ivAnalysis.EncounterOriginal, original.EncounterOriginal) &&
                ivCandidate.PID == source.PID && ivCandidate.EncryptionConstant == source.EncryptionConstant &&
                ivCandidate.IsShiny == source.IsShiny && ivCandidate.ID32 == source.ID32 &&
                ivCandidate.IV_HP == ivs[0] && ivCandidate.IV_ATK == ivs[1] &&
                ivCandidate.IV_DEF == ivs[2] && ivCandidate.IV_SPE == ivs[3] &&
                ivCandidate.IV_SPA == ivs[4] && ivCandidate.IV_SPD == ivs[5])
                candidate = ivCandidate;
        }
        if (candidate.Data.SequenceEqual(source.Data))
            return null;
        candidate.ResetPartyStats();
        candidate.RefreshChecksum();
        var final = new LegalityAnalysis(candidate);
        return final.Valid && Equals(final.EncounterOriginal, original.EncounterOriginal) &&
            candidate.PID == source.PID && candidate.EncryptionConstant == source.EncryptionConstant &&
            candidate.ID32 == source.ID32 && candidate.IsShiny == source.IsShiny &&
            candidate.Form == source.Form && candidate.Gender == source.Gender &&
            candidate.Ability == source.Ability ? candidate : null;
    }

    internal static void ApplyArchetype(PKM pk, Archetype type)
    {
        if (!SupportsTraditionalEVs(pk))
            return;
        Span<int> evs = stackalloc int[6];
        var (targetNature, isTrickRoom) = GetArchetypeBuild(type, evs);
        pk.SetEVs(evs);
        if (isTrickRoom)
        {
            int original = pk.IV_SPE;
            pk.IV_SPE = 0;
            pk.RefreshChecksum();
            if (!new LegalityAnalysis(pk).Valid)
                pk.IV_SPE = original;
        }
        if (pk.Format >= 8)
            pk.StatAlignment = targetNature;
        else if (pk.Format >= 5)
        {
            var original = pk.Nature;
            pk.Nature = targetNature;
            pk.RefreshChecksum();
            if (!new LegalityAnalysis(pk).Valid)
                pk.Nature = original;
        }
        pk.RefreshChecksum();
    }

    private static (Nature Nature, bool TrickRoom) GetArchetypeBuild(Archetype type, Span<int> evs)
    {
        var profile = type switch
        {
            Archetype.PhysicalSweeper => LivingDexRecommendedBuild.Profile.PhysicalSweeper,
            Archetype.SpecialSweeper => LivingDexRecommendedBuild.Profile.SpecialSweeper,
            Archetype.TrickRoomPhysical => LivingDexRecommendedBuild.Profile.TrickRoomPhysical,
            Archetype.TrickRoomSpecial => LivingDexRecommendedBuild.Profile.TrickRoomSpecial,
            Archetype.PhysicalTank => LivingDexRecommendedBuild.Profile.PhysicalTank,
            Archetype.SpecialTank => LivingDexRecommendedBuild.Profile.SpecialTank,
            Archetype.MixedSweeper => LivingDexRecommendedBuild.Profile.MixedSweeper,
            _ => LivingDexRecommendedBuild.Profile.Balanced,
        };
        profile.CopyEVs(evs);
        return (profile.Nature, profile.Nature is Nature.Brave or Nature.Quiet);
    }

    public enum Archetype
    {
        PhysicalSweeper,
        SpecialSweeper,
        PhysicalTank,
        SpecialTank,
        TrickRoomPhysical,
        TrickRoomSpecial,
        MixedSweeper,
        Balanced
    }
}
