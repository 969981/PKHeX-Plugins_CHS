using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AutoModPlugins;
using FluentAssertions;
using PKHeX.Core;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

[Trait("Category", "LongRunning")]
public class RibbonBatchExternalSaveDiagnosticTests
{
    private readonly ITestOutputHelper _output;

    public RibbonBatchExternalSaveDiagnosticTests(ITestOutputHelper output)
    {
        _output = output;
        TestUtil.InitializePKHeXEnvironment();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SwordShieldRibbonBatchProfile_ShouldPreserveLegality_ForTrackedAndTrackerClearedVariants(bool resetCurrentMovesForBattleVersion)
    {
        var path = GetSwordShieldSavePath();
        File.Exists(path).Should().BeTrue($"external Sword/Shield save should exist at {path}");
        SaveUtil.TryGetSaveFile(path, out var save).Should().BeTrue($"save should be readable: {path}");
        save.Should().BeAssignableTo<SaveFile>();

        var sav = (SaveFile)save!;
        sav.Version.Should().BeOneOf(GameVersion.SW, GameVersion.SH);

        var options = new CustomTools.RibbonBatchOptions(
            MaximizeRibbonPrerequisites: true,
            SetBattleVersionForSWSH: true,
            ResetCurrentMovesForBattleVersion: resetCurrentMovesForBattleVersion);

        var failures = new List<string>();
        var scanned = 0;
        var variants = 0;

        for (int box = 0; box < sav.BoxCount; box++)
        {
            var data = sav.GetBoxData(box);
            var boxName = sav is IBoxDetailNameRead names ? names.GetBoxName(box) : $"Box {box + 1}";
            for (int slot = 0; slot < data.Length; slot++)
            {
                var pk = data[slot];
                if (pk.Species == 0)
                    continue;

                var legalityBefore = new LegalityAnalysis(pk);
                if (!legalityBefore.Valid)
                    continue;

                scanned++;

                foreach (var variant in GetVariants(pk, sav))
                {
                    variants++;
                    var result = CustomTools.ApplyRibbonBatchProfile(variant.Pokemon, sav, options);
                    var legalityAfter = new LegalityAnalysis(result);
                    if (legalityAfter.Valid)
                        continue;

                    failures.Add(
                        $"[{variant.Label}] {boxName}#{slot + 1} {(Species)pk.Species} " +
                        $"Before(BV={GetBattleVersion(pk)},Moves={FormatMoves(pk)}) -> " +
                        $"After(BV={GetBattleVersion(result)},Moves={FormatMoves(result)})" +
                        Environment.NewLine +
                        legalityAfter.Report(verbose: true));
                }
            }
        }

        _output.WriteLine($"Save={path}");
        _output.WriteLine($"ResetCurrentMovesForBattleVersion={resetCurrentMovesForBattleVersion}");
        _output.WriteLine($"Scanned legal originals={scanned}, tested variants={variants}, regressions={failures.Count}");

        foreach (var failure in failures.Take(20))
            _output.WriteLine(failure);

        scanned.Should().BeGreaterThan(0);
        failures.Should().BeEmpty("batch full-ribbon processing should not turn previously legal Sword/Shield save Pokemon illegal");
    }

    private static IEnumerable<(string Label, PKM Pokemon)> GetVariants(PKM original, SaveFile sav)
    {
        yield return ("keep-tracker", original.Clone());

        if (original is not IHomeTrack ht || !ht.HasTracker || !CustomTools.CanClearHomeTracker(original, sav))
            yield break;

        var cleared = original.Clone();
        ((IHomeTrack)cleared).Tracker = 0;
        if (new LegalityAnalysis(cleared).Valid)
            yield return ("clear-tracker", cleared);
    }

    private static string GetSwordShieldSavePath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !string.Equals(dir.Name, nameof(AutoModTests), StringComparison.OrdinalIgnoreCase))
            dir = dir.Parent;

        if (dir?.Parent == null)
            throw new DirectoryNotFoundException($"Unable to locate {nameof(AutoModTests)} test root from {AppContext.BaseDirectory}.");

        return Path.Combine(dir.Parent.FullName, "logs", "main");
    }

    private static string FormatMoves(PKM pk)
    {
        var moves = pk.Moves;
        var names = GameInfo.Strings.movelist;
        return string.Join("/", moves.Select(m => m == 0 ? "-" : names[m]));
    }

    private static GameVersion GetBattleVersion(PKM pk) => pk is IBattleVersion battle ? battle.BattleVersion : 0;
}
