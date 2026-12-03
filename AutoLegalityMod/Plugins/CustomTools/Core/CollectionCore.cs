using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using PKHeX.Core;

namespace AutoModPlugins;

internal enum CollectionLegality { NotChecked, Valid, Invalid, BadChecksum }
// Null optional dimensions are wildcards in targets, unknown/not applicable in inventory.
internal sealed record CollectionKey(ushort Species, byte Form, bool Shiny, uint? FormArgument = null, bool? Alpha = null)
{
    internal string GroupKey => $"{Species}:{Form}:{(Shiny ? 1 : 0)}:{FormArgument?.ToString() ?? "-"}:{(Alpha is null ? "-" : Alpha.Value ? "1" : "0")}";
}
internal sealed record CollectionTrainer(string OT, ushort TID16, ushort SID16, byte Gender, int Language);
internal sealed record CollectionEncounterEvidence(string EncounterType, ushort Species, byte Form,
    GameVersion Version, bool? FixedTrainer, bool? EncounterAlpha, bool? AlphaMark);
internal sealed record CollectionEntry(int Index, int Box, int Slot, CollectionKey Key,
    CollectionTrainer Trainer, GameVersion Origin, bool IsEgg, bool Protected, CollectionLegality Legality,
    string DataHash, CollectionEncounterEvidence? EncounterEvidence = null);
internal sealed record CollectionDuplicateGroup(string Key, IReadOnlyList<int> Indices, int ProtectedCount);
internal sealed record CollectionCoverage(int ExpectedCount, int PresentCount, IReadOnlyList<CollectionKey> Missing);
internal sealed record CollectionIndex(string Game, int Capacity, IReadOnlyList<CollectionEntry> Entries, string? StorageFormat = null)
{
    public int Occupied => Entries.Count;
    public int Eggs => Entries.Count(z => z.IsEgg);
    public int Protected => Entries.Count(z => z.Protected);
    public int UniqueSpecies => Entries.Where(CollectionCore.IsUsable).Select(z => z.Key.Species).Distinct().Count();
    public int UniqueForms => Entries.Where(CollectionCore.IsUsable).Select(z => (z.Key.Species, z.Key.Form)).Distinct().Count();
    public int UniqueVariants => Entries.Where(CollectionCore.IsUsable).Select(z => z.Key).Distinct().Count();
    public int Valid => Entries.Count(z => z.Legality == CollectionLegality.Valid);
    public int Invalid => Entries.Count(z => z.Legality == CollectionLegality.Invalid);
    public int BadChecksum => Entries.Count(z => z.Legality == CollectionLegality.BadChecksum);
    public int NotChecked => Entries.Count(z => z.Legality == CollectionLegality.NotChecked);
    public int Empty => Capacity - Occupied;
}

// Read-only inventory. No PKM or save references escape the scan. Grouping
// by collection key is NOT proof of cloning; exact data hashes are separate.
internal static class CollectionCore
{
    internal static bool IsUsable(CollectionEntry entry) =>
        !entry.IsEgg && entry.Legality != CollectionLegality.BadChecksum;

    internal static CollectionKey GetKey(PKM pk)
    {
        // Most form arguments are evolution counters or timers, not collectible
        // identity. Only audited Alcremie decoration is included here.
        uint? argument = pk.Species == (ushort)Species.Alcremie && pk is IFormArgument fa
            ? fa.FormArgument : null;
        bool? alpha = pk is IAlphaReadOnly a ? a.IsAlpha : null;
        return new(pk.Species, pk.Form, pk.IsShiny, argument, alpha);
    }

