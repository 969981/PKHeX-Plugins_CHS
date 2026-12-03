using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace AutoModPlugins;

// Explicit collection target, not a claim that all listed forms/shiny states
// exist in any one game. A catalog producer must establish that separately.
internal sealed record CollectionTarget(int SchemaVersion, string Name, string Source,
    IReadOnlyList<CollectionKey> Entries);

internal static class CollectionTargetCore
{
    internal const int MaxEntries = 32768;
    internal const int MaxJsonLength = 4 * 1024 * 1024;

    internal static CollectionTarget Normalize(CollectionTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.SchemaVersion is not (1 or 2))
            throw new NotSupportedException("Unsupported collection target schema.");
        if (string.IsNullOrWhiteSpace(target.Name) || target.Name.Length > 128 ||
            string.IsNullOrWhiteSpace(target.Source) || target.Source.Length > 256 ||
            target.Entries is null || target.Entries.Count is < 1 or > MaxEntries)
            throw new ArgumentException("Invalid collection target metadata.", nameof(target));
        if (target.Entries.Any(z => z is null || z.Species == 0))
            throw new ArgumentException("Invalid target key.", nameof(target));
        if (target.SchemaVersion == 1 && target.Entries.Any(z => z.FormArgument is not null || z.Alpha is not null))
            throw new ArgumentException("Precise target dimensions require schema 2.", nameof(target));
        if (target.Entries.Any(z => z.FormArgument is not null &&
            (z.Species != (ushort)PKHeX.Core.Species.Alcremie || z.FormArgument > (uint)PKHeX.Core.AlcremieDecoration.Ribbon)))
            throw new ArgumentException("Unsupported collectible form argument.", nameof(target));
        var keys = target.Entries.Distinct().OrderBy(z => z.Species)
            .ThenBy(z => z.Form).ThenBy(z => z.Shiny).ThenBy(z => z.FormArgument).ThenBy(z => z.Alpha).ToArray();
        return target with { Entries = Array.AsReadOnly(keys) };
    }

    internal static string Serialize(CollectionTarget target)
    {
        string json = JsonSerializer.Serialize(Normalize(target), BatchPresetCore.Options);
        if (json.Length > MaxJsonLength)
            throw new ArgumentException("Collection target exceeds size limit.", nameof(target));
        return json;
    }

    internal static CollectionTarget Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > MaxJsonLength)
            throw new ArgumentException("Collection target exceeds size limit.", nameof(json));
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        BatchPresetCore.RejectDuplicateMembers(document.RootElement);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("schemaVersion", out _) ||
            !document.RootElement.TryGetProperty("entries", out var entries) ||
            entries.ValueKind != JsonValueKind.Array)
            throw new JsonException("Missing target schema or entries.");
        if (entries.GetArrayLength() > MaxEntries)
            throw new JsonException("Too many target entries.");
        foreach (var key in entries.EnumerateArray())
            if (key.ValueKind != JsonValueKind.Object || !key.TryGetProperty("species", out _) ||
                !key.TryGetProperty("form", out _) || !key.TryGetProperty("shiny", out _))
                throw new JsonException("Collection keys require species, form and shiny.");
        return Normalize(JsonSerializer.Deserialize<CollectionTarget>(json, BatchPresetCore.Options)
            ?? throw new JsonException("Missing collection target."));
    }
}
