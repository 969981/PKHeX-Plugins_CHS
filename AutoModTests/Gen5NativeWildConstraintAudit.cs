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
    public static void OrdinaryStaticNativeCorrelationAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        TestUtil.InitializePKHeXEnvironment();
        int native = 0, slots = 0, maxCandidates = 0;
        foreach (var version in new[] { GameVersion.B, GameVersion.W, GameVersion.B2, GameVersion.W2 })
        foreach (ushort species in new ushort[] { 590, 591, 637 })
        {
            bool sequel = version is GameVersion.B2 or GameVersion.W2;
            int location = species == 590 ? 19 : species == 591 ? sequel ? 24 : 23 : 35;
            var finder = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            var search = new PK5 { Species = species, Version = version, CurrentLevel = 100 };
            var enc = EncounterMovesetGenerator.GenerateEncounters(search, finder, ReadOnlyMemory<ushort>.Empty, version)
                .OfType<EncounterStatic5>().First(e => e.Species == species && e.Form == 0 &&
                    e.Location == location && e.IsWildCorrelationPID && !e.IsEgg && !e.IsRoaming &&
                    e.FixedBall == Ball.None && e.Gender == FixedGenderUtil.GenderRandom &&
                    e.Ability == AbilityPermission.Any12);
            var pi = PersonalTable.B2W2[species];
            slots++;
            foreach (ushort sid in new ushort[] { 0, 65535 })
            foreach (var gender in new[] { Gender.Male, Gender.Female })
            foreach (var shiny in new[] { Shiny.Always, Shiny.Never })
            foreach (int mask in new[] { 0, 3 })
            {
                var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = sid };
                var q = EncounterCriteria.Unrestricted with
                {
                    Nature = Nature.Modest, Shiny = shiny, Gender = gender, Ability = AbilityPermission.OnlyFirst, Mutations = 0,
                    IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                    IV_ATK = (sbyte)(mask == 0 ? 31 : 0), IV_SPE = (sbyte)(mask == 0 ? 31 : 0),
                    HiddenPowerType = 0,
                };
                APILegality.TryGetGen5OrdinaryWildPID(trainer.ID32, pi.Gender, q,
                    unchecked(0x9E3779B9u * (uint)(native + 1)), out uint pid, out int candidates).Should().BeTrue();
                APILegality.TryGetGen5OrdinaryWildOptimumIV(q, out uint iv).Should().BeTrue();
                var pk = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                pk.PID = pid;
                pk.Gender = EntityGender.GetFromPIDAndRatio(pid, pi.Gender);
                pk.Nature = q.Nature;
                pk.RefreshAbility(0);
                pk.IV32 = iv;
                pk.ResetPartyStats();
                pk.RefreshChecksum();
                pk.ID32.Should().Be(trainer.ID32);
                pk.Version.Should().Be(version);
                pk.IsShiny.Should().Be(shiny == Shiny.Always);
                pk.Nature.Should().Be(q.Nature);
                q.IsSatisfiedGender(pk.Gender).Should().BeTrue();
                (pid >> 16 & 1).Should().Be(0u);
                MonochromeRNG.GetBitXor(pk, pid).Should().Be(0u);
                (pk.IV32 & 0x3FFFFFFF).Should().Be(iv);
                q.IsSatisfiedHiddenPower(iv).Should().BeTrue();
                if (mask == 3)
                {
                    pk.IV_ATK.Should().Be(0);
                    pk.IV_SPE.Should().Be(0);
                }
                var la = new LegalityAnalysis(pk);
                la.Valid.Should().BeTrue($"{version}/{species}/{location}: {la.Report()}");
                var matched = la.EncounterOriginal.Should().BeOfType<EncounterStatic5>().Which;
                matched.Species.Should().Be(species);
                matched.Location.Should().Be(enc.Location);
                matched.Level.Should().Be(enc.Level);
                matched.IsWildCorrelationPID.Should().BeTrue();
                native++;
                maxCandidates = Math.Max(maxCandidates, candidates);
            }
            Console.WriteLine($"Gen5 native static version={version} species={species} location={location} level={enc.Level} cases=16");
        }
        slots.Should().Be(12);
        native.Should().Be(192);
        Console.WriteLine($"Gen5 native static total={native} slots={slots} maxPIDCandidates={maxCandidates}");
    }

    [Fact]
    public static void OrdinaryStaticGeneratorPilotAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        TestUtil.InitializePKHeXEnvironment();
        int native = 0, rejected = 0, slots = 0, maxCandidates = 0;
        foreach (var version in new[] { GameVersion.B, GameVersion.W, GameVersion.B2, GameVersion.W2 })
        foreach (ushort species in new ushort[] { 590, 591, 637 })
        {
            bool sequel = version is GameVersion.B2 or GameVersion.W2;
            int location = species == 590 ? 19 : species == 591 ? sequel ? 24 : 23 : 35;
            var finder = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            var search = new PK5 { Species = species, Version = version, CurrentLevel = 100 };
            var enc = EncounterMovesetGenerator.GenerateEncounters(search, finder, ReadOnlyMemory<ushort>.Empty, version)
                .OfType<EncounterStatic5>().First(e => e.Species == species && e.Form == 0 &&
                    e.Location == location && e.IsWildCorrelationPID && !e.IsEgg && !e.IsRoaming &&
                    e.FixedBall == Ball.None && e.Gender == FixedGenderUtil.GenderRandom &&
                    e.Ability == AbilityPermission.Any12);
            slots++;
            foreach (ushort sid in new ushort[] { 0, 65535 })
            foreach (var gender in new[] { Gender.Male, Gender.Female })
            foreach (var ability in new[] { AbilityPermission.OnlyFirst, AbilityPermission.OnlySecond })
            foreach (var shiny in new[] { Shiny.Always, Shiny.Never })
            foreach (int mask in new[] { 0, 3 })
            {
                var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = sid };
                var q = EncounterCriteria.Unrestricted with
                {
                    Nature = Nature.Modest, Shiny = shiny, Gender = gender, Ability = ability, Mutations = 0,
                    IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                    IV_ATK = (sbyte)(mask == 0 ? 31 : 0), IV_SPE = (sbyte)(mask == 0 ? 31 : 0),
                    HiddenPowerType = 0,
                };
                var pk = APILegality.TryGenerateGen5OrdinaryStaticOptimum(enc, trainer, q,
                    unchecked(0x9E3779B9u * (uint)(native + 1)), out int candidates);
                pk.Should().NotBeNull($"{version}/{species}/{location}/{ability}/{shiny}");
                uint pid = pk!.PID;
                APILegality.TryGetGen5OrdinaryWildOptimumIV(q, out uint iv).Should().BeTrue();
                if (native % 32 == 0)
                {
                    APILegality.TryGenerateGen5OrdinaryStaticOptimum(enc, trainer, q with { IV_HP = 29 },
                        0, out int badCandidates).Should().BeNull();
                    badCandidates.Should().Be(0);
                    var other = new SimpleTrainerInfo(GameVersion.D) { OT = "ALMUT", TID16 = 12345, SID16 = sid };
                    APILegality.TryGenerateGen5OrdinaryStaticOptimum(enc, other, q,
                        0, out badCandidates).Should().BeNull();
                    badCandidates.Should().Be(0);
                    rejected += 2;
                }
                pk.ID32.Should().Be(trainer.ID32);
                pk.Version.Should().Be(version);
                pk.IsShiny.Should().Be(shiny == Shiny.Always);
                pk.Nature.Should().Be(q.Nature);
                q.IsSatisfiedGender(pk.Gender).Should().BeTrue();
                q.IsSatisfiedAbility((int)(pid >> 16) & 1).Should().BeTrue();
                pk.AbilityNumber.Should().Be(1 << (int)(pid >> 16 & 1));
                MonochromeRNG.GetBitXor(pk, pid).Should().Be(0u);
                (pk.IV32 & 0x3FFFFFFF).Should().Be(iv);
                q.IsSatisfiedHiddenPower(iv).Should().BeTrue();
                if (mask == 3)
                {
                    pk.IV_ATK.Should().Be(0);
                    pk.IV_SPE.Should().Be(0);
                }
                var la = new LegalityAnalysis(pk);
                la.Valid.Should().BeTrue($"{version}/{species}/{location}: {la.Report()}");
                var matched = la.EncounterOriginal.Should().BeOfType<EncounterStatic5>().Which;
                matched.Species.Should().Be(species);
                matched.Location.Should().Be(enc.Location);
                matched.Level.Should().Be(enc.Level);
                matched.IsWildCorrelationPID.Should().BeTrue();
                native++;
                maxCandidates = Math.Max(maxCandidates, candidates);
            }
            Console.WriteLine($"Gen5 static generator pilot version={version} species={species} location={location} level={enc.Level} cases=32");
        }
        slots.Should().Be(12);
        native.Should().Be(384);
        rejected.Should().Be(24);
        Console.WriteLine($"Gen5 static generator pilot total={native} rejected={rejected} slots={slots} maxPIDCandidates={maxCandidates}");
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