    internal static CollectionIndex Scan(SaveFile snapshot, bool checkLegality,
        CancellationToken token, IProgress<int>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        token.ThrowIfCancellationRequested();
        int capacity = checked(snapshot.BoxCount * snapshot.BoxSlotCount);
        var entries = new List<CollectionEntry>();
        for (int i = 0; i < capacity; i++)
        {
            token.ThrowIfCancellationRequested();
            if ((i & 15) == 0)
                progress?.Report(i);
            var pk = snapshot.GetBoxSlotAtIndex(i);
            if (pk.Species == 0)
                continue;
            bool checksum = pk.ChecksumValid;
            var analysis = checksum && checkLegality ? new LegalityAnalysis(pk) : null;
            var legality = !checksum ? CollectionLegality.BadChecksum :
                analysis is null ? CollectionLegality.NotChecked :
                analysis.Valid ? CollectionLegality.Valid : CollectionLegality.Invalid;
            CollectionEncounterEvidence? evidence = null;
            if (analysis is { Valid: true } && !pk.IsEgg)
            {
                var encounter = analysis.EncounterOriginal;
                evidence = new(encounter.GetType().Name, encounter.Species, encounter.Form,
                    encounter.Version,
                    encounter is IFixedTrainer fixedTrainer ? fixedTrainer.IsFixedTrainer : null,
                    encounter is IAlphaReadOnly alpha ? alpha.IsAlpha : null,
                    pk is IRibbonSetMark9 mark ? mark.RibbonMarkAlpha : null);
            }
            entries.Add(new(i, i / snapshot.BoxSlotCount + 1, i % snapshot.BoxSlotCount + 1,
                GetKey(pk),
                new(pk.OriginalTrainerName, pk.TID16, pk.SID16, pk.OriginalTrainerGender, pk.Language),
                pk.Version, pk.IsEgg, snapshot.IsBoxSlotOverwriteProtected(i), legality,
                Convert.ToHexString(SHA256.HashData(pk.Data)), evidence));
        }
        token.ThrowIfCancellationRequested();
        progress?.Report(capacity);
        return new(snapshot.Version.ToString(), capacity, entries.AsReadOnly(), snapshot.PKMType.Name);
    }

    internal static IReadOnlyList<CollectionDuplicateGroup> ExactDuplicates(CollectionIndex index) =>
        GroupDuplicates(index.Entries.Where(z => z.Legality != CollectionLegality.BadChecksum), z => z.DataHash);

    internal static IReadOnlyList<CollectionDuplicateGroup> RepeatedVariants(CollectionIndex index) =>
        GroupDuplicates(index.Entries.Where(IsUsable), z => z.Key.GroupKey);

    private static IReadOnlyList<CollectionDuplicateGroup> GroupDuplicates(
        IEnumerable<CollectionEntry> entries, Func<CollectionEntry, string> key) =>
        Array.AsReadOnly(entries.GroupBy(key, StringComparer.Ordinal)
            .Where(g => g.Count() > 1).OrderBy(g => g.Min(z => z.Index))
            .Select(g => new CollectionDuplicateGroup(g.Key,
                Array.AsReadOnly(g.Select(z => z.Index).OrderBy(z => z).ToArray()),
                g.Count(z => z.Protected))).ToArray());

    // Explicit caller-supplied target catalog, not the National Dex or a guess
    // at format support. Unchecked entries never satisfy a legal-only target.
    internal static CollectionCoverage Coverage(CollectionIndex index,
        IEnumerable<CollectionKey> expected, bool legalOnly = true)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var target = expected.Distinct().OrderBy(z => z.Species).ThenBy(z => z.Form).ThenBy(z => z.Shiny).ThenBy(z => z.FormArgument).ThenBy(z => z.Alpha).ToArray();
        if (target.Any(z => z.Species == 0))
            throw new ArgumentException("Species zero is not a collection target.", nameof(expected));
        var present = new HashSet<CollectionKey>();
        foreach (var entry in index.Entries.Where(z => IsUsable(z) && (!legalOnly || z.Legality == CollectionLegality.Valid)))
        {
            var key = entry.Key;
            present.Add(key);
            present.Add(key with { Alpha = null });
            present.Add(key with { FormArgument = null });
            present.Add(key with { Alpha = null, FormArgument = null });
        }
        var missing = target.Where(z => !present.Contains(z)).ToArray();
        return new(target.Length, target.Length - missing.Length, Array.AsReadOnly(missing));
    }
}
