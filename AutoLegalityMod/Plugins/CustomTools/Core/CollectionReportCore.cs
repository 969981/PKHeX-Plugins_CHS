using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoModPlugins;

internal sealed record CollectionReport(int SchemaVersion, DateTimeOffset CreatedUtc, CollectionIndex Index,
    IReadOnlyList<CollectionDuplicateGroup> ExactDuplicates, IReadOnlyList<CollectionDuplicateGroup> RepeatedVariants,
    CollectionTarget? Target = null, CollectionCoverage? LegalCoverage = null, CollectionCoverage? InventoryCoverage = null);

internal static class CollectionReportCore
{
    internal static CollectionReport Create(CollectionIndex index) =>
        new(1, DateTimeOffset.UtcNow, index, CollectionCore.ExactDuplicates(index),
            CollectionCore.RepeatedVariants(index));

    internal static CollectionReport WithTarget(CollectionReport report, CollectionTarget target)
    {
        var normalized = CollectionTargetCore.Normalize(target);
        return report with { Target = normalized,
            LegalCoverage = CollectionCore.Coverage(report.Index, normalized.Entries),
            InventoryCoverage = CollectionCore.Coverage(report.Index, normalized.Entries, false) };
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
