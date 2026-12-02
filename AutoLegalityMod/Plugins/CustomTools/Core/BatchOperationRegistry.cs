using System;
using System.Collections.Generic;
using System.Threading;
using PKHeX.Core;

namespace AutoModPlugins;

internal sealed record BatchOperationParameters(DateOnly? StartDate = null, DateOnly? EndDate = null);

internal sealed record BatchOperationDefinition(
    string Id, string DisplayName, int MinimumFormat, bool RequiresDateRange,
    BatchMutationPolicy MutationPolicy, Func<PKM, SaveFile, BatchOperationParameters, PKM?> Compute)
{
    internal EntityImportSettings? ImportSettings { get; init; } = EntityImportSettings.None;
    internal Func<PKM, bool>? FormatCapability { get; init; }
    internal bool HasStrictFieldProtection => MutationPolicy != BatchMutationPolicy.Unrestricted;

    internal bool Supports(SaveFile save) => SupportsEntity(EntityBlank.GetBlank(save));

    internal bool SupportsEntity(PKM entity) => entity.Format >= MinimumFormat &&
        (FormatCapability?.Invoke(entity) ?? true);

    internal Func<PKM, SaveFile, PKM?> Bind(SaveFile save, BatchOperationParameters parameters)
    {
        if (!Supports(save))
            throw new NotSupportedException($"Operation {Id} is unsupported for this format.");
        if (RequiresDateRange)
        {
            if (parameters.StartDate is not { } start || parameters.EndDate is not { } end ||
                start > end || start.Year < 2000 || end.Year > 2099)
                throw new ArgumentException("Expected an ordered date range within 2000–2099.", nameof(parameters));
        }
        else if (parameters.StartDate is not null || parameters.EndDate is not null)
            throw new ArgumentException("This operation does not accept date parameters.", nameof(parameters));
        return (source, context) => !SupportsEntity(source) ? null : Compute(source, context, parameters);
    }

    internal BatchPlan Prepare(SaveFile snapshot, BatchOperationParameters parameters,
        CancellationToken token, IProgress<int>? progress = null, Func<int, PKM, bool>? include = null)
        => BoxBatchCore.PrepareCandidateBatch(snapshot, Bind(snapshot, parameters), token,
            progress, include: include, importSettings: ImportSettings, mutationPolicy: MutationPolicy) with { OperationId = Id };
}

// Stable IDs are independent of localization and UI menu layout.
// Only explicitly registered operations can be resolved.
internal static class BatchOperationRegistry
{
    internal const string RecommendedMoves = "moves.recommended";
    internal const string RelearnMoves = "moves.relearn";
    internal const string RandomMetDate = "met-date.random";
    internal const string MinimumLevel = "level.minimum-legal";
    internal const string TrainerTrash = "trainer.trash-clean";
    internal const string NativeTracker = "tracker.clear-native";

    private static readonly IReadOnlyList<BatchOperationDefinition> definitions = Array.AsReadOnly(
        new BatchOperationDefinition[]
        {
            new(RecommendedMoves, "推荐招式", 1, false, BatchMutationPolicy.MovesOnly,
                (source, _, _) => EntityEditCore.GetRecommendedMoveCandidate(source)),
            new(RelearnMoves, "重学技能", 6, false, BatchMutationPolicy.RelearnOnly,
                (source, _, _) => EntityEditCore.GetRelearnMoveCandidate(source)),
            new(MinimumLevel, "最低合法等级", 1, false, BatchMutationPolicy.Unrestricted,
                (source, _, _) => EntityEditCore.GetMinimumLevelCandidate(source)) { ImportSettings = null },
            new(TrainerTrash, "垃圾字节清理", 1, false, BatchMutationPolicy.TrainerTrashOnly,
                (source, _, _) => TrainerEditCore.GetTrainerTrashCandidate(source)),
            new(NativeTracker, "清除原生追踪码", 8, false, BatchMutationPolicy.TrackerOnly,
                (source, context, _) => TrainerEditCore.GetTrackerCandidate(source, context, true))
                { FormatCapability = entity => entity is IHomeTrack },
            new(RandomMetDate, "随机遭遇日期", 4, true, BatchMutationPolicy.MetDatesOnly,
                (source, _, parameters) =>
                {
                    var start = parameters.StartDate!.Value;
                    var end = parameters.EndDate!.Value;
                    var date = start.AddDays(Random.Shared.Next(end.DayNumber - start.DayNumber + 1));
                    return GetMetDateCandidate(source, date);
                }),
        });

    private static readonly Dictionary<string, BatchOperationDefinition> byId = BuildIndex();

    private static Dictionary<string, BatchOperationDefinition> BuildIndex()
    {
        var index = new Dictionary<string, BatchOperationDefinition>(StringComparer.Ordinal);
        foreach (var operation in definitions)
            index.Add(operation.Id, operation);
        return index;
    }

    internal static IReadOnlyList<BatchOperationDefinition> All => definitions;

    internal static BatchOperationDefinition Get(string id) =>
        byId.TryGetValue(id, out var operation) ? operation :
            throw new KeyNotFoundException($"Unknown batch operation: {id}");

    internal static PKM? GetMetDateCandidate(PKM source, DateOnly date)
    {
        if (source.Format < 4 || source.MetDate == date)
            return null;
        var candidate = source.Clone();
        candidate.MetDate = date;
        if (candidate.EggLocation != 0 && candidate.EggMetDate > candidate.MetDate)
            candidate.EggMetDate = candidate.MetDate;
        candidate.RefreshChecksum();
        var before = new LegalityAnalysis(source);
        var after = new LegalityAnalysis(candidate);
        return before.Valid && after.Valid && Equals(before.EncounterOriginal, after.EncounterOriginal)
            ? candidate : null;
    }
}
