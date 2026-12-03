using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace AutoModPlugins;

internal sealed record CollectionEvidenceWitness(CollectionLocation Location, string Game,
    string? StorageFormat, CollectionKey ActualKey, string DataHash, CollectionEncounterEvidence Encounter);
internal sealed record CollectionEvidenceRow(CollectionKey Target, int VerifiedSamples,
    CollectionEvidenceWitness? Witness, bool? ShinyPolicyLocked);
internal sealed record CollectionEvidenceAudit(string? PolicyGame, IReadOnlyList<CollectionEvidenceRow> Rows)
{
    public int Verified => Rows.Count(z => z.VerifiedSamples > 0);
    public int Unverified => Rows.Count - Verified;
    public int PolicyLocked => Rows.Count(z => z.ShinyPolicyLocked == true);
    public int PolicyLockedWithSample => Rows.Count(z => z.ShinyPolicyLocked == true && z.VerifiedSamples > 0);
}

// A witness is a PKHeX-accepted sample in its recorded storage game, not
// proof of official provenance, universal transferability or impossibility.
internal static class CollectionEvidenceCore
{
    private static bool HasEvidence(CollectionEntry entry) =>
        CollectionCore.IsUsable(entry) && entry.Legality == CollectionLegality.Valid &&
        entry.EncounterEvidence is not null;

    internal static CollectionEvidenceAudit Audit(CollectionLibrary library, CollectionTarget target,
        CollectionCatalog? policy = null, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        token.ThrowIfCancellationRequested();
        var normalized = CollectionTargetCore.Normalize(target);
        var requested = normalized.Entries.ToHashSet();
        var games = library.Sources.ToDictionary(z => z.SourceId, z => z.Index.Game, StringComparer.Ordinal);
        var matches = new Dictionary<CollectionKey, (int Count, CollectionEvidenceWitness Witness)>();
        foreach (var item in library.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (!HasEvidence(item.Entry))
                continue;
            var key = item.Entry.Key;
            var projections = new HashSet<CollectionKey>
            {
                key, key with { Alpha = null }, key with { FormArgument = null },
                key with { Alpha = null, FormArgument = null }
            };
            foreach (var projection in projections)
            {
                if (!requested.Contains(projection))
                    continue;
                if (matches.TryGetValue(projection, out var previous))
                    matches[projection] = (previous.Count + 1, previous.Witness);
                else
                    matches.Add(projection, (1, new(item.Location, games[item.Location.SourceId],
                        item.StorageFormat, key, item.Entry.DataHash, item.Entry.EncounterEvidence!)));
            }
        }

        var policyByForm = policy?.StructuralTargets
            .GroupBy(z => (z.Species, z.Form))
            .ToDictionary(g => g.Key, g => g.All(z => z.ShinyPolicyLocked));
        var rows = new List<CollectionEvidenceRow>(normalized.Entries.Count);
        foreach (var key in normalized.Entries)
        {
            token.ThrowIfCancellationRequested();
            bool? locked = key.Shiny && policyByForm is not null &&
                policyByForm.TryGetValue((key.Species, key.Form), out var known) ? known : null;
            if (matches.TryGetValue(key, out var match))
                rows.Add(new(key, match.Count, match.Witness, locked));
            else
                rows.Add(new(key, 0, null, locked));
        }
        return new(policy?.Game, rows.AsReadOnly());
    }

    internal static CollectionEvidenceAudit Audit(CollectionIndex index, CollectionTarget target,
        CollectionCatalog? policy = null, CancellationToken token = default) =>
        Audit(CollectionLibraryCore.Build([new("active", "Active save", index)], token), target, policy, token);

    internal static CollectionTarget CreateObservedTarget(CollectionLibrary library, string name)
    {
        // Only actual scanned keys; no inferred alpha/shiny or form variants.
        var keys = library.Entries.Where(z => HasEvidence(z.Entry)).Select(z => z.Entry.Key)
            .Distinct().ToArray();
        return CollectionTargetCore.Normalize(new(2, name,
            "Observed PKHeX-valid samples only; not proof of official provenance, HOME transferability or complete availability.",
            keys));
    }
}
