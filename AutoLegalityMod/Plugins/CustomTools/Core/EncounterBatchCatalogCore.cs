using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

internal sealed record EncounterBatchCatalog(int SchemaVersion, IReadOnlyList<GameVersion> Games,
    int RequestedQueries, int UnsupportedQueries, int UnprocessedQueries,
    IReadOnlyList<EncounterCatalogResult> Results)
{
    public int CandidateCount => Results.Sum(z => z.Count);
    public int TruncatedQueries => Results.Count(z => z.Truncated);
    public bool Complete => UnprocessedQueries == 0 && TruncatedQueries == 0;
}

// Native queries are grouped by destination game/species/form, deliberately
// not by shiny, decoration or alpha request. Those require separate proof.
// All calls remain sequential because the Core encounter priority is global.
internal static class EncounterBatchCatalogCore
{
    internal const int MaxGames = 64;
    internal const int MaxQueries = 32768;
    internal const int MaxTotalCandidates = 250000;
    internal const int MaxExportTotalCandidates = 1000000;

    internal static EncounterBatchCatalog Build(IReadOnlyList<SaveFile> games,
        CollectionTarget? target, CancellationToken token, int candidateBudget = MaxTotalCandidates,
        IProgress<int>? progress = null, bool offlineExport = false)
    {
        ArgumentNullException.ThrowIfNull(games);
        token.ThrowIfCancellationRequested();
        if (games.Count is < 1 or > MaxGames)
            throw new ArgumentException("Invalid number of game contexts.", nameof(games));
        if (candidateBudget < 1 || candidateBudget > (offlineExport ? MaxExportTotalCandidates : MaxTotalCandidates))
            throw new ArgumentOutOfRangeException(nameof(candidateBudget));
        var keys = target is null ? null : CollectionTargetCore.Normalize(target).Entries
            .Select(z => (z.Species, z.Form)).Distinct().OrderBy(z => z.Species).ThenBy(z => z.Form).ToArray();
        var versions = new HashSet<GameVersion>();
        var work = new List<(SaveFile Save, CollectionKey Key)>();
        int requested = 0, unsupported = 0;
        foreach (var save in games)
        {
            token.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(save);
            if (!save.Version.IsValidSavedVersion() || !versions.Add(save.Version))
                throw new ArgumentException("Game contexts must have distinct concrete versions.", nameof(games));
            var pairs = keys ?? ModLogic.GetLivingDexStructuralTargets(save, token)
                .Select(z => (z.Species, z.Form)).Distinct().OrderBy(z => z.Species).ThenBy(z => z.Form).ToArray();
            foreach (var pair in pairs)
            {
                token.ThrowIfCancellationRequested();
                if (++requested > MaxQueries)
                    throw new ArgumentException("Query count exceeds the batch limit.", nameof(games));
                if (pair.Species > save.Personal.MaxSpeciesID || !save.Personal.IsPresentInGame(pair.Species, pair.Form))
                {
                    unsupported++;
                    continue;
                }
                work.Add((save, new(pair.Species, pair.Form, false)));
            }
        }
        var results = new List<EncounterCatalogResult>();
        int remaining = candidateBudget;
        foreach (var (save, key) in work)
        {
            token.ThrowIfCancellationRequested();
            if (remaining == 0)
                break;
            var result = EncounterCatalogCore.Query(save, key, token, Math.Min(remaining, offlineExport ? EncounterCatalogCore.MaxExportCandidates : EncounterCatalogCore.MaxCandidates));
            results.Add(result);
            remaining -= result.Count;
            progress?.Report(results.Count);
        }
        token.ThrowIfCancellationRequested();
        return new(1, Array.AsReadOnly(games.Select(z => z.Version).ToArray()),
            requested, unsupported, work.Count - results.Count, results.AsReadOnly());
    }
}
