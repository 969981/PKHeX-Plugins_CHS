using System;
using System.Collections.Generic;
using System.Linq;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// Helpers for preparing Showdown imports and surfacing actionable diagnostics.
/// </summary>
public static class ShowdownImportSupport
{
    // Some Core versions require the species line to be the first input line.
    public static ShowdownSet ParseSet(string text) => new(text.Trim());

    public static ShowdownSet ParseSet(IEnumerable<string> lines) =>
        new(lines.SkipWhile(string.IsNullOrWhiteSpace));

    public static ShowdownImportPreparationResult Prepare(IReadOnlyList<ShowdownSet> sets, byte generation)
    {
        var regens = new List<RegenTemplate>(sets.Count);
        var issues = new List<ShowdownImportParseIssue>();

        for (int i = 0; i < sets.Count; i++)
        {
            var set = sets[i];
            var regen = new RegenTemplate(set, generation);
            regens.Add(regen);

            var blocking = GetBlockingInvalidLines(set);
            if (blocking.Length == 0)
                continue;

            issues.Add(new ShowdownImportParseIssue(i, GetSetSummary(set, i), blocking));
        }

        return new ShowdownImportPreparationResult(regens, issues);
    }

    public static BattleTemplateParseError[] GetBlockingInvalidLines(ShowdownSet set) =>
        [.. set.InvalidLines.Where(z => z.Type != BattleTemplateParseErrorType.HiddenPowerIncompatibleIVs)];

    private static string GetSetSummary(ShowdownSet set, int index)
    {
        if (set.Species != 0)
        {
            var species = GameInfo.Strings.Species;
            if (set.Species < species.Count)
                return $"{index + 1}. {species[set.Species]}";
        }

        var firstLine = set.Text
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault();
        return firstLine is null ? $"{index + 1}. Set" : $"{index + 1}. {firstLine}";
    }
}

public sealed record ShowdownImportPreparationResult(
    IReadOnlyList<RegenTemplate> Regens,
    IReadOnlyList<ShowdownImportParseIssue> Issues);

public sealed record ShowdownImportParseIssue(
    int Index,
    string Summary,
    IReadOnlyList<BattleTemplateParseError> Errors);
