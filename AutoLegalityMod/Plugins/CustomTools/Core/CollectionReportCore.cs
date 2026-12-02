using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoModPlugins;

internal sealed record CollectionReport(int SchemaVersion, DateTimeOffset CreatedUtc, CollectionIndex Index,
    IReadOnlyList<CollectionDuplicateGroup> ExactDuplicates, IReadOnlyList<CollectionDuplicateGroup> RepeatedVariants);

internal static class CollectionReportCore
{
    internal static CollectionReport Create(CollectionIndex index) =>
        new(1, DateTimeOffset.UtcNow, index, CollectionCore.ExactDuplicates(index),
            CollectionCore.RepeatedVariants(index));

    // Inventory contains trainer names and IDs. Export is caller-initiated only.
    internal static string ToJson(CollectionReport report) => JsonSerializer.Serialize(report,
        new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
        });
}
