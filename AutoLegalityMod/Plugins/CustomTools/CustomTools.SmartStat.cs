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

        int? count = RunStagedCandidateBatch(sav, "智能努力值与性格", (source, _) => GetSmartStatCandidate(source));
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

    internal static Archetype GetArchetype(PKM pk)
    {
        var pi = pk.PersonalInfo;
        int hp = pi.HP;
        int atk = pi.ATK;
        int def = pi.DEF;
        int spa = pi.SPA;
        int spd = pi.SPD;
        int spe = pi.SPE;

        if (def > 120 && def > spd + 15) return Archetype.PhysicalTank;
        if (spd > 120 && spd > def + 15) return Archetype.SpecialTank;

        bool isSlow = spe < 60;
        if (isSlow)
        {
            if (atk > spa + 15) return Archetype.TrickRoomPhysical;
            if (spa > atk + 15) return Archetype.TrickRoomSpecial;
        }

        if (atk > 90 && spa > 90 && Math.Abs(atk - spa) <= 10) return Archetype.MixedSweeper;

        if (atk > spa + 15 && (spe >= 70 || atk > 100)) return Archetype.PhysicalSweeper;
        if (spa > atk + 15 && (spe >= 70 || spa > 100)) return Archetype.SpecialSweeper;

        if (hp > 80 || def > 80 || spd > 80)
        {
            if (def > spd + 15) return Archetype.PhysicalTank;
            if (spd > def + 15) return Archetype.SpecialTank;
            return Archetype.Balanced;
        }

        return Archetype.Balanced;
    }

    // Traditional EV formats only. GB stat experience, Let's Go AVs and
    // Legends effort-level formats have different rules.
    private static bool SupportsTraditionalEVs(PKM pk) =>
        pk is PK3 or PK4 or PK5 or PK6 or PK7 or PK8 or PB8 or PK9;

    internal static PKM? GetSmartStatCandidate(PKM source)
    {
        if (!SupportsTraditionalEVs(source) || source.IsEgg || !new LegalityAnalysis(source).Valid)
            return null;

        var candidate = source.Clone();
        Span<int> evs = stackalloc int[6];
        var (nature, trickRoom) = GetArchetypeBuild(GetArchetype(source), evs);
        candidate.SetEVs(evs);
        candidate.RefreshChecksum();
        if (!new LegalityAnalysis(candidate).Valid)
            return null;

        if (trickRoom && candidate.IV_SPE != 0)
        {
            int original = candidate.IV_SPE;
            candidate.IV_SPE = 0;
            candidate.RefreshChecksum();
            if (!new LegalityAnalysis(candidate).Valid)
                candidate.IV_SPE = original;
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
        if (candidate.Data.SequenceEqual(source.Data))
            return null;
        candidate.ResetPartyStats();
        candidate.RefreshChecksum();
        return FinalLegalityValidator.IsAccepted(candidate) ? candidate : null;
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
        evs.Clear();
        Nature targetNature = Nature.Serious;
        bool isTrickRoom = false;

        switch (type)
        {
            case Archetype.PhysicalSweeper:
                evs[1] = 252; evs[3] = 252; evs[5] = 4;
                targetNature = Nature.Jolly;
                break;
            case Archetype.SpecialSweeper:
                evs[4] = 252; evs[3] = 252; evs[5] = 4;
                targetNature = Nature.Timid;
                break;
            case Archetype.TrickRoomPhysical:
                evs[0] = 252; evs[1] = 252; evs[2] = 4;
                targetNature = Nature.Brave;
                isTrickRoom = true;
                break;
            case Archetype.TrickRoomSpecial:
                evs[0] = 252; evs[4] = 252; evs[5] = 4;
                targetNature = Nature.Quiet;
                isTrickRoom = true;
                break;
            case Archetype.PhysicalTank:
                evs[0] = 252; evs[2] = 252; evs[5] = 4;
                targetNature = Nature.Impish;
                break;
            case Archetype.SpecialTank:
                evs[0] = 252; evs[5] = 252; evs[2] = 4;
                targetNature = Nature.Careful;
                break;
            case Archetype.MixedSweeper:
                evs[1] = 128; evs[4] = 128; evs[3] = 252;
                targetNature = Nature.Hasty;
                break;
            case Archetype.Balanced:
            default:
                evs[0] = 252; evs[2] = 128; evs[5] = 128;
                targetNature = Nature.Serious;
                break;
        }

        return (targetNature, isTrickRoom);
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
