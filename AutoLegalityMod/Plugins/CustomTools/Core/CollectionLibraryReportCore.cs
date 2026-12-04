using System;
using System.Collections.Generic;
using System.Text.Json;

namespace AutoModPlugins;

internal sealed record CollectionLibraryReport(int SchemaVersion, DateTimeOffset CreatedUtc,
    CollectionLibrary Library, IReadOnlyList<CollectionFileResult> Files,
    IReadOnlyList<LibraryDuplicateGroup> ExactDuplicates, IReadOnlyList<LibraryDuplicateGroup> RepeatedVariants,
    CollectionTarget? Target = null, CollectionCoverage? LegalCoverage = null, CollectionCoverage? InventoryCoverage = null, CollectionEvidenceAudit? EvidenceAudit = null);

internal static class CollectionLibraryReportCore
{
    internal static CollectionLibraryReport Create(CollectionFileImport import, CollectionTarget? target = null)
    {
        var normalized = target is null ? null : CollectionTargetCore.Normalize(target);
        var library = import.Library;
        return new(1, DateTimeOffset.UtcNow, library, import.Files,
            CollectionLibraryCore.ExactDuplicates(library), CollectionLibraryCore.RepeatedVariants(library),
            normalized, normalized is null ? null : CollectionLibraryCore.Coverage(library, normalized.Entries),
            normalized is null ? null : CollectionLibraryCore.Coverage(library, normalized.Entries, false),
            normalized is null ? null : CollectionEvidenceCore.Audit(library, normalized));
    }

    internal static string ToJson(CollectionLibraryReport report) =>
        JsonSerializer.Serialize(report, BatchPresetCore.Options);
}
