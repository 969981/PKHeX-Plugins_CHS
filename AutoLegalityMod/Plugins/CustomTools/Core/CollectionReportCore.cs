using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoModPlugins;

internal sealed record CollectionReport(int SchemaVersion, DateTimeOffset CreatedUtc, CollectionIndex Index,
    IReadOnlyList<CollectionDuplicateGroup> ExactDuplicates, IReadOnlyList<CollectionDuplicateGroup> RepeatedVariants,
    CollectionTarget? Target = null, CollectionCoverage? LegalCoverage = null, CollectionCoverage? InventoryCoverage = null, CollectionEvidenceAudit? EvidenceAudit = null);

internal static class CollectionReportCore
{
    internal static CollectionReport Create(CollectionIndex index) =>
        new(1, DateTimeOffset.UtcNow, index, CollectionCore.ExactDuplicates(index),
            CollectionCore.RepeatedVariants(index));

    internal static CollectionReport WithTarget(CollectionReport report, CollectionTarget target, CollectionCatalog? policy = null)
    {
        var normalized = CollectionTargetCore.Normalize(target);
        return report with { Target = normalized,
            LegalCoverage = CollectionCore.Coverage(report.Index, normalized.Entries),
            InventoryCoverage = CollectionCore.Coverage(report.Index, normalized.Entries, false),
            EvidenceAudit = CollectionEvidenceCore.Audit(report.Index, normalized, policy) };
    }

    // Inventory contains trainer names and IDs. Export is caller-initiated only.
    internal static string ToJson(CollectionReport report) => JsonSerializer.Serialize(report,
        new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
        });
}
