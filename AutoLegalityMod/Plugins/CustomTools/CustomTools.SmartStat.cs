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
            "注意：此操作会覆盖现有的努力值与性格！");

        if (confirmResult != DialogResult.Yes)
            return;

        int count = 0;
        for (int i = 0; i < sav.BoxCount; i++)
        {
            var data = sav.GetBoxData(i);
            bool modified = false;
            for (int j = 0; j < data.Length; j++)
            {
                var pk = data[j];
                if (pk.Species == 0) continue;

                ApplySmartEVsNature(pk);
                count++;
                modified = true;
            }
            if (modified)
                sav.SetBoxData(data, i);
        }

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

    internal static void ApplyArchetype(PKM pk, Archetype type)
    {
        Span<int> allZero = stackalloc int[6];
        for (int i = 0; i < 6; i++) allZero[i] = 0;
        pk.SetEVs(allZero);

        Span<int> evs = stackalloc int[6];
        for (int i = 0; i < 6; i++) evs[i] = 0;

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

        pk.SetEVs(evs);

        if (isTrickRoom)
        {
            int origIV = pk.IV_SPE;
            pk.IV_SPE = 0;
            if (!new LegalityAnalysis(pk).Valid)
                pk.IV_SPE = origIV;
        }

        Nature origNature = (Nature)pk.Nature;

        if (pk.Format >= 8)
        {
            pk.Nature = targetNature;
            pk.StatAlignment = targetNature;
            if (!new LegalityAnalysis(pk).Valid)
            {
                pk.Nature = origNature;
                pk.StatAlignment = targetNature;
            }
        }
        else
        {
            pk.Nature = targetNature;
            if (!new LegalityAnalysis(pk).Valid)
                pk.Nature = origNature;
        }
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
