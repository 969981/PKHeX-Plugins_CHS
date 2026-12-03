using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PKHeX.Core;

namespace AutoModPlugins;

internal sealed record CollectionSource(string SourceId, string Label, CollectionIndex Index);
internal sealed record CollectionLocation(string SourceId, int Index, int Box, int Slot);
internal sealed record LibraryEntry(CollectionLocation Location, string? StorageFormat, CollectionEntry Entry);
internal sealed record LibraryDuplicateGroup(string Key, IReadOnlyList<CollectionLocation> Locations, int ProtectedCount);
internal sealed record CollectionLibrary(IReadOnlyList<CollectionSource> Sources, IReadOnlyList<LibraryEntry> Entries)
{
    public int Occupied => Entries.Count;
    public long Capacity => Sources.Sum(z => (long)z.Index.Capacity);
    public int UniqueVariants => Entries.Where(z => CollectionCore.IsUsable(z.Entry)).Select(z => z.Entry.Key).Distinct().Count();
    public int Valid => Entries.Count(z => z.Entry.Legality == CollectionLegality.Valid);
    public int Invalid => Entries.Count(z => z.Entry.Legality == CollectionLegality.Invalid);
    public int NotChecked => Entries.Count(z => z.Entry.Legality == CollectionLegality.NotChecked);
    public int BadChecksum => Entries.Count(z => z.Entry.Legality == CollectionLegality.BadChecksum);
}

// Source identity is supplied explicitly by the caller. Two saves with the
// same OT/game are not necessarily the same source. No slot can be addressed
// solely by its numeric index after aggregation.
internal static class CollectionLibraryCore
{
    internal static CollectionLibrary Build(IEnumerable<CollectionSource> sources, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(sources);
        token.ThrowIfCancellationRequested();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var frozen = new List<CollectionSource>();
        var entries = new List<LibraryEntry>();
        foreach (var source in sources)
        {
            token.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(source);
            if (string.IsNullOrWhiteSpace(source.SourceId) || source.SourceId.Length > 128 ||
                string.IsNullOrWhiteSpace(source.Label) || source.Label.Length > 256 ||
                !ids.Add(source.SourceId))
                throw new ArgumentException("Missing or duplicate collection source identity.", nameof(sources));
            ArgumentNullException.ThrowIfNull(source.Index);
            if (source.Index.Capacity < 0)
                throw new ArgumentException("Invalid source capacity.", nameof(sources));
            var seen = new HashSet<int>();
            var rows = new List<CollectionEntry>();
            foreach (var entry in source.Index.Entries)
            {
                token.ThrowIfCancellationRequested();
                if (entry.Index < 0 || entry.Index >= source.Index.Capacity || !seen.Add(entry.Index))
                    throw new ArgumentException("Invalid or repeated source slot.", nameof(sources));
                rows.Add(entry);
                entries.Add(new(new(source.SourceId, entry.Index, entry.Box, entry.Slot),
                    source.Index.StorageFormat, entry));
            }
            frozen.Add(source with { Index = source.Index with { Entries = rows.AsReadOnly() } });
        }
        return new(frozen.AsReadOnly(), entries.AsReadOnly());
    }

    internal static IReadOnlyList<LibraryDuplicateGroup> ExactDuplicates(CollectionLibrary library) =>
        Group(library.Entries.Where(z => !string.IsNullOrWhiteSpace(z.StorageFormat) &&
            z.Entry.Legality != CollectionLegality.BadChecksum),
            z => z.StorageFormat + ":" + z.Entry.DataHash);

    internal static IReadOnlyList<LibraryDuplicateGroup> RepeatedVariants(CollectionLibrary library) =>
        Group(library.Entries.Where(z => CollectionCore.IsUsable(z.Entry)),
            z => $"{z.Entry.Key.Species}:{z.Entry.Key.Form}:{(z.Entry.Key.Shiny ? 1 : 0)}");

    private static IReadOnlyList<LibraryDuplicateGroup> Group(IEnumerable<LibraryEntry> entries,
        Func<LibraryEntry, string> key) =>
        Array.AsReadOnly(entries.GroupBy(key, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new LibraryDuplicateGroup(g.Key,
                Array.AsReadOnly(g.Select(z => z.Location).OrderBy(z => z.SourceId, StringComparer.Ordinal)
                    .ThenBy(z => z.Index).ToArray()),
                g.Count(z => z.Entry.Protected))).ToArray());

    internal static CollectionCoverage Coverage(CollectionLibrary library,
        IEnumerable<CollectionKey> expected, bool legalOnly = true)
    {
        var combined = new CollectionIndex("Library", 0,
            Array.AsReadOnly(library.Entries.Select(z => z.Entry).ToArray()));
        return CollectionCore.Coverage(combined, expected, legalOnly);
    }
}
