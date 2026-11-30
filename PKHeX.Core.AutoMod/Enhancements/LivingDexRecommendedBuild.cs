namespace PKHeX.Core.AutoMod;

public static class LivingDexRecommendedBuild
{
    public static Profile GetProfile(PKM pk)
    {
        var pi = pk.PersonalInfo;
        var hp = pi.HP;
        var atk = pi.ATK;
        var def = pi.DEF;
        var spa = pi.SPA;
        var spd = pi.SPD;
        var spe = pi.SPE;

        if (def > 120 && def > spd + 15)
            return Profile.PhysicalTank;
        if (spd > 120 && spd > def + 15)
            return Profile.SpecialTank;

        if (spe < 60)
        {
            if (atk > spa + 15)
                return Profile.TrickRoomPhysical;
            if (spa > atk + 15)
                return Profile.TrickRoomSpecial;
        }

        if (atk > 90 && spa > 90 && System.Math.Abs(atk - spa) <= 10)
            return Profile.MixedSweeper;

        if (atk > spa + 15 && (spe >= 70 || atk > 100))
            return Profile.PhysicalSweeper;
        if (spa > atk + 15 && (spe >= 70 || spa > 100))
            return Profile.SpecialSweeper;

        if (hp > 80 || def > 80 || spd > 80)
        {
            if (def > spd + 15)
                return Profile.PhysicalTank;
            if (spd > def + 15)
                return Profile.SpecialTank;
        }

        return Profile.Balanced;
    }

    public readonly record struct Profile(Nature Nature, int HP, int Atk, int Def, int SpA, int SpD, int Spe)
    {
        public static readonly Profile PhysicalSweeper = new(Nature.Jolly, 0, 252, 0, 0, 4, 252);
        public static readonly Profile SpecialSweeper = new(Nature.Timid, 0, 0, 0, 252, 4, 252);
        public static readonly Profile TrickRoomPhysical = new(Nature.Brave, 252, 252, 4, 0, 0, 0);
        public static readonly Profile TrickRoomSpecial = new(Nature.Quiet, 252, 0, 0, 252, 4, 0);
        public static readonly Profile PhysicalTank = new(Nature.Impish, 252, 0, 252, 0, 4, 0);
        public static readonly Profile SpecialTank = new(Nature.Careful, 252, 0, 4, 0, 252, 0);
        public static readonly Profile MixedSweeper = new(Nature.Hasty, 0, 128, 0, 252, 0, 128);
        public static readonly Profile Balanced = new(Nature.Serious, 252, 0, 128, 0, 0, 128);

        // Core PKM stat order: HP, Atk, Def, Spe, SpA, SpD.
        public void CopyEVs(System.Span<int> destination)
        {
            destination[0] = HP;
            destination[1] = Atk;
            destination[2] = Def;
            destination[3] = Spe;
            destination[4] = SpA;
            destination[5] = SpD;
        }

        public void CopyIVs(System.Span<int> destination)
        {
            destination[0] = 31;
            destination[1] = Nature is Nature.Timid or Nature.Quiet ? 0 : 31;
            destination[2] = 31;
            destination[3] = Nature is Nature.Brave or Nature.Quiet ? 0 : 31;
            destination[4] = 31;
            destination[5] = 31;
        }

        public string GetEVLine()
        {
            return $"{HP} HP / {Atk} Atk / {Def} Def / {SpA} SpA / {SpD} SpD / {Spe} Spe";
        }

        public string GetIVLine()
        {
            var atk = Nature is Nature.Timid or Nature.Quiet ? 0 : 31;
            var spe = Nature is Nature.Brave or Nature.Quiet ? 0 : 31;
            return $"31 HP / {atk} Atk / 31 Def / 31 SpA / 31 SpD / {spe} Spe";
        }
    }
}
