using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

/// <summary>Inventory only: direct, native Gen5 base-form encounters.
/// This is a coverage denominator, not a declaration of solver support.</summary>
[Trait("Category", "LongRunning")]
public static class Gen5NativeWildConstraintAuditInventory
{
    [Fact]
    public static void BaseFormDirectEncounterCoverage()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        TestUtil.InitializePKHeXEnvironment();
        var allWild = new HashSet<ushort>();
        var allStatic = new HashSet<ushort>();
        foreach (var version in new[] { GameVersion.B, GameVersion.W, GameVersion.B2, GameVersion.W2 })
        {
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            var wild = new HashSet<ushort>();
            var statics = new HashSet<ushort>();
            var grotto = new HashSet<ushort>();
            var otherStatic = new HashSet<ushort>();
            int wildRecords = 0, staticRecords = 0;
            for (ushort species = 1; species <= 649; species++)
            {
                var search = new PK5 { Species = species, Form = 0, Version = version, CurrentLevel = 100 };
                var direct = EncounterMovesetGenerator.GenerateEncounters(search, trainer, ReadOnlyMemory<ushort>.Empty, version)
                    .Where(e => e.Species == species && e.Form == 0).ToArray();
                var ordinaryWild = direct.OfType<EncounterSlot5>().Where(e => e.Version == version &&
                    !e.IsHiddenGrotto && e.Ability == AbilityPermission.Any12 && e.Shiny == Shiny.Random).ToArray();
                var ordinaryStatic = direct.OfType<EncounterStatic5>().Where(e =>
                    e.IsWildCorrelationPID && !e.IsEgg && !e.IsRoaming && e.FixedBall == Ball.None &&
                    e.Gender == FixedGenderUtil.GenderRandom && e.Ability == AbilityPermission.Any12).ToArray();
                if (ordinaryWild.Length != 0) wild.Add(species);
                if (ordinaryStatic.Length != 0) statics.Add(species);
                if (direct.OfType<EncounterSlot5>().Any(e => e.Version == version && e.IsHiddenGrotto)) grotto.Add(species);
                if (direct.OfType<EncounterStatic5>().Except(ordinaryStatic).Any()) otherStatic.Add(species);
                wildRecords += ordinaryWild.Length;
                staticRecords += ordinaryStatic.Length;
                if (ordinaryWild.Length == 0 && ordinaryStatic.Length == 0)
                    continue;
                var ratio = PersonalTable.B2W2[species].Gender;
                Console.WriteLine($"GEN5_COVERAGE,{version},{species},0,{ratio},{ordinaryWild.Length},{ordinaryStatic.Length}");
            }
            wild.Should().Contain(new ushort[] { 504, 506 });
            statics.Should().Contain(new ushort[] { 590, 591, 637 });
            allWild.UnionWith(wild);
            allStatic.UnionWith(statics);
            Console.WriteLine($"GEN5_COVERAGE_SUMMARY,{version},wildSpecies={wild.Count},wildRecords={wildRecords},staticSpecies={statics.Count},staticRecords={staticRecords},grottoSpecies={grotto.Count},otherStaticSpecies={otherStatic.Count}");
        }
        Console.WriteLine($"GEN5_COVERAGE_UNION,wildSpecies={allWild.Count},staticSpecies={allStatic.Count},eitherSpecies={allWild.Union(allStatic).Count()}");
        allWild.Should().Contain(new ushort[] { 504, 506 });
        allStatic.Should().Contain(new ushort[] { 590, 591, 637 });
    }
}
