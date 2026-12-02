using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PKHeX.Core;

namespace AutoModPlugins;

internal enum AttributeParameterKind { None, Shiny, HistoricalNature, Ability, HyperTraining }

internal sealed record BatchOperationParameters(DateOnly? StartDate = null, DateOnly? EndDate = null,
    bool? Shiny = null, Nature? Nature = null, int? AbilityIndex = null,
    bool? PreserveLowAttackSpeed = null, AttributeSearchMode? SearchMode = null,
    string? SmogonFormat = null, TrainerIdentity? Trainer = null, bool? AllowClosestIV = null);

internal sealed record BatchOperationDefinition(
    string Id, string DisplayName, int MinimumFormat, bool RequiresDateRange,
    BatchMutationPolicy MutationPolicy, Func<PKM, SaveFile, BatchOperationParameters, PKM?> Compute)
{
    internal EntityImportSettings? ImportSettings { get; init; } = EntityImportSettings.None;
    internal Func<PKM, bool>? FormatCapability { get; init; }
    internal AttributeParameterKind AttributeParameters { get; init; }
    internal bool AcceptsSmogonFormat { get; init; }
    internal bool AcceptsTrainer { get; init; }
    internal bool RequiresExplicitPreset => AcceptsTrainer;
    internal Func<BatchOperationParameters, Func<PKM, SaveFile, PKM?>>? BindFactory { get; init; }
    internal Func<SaveFile, BatchOperationParameters?, BatchMutationPolicy>? FormatMutationPolicy { get; init; }
    internal BatchMutationPolicy ResolveMutationPolicy(SaveFile save, BatchOperationParameters? parameters = null) =>
        FormatMutationPolicy?.Invoke(save, parameters) ?? MutationPolicy;
    internal bool HasStrictFieldProtection => MutationPolicy != BatchMutationPolicy.Unrestricted;

    internal bool Supports(SaveFile save) => SupportsEntity(EntityBlank.GetBlank(save));

    internal bool SupportsEntity(PKM entity) => entity.Format >= MinimumFormat &&
        (FormatCapability?.Invoke(entity) ?? true);

    internal Func<PKM, SaveFile, PKM?> Bind(SaveFile save, BatchOperationParameters parameters)
    {
        if (!Supports(save))
            throw new NotSupportedException($"Operation {Id} is unsupported for this format.");
        ValidateParameters(parameters);
        var compute = BindFactory?.Invoke(parameters);
        return (source, context) => !SupportsEntity(source) ? null :
            compute is null ? Compute(source, context, parameters) : compute(source, context);
    }

    internal void ValidateParameters(BatchOperationParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        if (RequiresDateRange)
        {
            if (parameters.StartDate is not { } start || parameters.EndDate is not { } end ||
                start > end || start.Year < 2000 || end.Year > 2099)
                throw new ArgumentException("Expected an ordered date range within 2000–2099.", nameof(parameters));
        }
        else if (parameters.StartDate is not null || parameters.EndDate is not null)
            throw new ArgumentException("This operation does not accept date parameters.", nameof(parameters));
        if (parameters.SmogonFormat is not null && (!AcceptsSmogonFormat || !StatEditCore.IsSmogonFormatSupported(parameters.SmogonFormat)))
            throw new ArgumentException("Invalid or unrelated Smogon format.", nameof(parameters));
        if (AcceptsTrainer)
        {
            if (parameters.Trainer is not { } trainer || string.IsNullOrWhiteSpace(trainer.OT) ||
                trainer.OT.Length > 24 || trainer.OT.Any(char.IsControl) || trainer.Gender > 1 ||
                trainer.Language is not (1 or 2 or 3 or 4 or 5 or 7 or 8 or 9 or 10))
                throw new ArgumentException("Invalid or missing explicit trainer identity.", nameof(parameters));
        }
        else if (parameters.Trainer is not null || parameters.AllowClosestIV is not null)
            throw new ArgumentException("Unrelated trainer parameters.", nameof(parameters));
        var kind = AttributeParameters;
        bool valid =
            (kind == AttributeParameterKind.Shiny ? parameters.Shiny.HasValue : parameters.Shiny is null) &&
            (kind == AttributeParameterKind.HistoricalNature ? parameters.Nature is { } nature && (uint)nature < 25 : parameters.Nature is null) &&
            (kind == AttributeParameterKind.Ability ? parameters.AbilityIndex is >= 0 and <= 2 : parameters.AbilityIndex is null) &&
            (kind == AttributeParameterKind.HyperTraining ? parameters.PreserveLowAttackSpeed.HasValue : parameters.PreserveLowAttackSpeed is null) &&
            (kind is AttributeParameterKind.Shiny or AttributeParameterKind.HistoricalNature
                ? parameters.SearchMode is null || Enum.IsDefined(parameters.SearchMode.Value)
                : parameters.SearchMode is null);
        if (!valid || (kind == AttributeParameterKind.Shiny && parameters.Shiny == false &&
            parameters.SearchMode == AttributeSearchMode.FullShinyDomain))
            throw new ArgumentException("Missing, invalid or unrelated attribute parameters.", nameof(parameters));
    }

    internal BatchPlan Prepare(SaveFile snapshot, BatchOperationParameters parameters,
        CancellationToken token, IProgress<int>? progress = null, Func<int, PKM, bool>? include = null)
        => BoxBatchCore.PrepareCandidateBatch(snapshot, Bind(snapshot, parameters), token,
            progress, alreadyMatches: AcceptsTrainer ? source => TrainerEditCore.MatchesIdentity(source, parameters.Trainer!) : null,
            include: include, importSettings: ImportSettings, mutationPolicy: ResolveMutationPolicy(snapshot, parameters)) with { OperationId = Id, OperationParameters = parameters };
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
    internal const string TrainerReplace = "trainer.replace-identity";
    internal const string Shiny = "attribute.shiny";
    internal const string HistoricalNature = "attribute.nature-historical";
    internal const string Ability = "attribute.ability";
    internal const string HyperTraining = "attribute.hyper-training";
    internal const string SmartStats = "stats.smart";
    internal const string SmartStatsWithIVs = "stats.smart-with-ivs";
    internal const string Legalize = "legality.repair";
    internal const string CachedSmogon = "stats.smogon-offline";
    internal const string CachedSmogonWithMoves = "stats.smogon-offline-with-moves";

    private static readonly IReadOnlyList<BatchOperationDefinition> definitions = Array.AsReadOnly(
        new BatchOperationDefinition[]
        {
            new(RecommendedMoves, "推荐招式", 1, false, BatchMutationPolicy.MovesOnly,
                (source, _, _) => EntityEditCore.GetRecommendedMoveCandidate(source)),
            new(RelearnMoves, "重学技能", 6, false, BatchMutationPolicy.RelearnOnly,
                (source, _, _) => EntityEditCore.GetRelearnMoveCandidate(source)),
            new(MinimumLevel, "最低合法等级", 1, false, BatchMutationPolicy.Unrestricted,
                (source, _, _) => EntityEditCore.GetMinimumLevelCandidate(source)) { ImportSettings = null },
            new(TrainerReplace, "自ID替换", 3, false, BatchMutationPolicy.Unrestricted,
                (source, context, p) => TrainerEditCore.TryReplaceOT(source, p.Trainer!, context, p.AllowClosestIV == true))
                { ImportSettings = null, AcceptsTrainer = true },
            new(TrainerTrash, "垃圾字节清理", 1, false, BatchMutationPolicy.TrainerTrashOnly,
                (source, _, _) => TrainerEditCore.GetTrainerTrashCandidate(source)),
            new(NativeTracker, "清除原生追踪码", 8, false, BatchMutationPolicy.TrackerOnly,
                (source, context, _) => TrainerEditCore.GetTrackerCandidate(source, context, true))
                { FormatCapability = entity => entity is IHomeTrack },
            new(Shiny, "批量闪光状态", 3, false, BatchMutationPolicy.Unrestricted,
                (source, _, p) => AttributeEditCore.GetShinyCandidate(source, p.Shiny!.Value, p.SearchMode ?? AttributeSearchMode.Exact))
                { ImportSettings = EntityImportSettings.None, AttributeParameters = AttributeParameterKind.Shiny,
                    FormatMutationPolicy = (save, p) => EntityBlank.GetBlank(save) is PK3 or PK4
                        ? (p?.SearchMode ?? AttributeSearchMode.Exact) == AttributeSearchMode.Exact
                            ? BatchMutationPolicy.HistoricalExactShiny : BatchMutationPolicy.Unrestricted
                        : BatchMutationPolicy.ModernShinyOnly,
                    FormatCapability = entity => entity is PK3 or PK4 or PK5 or PK6 or PK7 or PK8 or PB8 or PK9 },
            new(HistoricalNature, "历史性格", 3, false, BatchMutationPolicy.Unrestricted,
                (source, _, p) => AttributeEditCore.GetHistoricalAttributeCandidate(source, source.IsShiny,
                    p.Nature!.Value, source.Gender, p.SearchMode ?? AttributeSearchMode.Exact))
                { ImportSettings = EntityImportSettings.None, AttributeParameters = AttributeParameterKind.HistoricalNature,
                    FormatMutationPolicy = (save, p) => EntityBlank.GetBlank(save) is PK5
                        ? BatchMutationPolicy.Gen5HistoricalNatureOnly
                        : (p?.SearchMode ?? AttributeSearchMode.Exact) == AttributeSearchMode.Exact
                            ? BatchMutationPolicy.HistoricalExactNature : BatchMutationPolicy.Unrestricted,
                    FormatCapability = entity => entity is PK3 or PK4 or PK5 },
            new(Ability, "批量设置特性", 5, false, BatchMutationPolicy.AbilityOnly,
                (source, _, p) => AttributeEditCore.GetAbilityCandidate(source, p.AbilityIndex!.Value))
                { ImportSettings = EntityImportSettings.None, AttributeParameters = AttributeParameterKind.Ability,
                    FormatCapability = entity => entity is PK5 or PK6 or PK7 or PK8 or PB8 or PK9 },
            new(HyperTraining, "一键合法极限训练", 7, false, BatchMutationPolicy.HyperTrainingOnly,
                (source, _, p) => AttributeEditCore.GetHyperTrainingCandidate(source, p.PreserveLowAttackSpeed!.Value))
                { ImportSettings = EntityImportSettings.None, AttributeParameters = AttributeParameterKind.HyperTraining,
                    FormatCapability = entity => entity is IHyperTrain && entity.MaxIV == 31 },
            new(SmartStats, "智能努力值与性格", 3, false, BatchMutationPolicy.SmartStats,
                (source, _, _) => StatEditCore.GetSmartStatCandidate(source))
                { FormatCapability = StatEditCore.SupportsTraditionalEVs },
            new(SmartStatsWithIVs, "智能努力值与推荐IV", 3, false, BatchMutationPolicy.SmartStatsWithIVs,
                (source, _, _) => StatEditCore.GetSmartStatCandidate(source, true))
                { FormatCapability = StatEditCore.SupportsTraditionalEVs },
            new(CachedSmogon, "本地 Smogon 推荐配置", 3, false, BatchMutationPolicy.CachedBuild,
                (source, _, p) => StatEditCore.GetOfflineSmogonCandidate(source, p.SmogonFormat, false))
                { FormatCapability = StatEditCore.SupportsTraditionalEVs, AcceptsSmogonFormat = true,
                    BindFactory = p => StatEditCore.BindOfflineSmogon(p.SmogonFormat, false) },
            new(CachedSmogonWithMoves, "本地 Smogon 推荐配置与招式", 3, false, BatchMutationPolicy.CachedBuildWithMoves,
                (source, _, p) => StatEditCore.GetOfflineSmogonCandidate(source, p.SmogonFormat, true))
                { FormatCapability = StatEditCore.SupportsTraditionalEVs, AcceptsSmogonFormat = true,
                    BindFactory = p => StatEditCore.BindOfflineSmogon(p.SmogonFormat, true) },
            new(Legalize, "一键合法", 1, false, BatchMutationPolicy.Unrestricted,
                (source, context, _) => LegalityCore.GetLegalizationCandidate(source, context))
                { ImportSettings = null },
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
