using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PKHeX.Core;

namespace AutoModPlugins;

// A preset stores configuration, never a mutable save, PKM or transaction snapshot.
// Null box range means all boxes in the target save; explicit ranges are zero-based.
internal sealed record BatchPresetScope(int? FirstBox = null, int? LastBox = null,
    BatchShinyFilter Shiny = BatchShinyFilter.Any, int Species = 0, bool SkipEggs = false,
    BatchLegalityFilter Legality = BatchLegalityFilter.Any);

internal sealed record BatchPreset(int SchemaVersion, string Name, string OperationId,
    BatchOperationParameters Parameters, BatchPresetScope Scope);

internal static class BatchPresetCore
{
    internal const int CurrentVersion = 1;
    internal const int MaxJsonLength = 65536;
    internal static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 16,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    // Explicit defaults: no relaxed historical RNG mode or identity edits.
    internal static BatchPreset CreateDefault(BatchOperationDefinition operation, DateOnly today)
    {
        if (operation.RequiresExplicitPreset)
            throw new ArgumentException("Operation requires explicit trainer identity.", nameof(operation));
        var parameters = operation.AttributeParameters switch
        {
            AttributeParameterKind.Shiny => new BatchOperationParameters(Shiny: true, SearchMode: AttributeSearchMode.Exact),
            AttributeParameterKind.HistoricalNature => new BatchOperationParameters(Nature: Nature.Adamant, SearchMode: AttributeSearchMode.Exact),
            AttributeParameterKind.Ability => new BatchOperationParameters(AbilityIndex: 0),
            AttributeParameterKind.HyperTraining => new BatchOperationParameters(PreserveLowAttackSpeed: true),
            _ => operation.RequiresDateRange ? new BatchOperationParameters(today, today) : new BatchOperationParameters(),
        };
        return new(CurrentVersion, operation.DisplayName, operation.Id, parameters, new());
    }

    internal static System.Collections.Generic.IReadOnlyList<BatchPreset> BuiltIn { get; } =
        Array.AsReadOnly(new BatchPreset[]
        {
            new(CurrentVersion, "合法非蛋：推荐招式", BatchOperationRegistry.RecommendedMoves,
                new(), new(SkipEggs: true, Legality: BatchLegalityFilter.Valid)),
            new(CurrentVersion, "合法非蛋：智能努力值", BatchOperationRegistry.SmartStats,
                new(), new(SkipEggs: true, Legality: BatchLegalityFilter.Valid)),
            new(CurrentVersion, "闪光图鉴：推荐IV与努力值", BatchOperationRegistry.SmartStatsWithIVs,
                new(), new(Shiny: BatchShinyFilter.Shiny, SkipEggs: true, Legality: BatchLegalityFilter.Valid)),
            new(CurrentVersion, "合法非蛋：极限训练（保留低攻低速）", BatchOperationRegistry.HyperTraining,
                new(PreserveLowAttackSpeed: true), new(SkipEggs: true, Legality: BatchLegalityFilter.Valid)),
            new(CurrentVersion, "仅修复非法个体", BatchOperationRegistry.Legalize,
                new(), new(Legality: BatchLegalityFilter.Invalid)),
        });

    internal static BatchOperationDefinition Validate(BatchPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        if (preset.SchemaVersion != CurrentVersion)
            throw new NotSupportedException($"Unsupported preset schema: {preset.SchemaVersion}");
        if (string.IsNullOrWhiteSpace(preset.Name) || preset.Name.Length > 128 ||
            string.IsNullOrWhiteSpace(preset.OperationId) || preset.Parameters is null || preset.Scope is null)
            throw new ArgumentException("Invalid preset metadata.", nameof(preset));
        var definition = BatchOperationRegistry.Get(preset.OperationId);
        definition.ValidateParameters(preset.Parameters);
        var scope = preset.Scope;
        if (scope.FirstBox.HasValue != scope.LastBox.HasValue ||
            scope.FirstBox is < 0 || scope.LastBox is < 0 ||
            scope.FirstBox > scope.LastBox || scope.Species is < 0 or > ushort.MaxValue ||
            !Enum.IsDefined(scope.Shiny) || !Enum.IsDefined(scope.Legality))
            throw new ArgumentException("Invalid preset scope.", nameof(preset));
        return definition;
    }

    internal static string Serialize(BatchPreset preset)
    {
        Validate(preset);
        return JsonSerializer.Serialize(preset, Options);
    }

    internal static BatchPreset Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > MaxJsonLength)
            throw new ArgumentException("Preset exceeds size limit.", nameof(json));
        // Reject duplicate object members rather than silently taking the last value.
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        RejectDuplicateMembers(document.RootElement);
        var preset = JsonSerializer.Deserialize<BatchPreset>(json, Options)
            ?? throw new JsonException("Missing preset.");
        Validate(preset);
        return preset;
    }

    internal static void RejectDuplicateMembers(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                    throw new JsonException("Duplicate preset property: " + property.Name);
                RejectDuplicateMembers(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray())
                RejectDuplicateMembers(item);
    }

    internal static BatchScope ResolveScope(BatchPresetScope scope, SaveFile save)
    {
        int first = scope.FirstBox ?? 0;
        int last = scope.LastBox ?? (save.BoxCount - 1);
        if (save.BoxCount <= 0 || save.BoxSlotCount <= 0 || first < 0 || last < first || last >= save.BoxCount)
            throw new ArgumentOutOfRangeException(nameof(scope), "Preset box range does not fit target save.");
        return new(first, last, save.BoxSlotCount, scope.Shiny, scope.Species, scope.SkipEggs, scope.Legality);
    }

    // Only produces a preview plan. A caller must explicitly confirm and commit.
    internal static BatchPlan Prepare(BatchPreset preset, SaveFile snapshot,
        CancellationToken token, IProgress<int>? progress = null)
    {
        var definition = Validate(preset);
        var scope = ResolveScope(preset.Scope, snapshot);
        return definition.Prepare(snapshot, preset.Parameters, token, progress, scope.Includes);
    }
}
