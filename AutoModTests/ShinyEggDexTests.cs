using System.Linq;
using System.Collections.Generic;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Trait("Category", "LongRunning")]
public static class ShinyEggDexTests
{
    static ShinyEggDexTests() => TestUtil.InitializePKHeXEnvironment();

    [Fact]
    public static void VerifyShinyEggDex_SWSH() => VerifyShinyEggDex(GameVersion.SW);

    [Fact]
    public static void VerifyShinyEggDex_BDSP() => VerifyShinyEggDex(GameVersion.BD);

    [Fact]
    public static void VerifyShinyEggDex_SV() => VerifyShinyEggDex(GameVersion.SL);

    private static void VerifyShinyEggDex(GameVersion game)
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.Timeout = 99999;
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;

        var sav = BlankSaveFile.Get(game, "ALMUT");
        TrainerSettings.Register(sav);
        var trainer = TrainerSettings.GetSavedTrainerData(game);

        var personal = GameData.GetPersonal(game);
        var errors = new List<string>();
        int count = 0;

        for (int id = 1; id <= personal.MaxSpeciesID; id++)
        {
            var s = (Species)id;
            if (!personal.IsSpeciesInGame((ushort)s))
                continue;

            // Manaphy Egg is Shiny Locked (Ranger Event). 
            if (s == Species.Manaphy)
                continue;

            // Try to generate a Shiny Egg
            var set = new ShowdownSet($"{s}\nShiny: Yes");
            var pk = trainer.GenerateEgg(new RegenTemplate(set), out var result);

            // If it cannot be generated, we skip it.
            if (result != LegalizationResult.Regenerated)
                continue;

            count++;
            
            // Check legality
            var la = new LegalityAnalysis(pk);
            if (!la.Valid || !pk.IsShiny || !pk.IsEgg)
            {
                var msg = $"Species: {s} | Valid: {la.Valid} | Shiny: {pk.IsShiny} | IsEgg: {pk.IsEgg} | Report: {la.Report(false)}";
                errors.Add(msg);
                System.Diagnostics.Debug.WriteLine(msg);
            }
        }

        // Write log if there are errors, or just to verify coverage
        var fileName = $"shiny_egg_debug_{game}.txt";
        if (errors.Count != 0)
        {
            var logContent = new System.Collections.Generic.List<string>(errors);
            logContent.Insert(0, $"Failed {errors.Count} species for {game}. Generated {count} total.");
            System.IO.File.WriteAllLines(fileName, logContent);
        }
        else
        {
             // Optional: Write success file
             // System.IO.File.WriteAllText(fileName, $"Generated {count} shiny eggs for {game}. All Legal.");
        }

        errors.Should().BeEmpty($"All generated shiny eggs for {game} should be legal. Checked {count} species. See {fileName} if failed.");
        count.Should().BeGreaterThan(10, $"Should have generated at least some shiny eggs for {game}");
    }
}
