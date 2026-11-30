using System;
using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Trait("Category", "LongRunning")]
public static class Gen5NativeWildConstraintAudit
{
    [Fact]
    public static void IndependentParityOptimumAndNativePID()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        TestUtil.InitializePKHeXEnvironment();
        int requests = 0, hits = 0, impossible = 0, native = 0, maxCandidates = 0;
        foreach (int mask in Enumerable.Range(0, 4))
        for (sbyte hp = -1; hp < 16; hp++)
        {
            var q = EncounterCriteria.Unrestricted with
            {
                Nature = Nature.Modest, Shiny = Shiny.Never, Mutations = 0,
                IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                IV_ATK = (sbyte)((mask & 1) == 0 ? 31 : 0),
                IV_SPE = (sbyte)((mask & 2) == 0 ? 31 : 0), HiddenPowerType = hp,
            };
            int expected = -1;
            // Independent enumeration of maximal 30/31 representatives.
            for (int bits = 0; bits < 64; bits++)
            {
                uint packed = 0;
                for (int i = 0; i < 6; i++)
                {
                    int value = i == 1 && q.IV_ATK == 0 || i == 3 && q.IV_SPE == 0
                        ? 0 : ((bits & (1 << i)) == 0 ? 30 : 31);
                    packed |= (uint)value << (5 * i);
                }
                if (!q.IsSpecifiedHiddenPower() || q.IsSatisfiedHiddenPower(packed))
                    expected = Math.Max(expected, Score(packed));
            }
            bool ok = APILegality.TryGetGen5OrdinaryWildOptimumIV(q, out uint iv);
            ok.Should().Be(expected >= 0);
            requests++;
            if (!ok) { impossible++; continue; }
            hits++;
            Score(iv).Should().Be(expected);
            if (q.IV_ATK == 0) (iv & (31u << 5)).Should().Be(0);
            if (q.IV_SPE == 0) (iv & (31u << 15)).Should().Be(0);
            if (hp >= 0) q.IsSatisfiedHiddenPower(iv).Should().BeTrue();
        }
        foreach (var version in new[] { GameVersion.B, GameVersion.W, GameVersion.B2, GameVersion.W2 })
        foreach (ushort species in new ushort[] { 504, 506 })
        foreach (ushort sid in new ushort[] { 0, 65535 })
        {
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = sid };
            var search = new PK5 { Species = species, Version = version, CurrentLevel = 100 };
            var enc = EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
                .OfType<EncounterSlot5>().First(e => e.Species == species && e.Version == version &&
                    !e.IsHiddenGrotto && e.Form == 0);
            var pi = PersonalTable.B2W2[species];
            foreach (var gender in new[] { Gender.Male, Gender.Female })
            foreach (var ability in new[] { AbilityPermission.OnlyFirst, AbilityPermission.OnlySecond })
            foreach (var shiny in new[] { Shiny.Always, Shiny.Never })
            {
                var q = EncounterCriteria.Unrestricted with
                {
                    Nature = Nature.Modest, Shiny = shiny, Gender = gender, Ability = ability, Mutations = 0,
                    IV_HP = 31, IV_ATK = 0, IV_DEF = 31, IV_SPE = 0, IV_SPA = 31, IV_SPD = 31,
                    HiddenPowerType = 0,
                };
                APILegality.TryGetGen5OrdinaryWildPID(trainer.ID32, pi.Gender, q,
                    unchecked(0x9E3779B9u * (uint)(native + 1)), out uint pid, out int candidates).Should().BeTrue();
                APILegality.TryGetGen5OrdinaryWildOptimumIV(q, out uint iv).Should().BeTrue();
                var pk = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                pk.PID = pid;
                pk.Gender = EntityGender.GetFromPIDAndRatio(pid, pi.Gender);
                pk.Nature = q.Nature;
                pk.RefreshAbility((int)(pid >> 16) & 1);
                pk.IV32 = iv;
                pk.ResetPartyStats();
                pk.RefreshChecksum();
                pk.ID32.Should().Be(trainer.ID32);
                pk.IsShiny.Should().Be(shiny == Shiny.Always);
                pk.Nature.Should().Be(q.Nature);
                q.IsSatisfiedGender(pk.Gender).Should().BeTrue();
                q.IsSatisfiedAbility((int)(pid >> 16) & 1).Should().BeTrue();
                MonochromeRNG.GetBitXor(pk, pid).Should().Be(0u);
                pk.IV_ATK.Should().Be(0);
                pk.IV_SPE.Should().Be(0);
                q.IsSatisfiedHiddenPower(pk.IV32).Should().BeTrue();
                var la = new LegalityAnalysis(pk);
                la.Valid.Should().BeTrue(la.Report());
                var matched = la.EncounterOriginal.Should().BeOfType<EncounterSlot5>().Which;
                matched.Version.Should().Be(version);
                matched.Location.Should().Be(enc.Location);
                native++;
                maxCandidates = Math.Max(maxCandidates, candidates);
            }
        }
        requests.Should().Be(68);
        hits.Should().Be(55);
        impossible.Should().Be(13);
        native.Should().Be(128);
        Console.WriteLine($"Gen5 native wild IV requests={requests} hits={hits} impossible={impossible} native={native} maxPIDCandidates={maxCandidates}");
    }

    [Fact]
    public static void FixedRatioPIDConstraintAudit()
    {
        int accepted = 0, rejected = 0, maxCandidates = 0;
        foreach (byte ratio in new byte[] { 0, 254, 255 })
        foreach (uint id in new uint[] { 0, uint.MaxValue, 0x00008001, 0xFFFF0000 })
        foreach (var gender in new[] { Gender.Male, Gender.Female, EncounterCriteria.Unrestricted.Gender })
        foreach (var ability in new[] { AbilityPermission.OnlyFirst, AbilityPermission.OnlySecond })
        foreach (var shiny in new[] { Shiny.Always, Shiny.Never })
        {
            byte expectedGender = ratio == 0 ? (byte)0 : ratio == 254 ? (byte)1 : (byte)2;
            bool expected = gender == EncounterCriteria.Unrestricted.Gender || (byte)gender == expectedGender;
            var q = EncounterCriteria.Unrestricted with { Gender = gender, Ability = ability, Shiny = shiny, Mutations = 0 };
            uint salt = unchecked(0x9E3779B9u * (uint)(accepted + rejected));
            bool ok = APILegality.TryGetGen5OrdinaryWildPID(id, ratio, q, salt, out uint pid, out int candidates);
            ok.Should().Be(expected, $"ratio={ratio} id={id:X8} gender={gender} ability={ability} shiny={shiny}");
            if (!ok)
            {
                pid.Should().Be(0u);
                candidates.Should().Be(0);
                rejected++;
                continue;
            }
            var pk = new PK5 { TID16 = (ushort)id, SID16 = (ushort)(id >> 16), PID = pid };
            EntityGender.GetFromPIDAndRatio(pid, ratio).Should().Be(expectedGender);
            pk.IsShiny.Should().Be(shiny == Shiny.Always);
            q.IsSatisfiedAbility((int)(pid >> 16) & 1).Should().BeTrue();
            MonochromeRNG.GetBitXor(pk, pid).Should().Be(0u);
            pid.Should().NotBe(0u).And.NotBe(uint.MaxValue);
            candidates.Should().BeInRange(1, 8);
            maxCandidates = Math.Max(maxCandidates, candidates);
            accepted++;
        }
        accepted.Should().Be(80);
        rejected.Should().Be(64);
        Console.WriteLine($"Gen5 fixed ratio PID audit accepted={accepted} rejected={rejected} maxPIDCandidates={maxCandidates}");
    }

    private static int Score(uint iv)
    {
        int score = 0;
        for (int i = 0; i < 6; i++)
        {
            int v = (int)((iv >> (5 * i)) & 31);
            score += v + (v == 31 ? 256 : 0);
        }
        return score;
    }
}
