using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("AutoModTests")]

namespace PKHeX.Core.AutoMod;

/// <summary>
/// Leverages <see cref="Core"/>'s <see cref="EncounterMovesetGenerator"/> to create a <see cref="PKM"/> from a <see cref="IBattleTemplate"/>.
/// </summary>
public static class APILegality
{
    private const int ConstrainedEggIVOptimizationAttempts = 512;
    private static readonly AsyncLocal<InvocationSettings?> ActiveSettings = new();

    private sealed record InvocationSettings(
        bool UseTrainerData,
        bool SetMatchingBalls,
        bool ForceSpecifiedBall,
        bool SetAllLegalRibbons,
        bool MatchRequestedBuild,
        bool MatchRequestedEVs,
        CorrelationConstrainedIVStrategy ConstrainedIVStrategy,
        bool UseCompetitiveMarkings,
        bool UseMarkings,
        bool EnableDevMode,
        string LatestAllowedVersion,
        GameVersionPriorityType GameVersionPriority,
        List<GameVersion> PriorityOrder,
        bool SetBattleVersion,
        bool AllowTrainerOverride,
        bool AllowBatchCommands,
        bool ForceLevel100for50,
        BattleTemplateDisplayStyle ExportFormat,
        MoveType[] RandTypes,
        int Timeout,
        RequestedNatureMatchPolicy RequestedNatureMatchPolicy);

    private static InvocationSettings CaptureSettings() => new(
        UseTrainerData,
        SetMatchingBalls,
        ForceSpecifiedBall,
        SetAllLegalRibbons,
        MatchRequestedBuild,
        MatchRequestedEVs,
        ConstrainedIVStrategy,
        UseCompetitiveMarkings,
        UseMarkings,
        EnableDevMode,
        LatestAllowedVersion,
        GameVersionPriority,
        [.. PriorityOrder],
        SetBattleVersion,
        AllowTrainerOverride,
        AllowBatchCommands,
        ForceLevel100for50,
        ExportFormat,
        [.. RandTypes],
        Timeout,
        RequestedNatureMatchPolicy);

    internal static T RunWithCapturedSettings<T>(Func<T> action)
    {
        var previous = ActiveSettings.Value;
        ActiveSettings.Value = previous ?? CaptureSettings();
        try { return action(); }
        finally { ActiveSettings.Value = previous; }
    }

    internal static Task<T> RunWithCapturedSettingsAsync<T>(Func<T> action, CancellationToken cancellationToken)
    {
        // Capture before scheduling, not after a worker has started.
        var snapshot = CaptureSettings();
        return Task.Run(() =>
        {
            var previous = ActiveSettings.Value;
            ActiveSettings.Value = snapshot;
            try { return action(); }
            finally { ActiveSettings.Value = previous; }
        }, cancellationToken);
    }

    // Keep the whole asynchronous invocation under one immutable-at-entry
    // settings snapshot. Do not move the owner-thread orchestration to Task.Run.
    internal static async Task<T> RunWithCapturedSettingsScopeAsync<T>(Func<Task<T>> action)
    {
        var previous = ActiveSettings.Value;
        ActiveSettings.Value = CaptureSettings();
        try { return await action(); }
        finally { ActiveSettings.Value = previous; }
    }

    internal sealed class LegalizationDeadlineException : Exception { }

    internal static void CheckSearchBudget()
    {
        if (InvocationExpired()) throw new LegalizationDeadlineException();
    }


    // Per logical invocation, not a mutable global cancellation flag.
    private static readonly AsyncLocal<LegalizationBudget?> ActiveBudget = new();

    private sealed class LegalizationBudget(int timeoutSeconds, CancellationToken cancellationToken, LegalizationBudget? parent)
    {
        private readonly Stopwatch _timer = Stopwatch.StartNew();
        public bool Expired
        {
            get
            {
                cancellationToken.ThrowIfCancellationRequested();
                return (parent?.Expired ?? false) || _timer.Elapsed.TotalSeconds >= timeoutSeconds;
            }
        }
    }

    private static bool InvocationExpired() => ActiveBudget.Value?.Expired == true;

    internal static IDisposable EnterSearchBudget(int timeoutSeconds, CancellationToken cancellationToken) =>
        new SearchBudgetScope(timeoutSeconds, cancellationToken);

    private sealed class SearchBudgetScope : IDisposable
    {
        private readonly LegalizationBudget? previous = ActiveBudget.Value;

        public SearchBudgetScope(int timeoutSeconds, CancellationToken cancellationToken) =>
            ActiveBudget.Value = new LegalizationBudget(Math.Max(0, timeoutSeconds), cancellationToken, previous);

        public void Dispose() => ActiveBudget.Value = previous;
    }

    /// <summary>
    /// Settings
    /// </summary>

    /// <summary>
    /// 是否使用存档中的训练家数据（如 TID/SID/昵称 等）来生成 Pokémon。
    /// </summary>
    private static bool globalUseTrainerData = true;
    public static bool UseTrainerData
    {
        get => ActiveSettings.Value is { } settings ? settings.UseTrainerData : globalUseTrainerData;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { UseTrainerData = value };
            else
                globalUseTrainerData = value;
        }
    }

    /// <summary>
    /// 是否设置与遭遇匹配的精灵球（以使外观/合法性一致）。
    /// </summary>
    private static bool globalSetMatchingBalls = true;
    public static bool SetMatchingBalls
    {
        get => ActiveSettings.Value is { } settings ? settings.SetMatchingBalls : globalSetMatchingBalls;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { SetMatchingBalls = value };
            else
                globalSetMatchingBalls = value;
        }
    }

    /// <summary>
    /// 是否强制使用指定的精灵球（当使用 RegenTemplate 时）。
    /// </summary>
    private static bool globalForceSpecifiedBall;
    public static bool ForceSpecifiedBall
    {
        get => ActiveSettings.Value is { } settings ? settings.ForceSpecifiedBall : globalForceSpecifiedBall;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { ForceSpecifiedBall = value };
            else
                globalForceSpecifiedBall = value;
        }
    }

    /// <summary>
    /// 是否为所有可用精灵设置合法缎带。
    /// </summary>
    private static bool globalSetAllLegalRibbons = true;
    public static bool SetAllLegalRibbons
    {
        get => ActiveSettings.Value is { } settings ? settings.SetAllLegalRibbons : globalSetAllLegalRibbons;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { SetAllLegalRibbons = value };
            else
                globalSetAllLegalRibbons = value;
        }
    }

    /// <summary>
    /// 是否严格匹配导入模板请求的个体、性格、努力值与技能。
    /// 关闭后会放宽这些限制以优先生成合法个体。
    /// </summary>
    private static bool globalMatchRequestedBuild = true;
    public static bool MatchRequestedBuild
    {
        get => ActiveSettings.Value is { } settings ? settings.MatchRequestedBuild : globalMatchRequestedBuild;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { MatchRequestedBuild = value };
            else
                globalMatchRequestedBuild = value;
        }
    }

    /// <summary>
    /// Controls how requested natures are matched during generation.
    /// 控制生成过程中如何匹配请求性格。
    /// </summary>
    private static readonly AsyncLocal<RequestedNatureMatchPolicy?> RequestedNatureMatchPolicyOverride = new();
    private static RequestedNatureMatchPolicy requestedNatureMatchPolicy = RequestedNatureMatchPolicy.AllowMintAdjusted;

    public static RequestedNatureMatchPolicy RequestedNatureMatchPolicy
    {
        get => RequestedNatureMatchPolicyOverride.Value ?? ActiveSettings.Value?.RequestedNatureMatchPolicy ?? requestedNatureMatchPolicy;
        set
        {
            if (RequestedNatureMatchPolicyOverride.Value is not null)
                RequestedNatureMatchPolicyOverride.Value = value;
            else if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { RequestedNatureMatchPolicy = value };
            else
                requestedNatureMatchPolicy = value;
        }
    }

    /// <summary>
    /// Temporarily overrides requested-nature matching for the current execution context.
    /// 为当前执行上下文临时覆盖请求性格匹配策略；并行 Living Dex worker 之间互不影响。
    /// </summary>
    internal static IDisposable EnterRequestedNatureMatchPolicy(RequestedNatureMatchPolicy policy) =>
        new RequestedNatureMatchPolicyScope(policy);

    private sealed class RequestedNatureMatchPolicyScope : IDisposable
    {
        private readonly RequestedNatureMatchPolicy? previous;
        private bool disposed;

        public RequestedNatureMatchPolicyScope(RequestedNatureMatchPolicy policy)
        {
            previous = RequestedNatureMatchPolicyOverride.Value;
            RequestedNatureMatchPolicyOverride.Value = policy;
        }

        public void Dispose()
        {
            if (disposed)
                return;

            RequestedNatureMatchPolicyOverride.Value = previous;
            disposed = true;
        }
    }

    /// <summary>
    /// Whether requested EVs should still be applied after a legal candidate is generated.
    /// 生成出合法个体后，是否继续应用请求的努力值。
    /// </summary>
    private static bool globalMatchRequestedEVs = true;
    public static bool MatchRequestedEVs
    {
        get => ActiveSettings.Value is { } settings ? settings.MatchRequestedEVs : globalMatchRequestedEVs;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { MatchRequestedEVs = value };
            else
                globalMatchRequestedEVs = value;
        }
    }

    /// <summary>
    /// Controls how IVs should be handled for correlation-constrained older-generation encounters.
    /// 控制在相关性受限的旧世代遭遇中如何处理请求个体值。
    /// </summary>
    private static CorrelationConstrainedIVStrategy globalConstrainedIVStrategy = CorrelationConstrainedIVStrategy.StrictRequestedIVs;
    public static CorrelationConstrainedIVStrategy ConstrainedIVStrategy
    {
        get => ActiveSettings.Value is { } settings ? settings.ConstrainedIVStrategy : globalConstrainedIVStrategy;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { ConstrainedIVStrategy = value };
            else
                globalConstrainedIVStrategy = value;
        }
    }

    /// <summary>
    /// 是否使用竞技场风格的标记规则（影响标记的算法）。
    /// </summary>
    private static bool globalUseCompetitiveMarkings;
    public static bool UseCompetitiveMarkings
    {
        get => ActiveSettings.Value is { } settings ? settings.UseCompetitiveMarkings : globalUseCompetitiveMarkings;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { UseCompetitiveMarkings = value };
            else
                globalUseCompetitiveMarkings = value;
        }
    }

    /// <summary>
    /// 是否启用标记（一般为装饰性数据）。
    /// </summary>
    private static bool globalUseMarkings = true;
    public static bool UseMarkings
    {
        get => ActiveSettings.Value is { } settings ? settings.UseMarkings : globalUseMarkings;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { UseMarkings = value };
            else
                globalUseMarkings = value;
        }
    }

    /// <summary>
    /// 是否启用开发模式（绕过版本检查等）。
    /// </summary>
    private static bool globalEnableDevMode;
    public static bool EnableDevMode
    {
        get => ActiveSettings.Value is { } settings ? settings.EnableDevMode : globalEnableDevMode;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { EnableDevMode = value };
            else
                globalEnableDevMode = value;
        }
    }

    /// <summary>
    /// 允许的最新版本标识，用于版本兼容性检查。
    /// </summary>
    private static string globalLatestAllowedVersion = "0.0.0.0";
    public static string LatestAllowedVersion
    {
        get => ActiveSettings.Value is { } settings ? settings.LatestAllowedVersion : globalLatestAllowedVersion;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { LatestAllowedVersion = value };
            else
                globalLatestAllowedVersion = value;
        }
    }

    /// <summary>
    /// 游戏版本优先级策略（例如按最新、按原生等）。
    /// </summary>
    private static GameVersionPriorityType globalGameVersionPriority = GameVersionPriorityType.NewestFirst;
    public static GameVersionPriorityType GameVersionPriority
    {
        get => ActiveSettings.Value is { } settings ? settings.GameVersionPriority : globalGameVersionPriority;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { GameVersionPriority = value };
            else
                globalGameVersionPriority = value;
        }
    }

    /// <summary>
    /// 优先版本顺序列表（仅在 GameVersionPriorityType.PriorityOrder 时使用）。
    /// </summary>
    private static List<GameVersion> globalPriorityOrder = [];
    public static List<GameVersion> PriorityOrder
    {
        get => ActiveSettings.Value is { } settings ? settings.PriorityOrder : globalPriorityOrder;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { PriorityOrder = value };
            else
                globalPriorityOrder = value;
        }
    }

    /// <summary>
    /// 是否设置战斗版本（BattleVersion）字段以便兼容在线比赛等。
    /// </summary>
    private static bool globalSetBattleVersion;
    public static bool SetBattleVersion
    {
        get => ActiveSettings.Value is { } settings ? settings.SetBattleVersion : globalSetBattleVersion;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { SetBattleVersion = value };
            else
                globalSetBattleVersion = value;
        }
    }

    /// <summary>
    /// 是否允许 Regen 设置覆盖训练家信息。
    /// </summary>
    private static bool globalAllowTrainerOverride;
    public static bool AllowTrainerOverride
    {
        get => ActiveSettings.Value is { } settings ? settings.AllowTrainerOverride : globalAllowTrainerOverride;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { AllowTrainerOverride = value };
            else
                globalAllowTrainerOverride = value;
        }
    }

    /// <summary>
    /// 是否允许批量命令（Batch commands）处理。
    /// </summary>
    private static bool globalAllowBatchCommands = true;
    public static bool AllowBatchCommands
    {
        get => ActiveSettings.Value is { } settings ? settings.AllowBatchCommands : globalAllowBatchCommands;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { AllowBatchCommands = value };
            else
                globalAllowBatchCommands = value;
        }
    }

    /// <summary>
    /// 当传入等级为 50 时，是否强制将其视为 100（用于某些比赛 / 导入逻辑）。
    /// </summary>
    private static bool globalForceLevel100for50 = true;
    public static bool ForceLevel100for50
    {
        get => ActiveSettings.Value is { } settings ? settings.ForceLevel100for50 : globalForceLevel100for50;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { ForceLevel100for50 = value };
            else
                globalForceLevel100for50 = value;
        }
    }

    /// <summary>
    /// 导出 / 显示模板的格式风格（例如 Showdown）。
    /// </summary>
    private static BattleTemplateDisplayStyle globalExportFormat = BattleTemplateDisplayStyle.Showdown;
    public static BattleTemplateDisplayStyle ExportFormat
    {
        get => ActiveSettings.Value is { } settings ? settings.ExportFormat : globalExportFormat;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { ExportFormat = value };
            else
                globalExportFormat = value;
        }
    }

    /// <summary>
    /// 随机招式类型数组（用于某些随机化逻辑）。
    /// </summary>
    private static MoveType[] globalRandTypes = [];
    public static MoveType[] RandTypes
    {
        get => ActiveSettings.Value is { } settings ? settings.RandTypes : globalRandTypes;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { RandTypes = value };
            else
                globalRandTypes = value;
        }
    }

    /// <summary>
    /// 全局超时时间（秒）。
    /// </summary>
    private static int globalTimeout = 15;
    public static int Timeout
    {
        get => ActiveSettings.Value is { } settings ? settings.Timeout : globalTimeout;
        set
        {
            if (ActiveSettings.Value is { } settings)
                ActiveSettings.Value = settings with { Timeout = value };
            else
                globalTimeout = value;
        }
    }

    /// <summary>
    /// Enters a serialized scope for temporary APILegality setting changes.
    /// 进入临时合法化配置变更的串行作用域。
    /// </summary>
    public static APILegalitySettingsScope EnterSettingsScope() => new();

    /// <summary>
    /// 判断是否允许通过 HOME 转移（基于解析设置）。
    /// </summary>
    public static bool AllowHOME => ParseSettings.Settings.HOMETransfer.HOMETransferTrackerNotPresent != Severity.Invalid;


    /// <summary>
    /// Main function that auto legalizes based on the legality
    /// </summary>
    /// <remarks>Leverages <see cref="Core"/>'s <see cref="EncounterMovesetGenerator"/> to create a <see cref="PKM"/> from a <see cref="IBattleTemplate"/>.</remarks>
    /// <param name="dest">Destination for the generated pkm</param>
    /// <param name="template">rough pkm that has all the <see cref="set"/> values entered</param>
    /// <param name="set">Showdown set object</param>
    /// <param name="satisfied">If the final result is legal or not</param>
    /// <param name="ogenc">Original encounter to prioritize, if available</param>

    /// <summary>
    /// 主方法：根据给定模板生成并合法化一个 <see cref="PKM"/>。
    /// </summary>
    /// <param name="dest">目标训练档信息（用于将生成的 PKM 应用于训练家数据）。</param>
    /// <param name="template">包含基础信息的 PKM 模板（将被修改/再生）。</param>
    /// <param name="set">Showdown 风格的战斗模板，指定期望的属性（招式、等级、性格等）。</param>
    /// <param name="satisfied">输出参数，表示最终合法化结果（成功/失败/超时/版本不匹配等）。</param>
    /// <param name="ogenc">可选：原始遭遇（用于优先选择与之相同的遭遇）。</param>
    /// <param name="trainerOverride">可选的来源训练家覆盖，用于需要显式地区/来源数据的兼容转移生成。</param>
    /// <param name="rejectFixedTrainer">是否跳过固定 NPC/礼物训练家遭遇；用于要求当前存档自 ID 的普通 Living Dex 生成。</param>
    /// <returns>生成并处理后的 <see cref="PKM"/>（若失败则可能返回原模板或最后一次尝试的结果）。</returns>
    public static PKM GetLegalFromTemplate(this ITrainerInfo dest, PKM template, IBattleTemplate set, out LegalizationResult satisfied, IEncounterable? ogenc = null, ITrainerInfo? trainerOverride = null, bool rejectFixedTrainer = false) =>
        GetLegalFromTemplateCore(dest, template, set, out satisfied, ogenc, trainerOverride, rejectFixedTrainer, null);

    private static PKM GetLegalFromTemplateCore(ITrainerInfo dest, PKM template, IBattleTemplate set, out LegalizationResult satisfied, IEncounterable? ogenc, ITrainerInfo? trainerOverride, bool rejectFixedTrainer, RepairCandidateCheckpoint? checkpoint)
    {
        var gen5Trace = dest.Generation == 5 ? Gen5WildDispatchAudit.Value : null;
        gen5Trace?.Invoke("Gen5 entry");
        set = GetEffectiveTemplate(set, dest.Generation);
        gen5Trace?.Invoke("Gen5 effective template");

        // The search template may be a blank PK5 (Species=0) or a different
        // species. Resolve personal data for the requested species/form before
        // FixGender; otherwise a blank genderless entry can force gender=2
        // on a dual-gender species and Core's PID reroll can never terminate.
        if (template is PK5)
        {
            template.Species = Math.Min(template.MaxSpeciesID, set.Species);
            template.Form = set.Form;
        }

        // Resolve the requested species/form before normalizing gender.
        // Blank PK5 personal data is not the requested species' personal data.
        if (template is PK5)
        {
            template.Species = Math.Min(template.MaxSpeciesID, set.Species);
            template.Form = set.Form;
        }

        RegenSet regen;
        if (set is RegenTemplate t)
        {
            gen5Trace?.Invoke("Gen5 template gender start");
            t.FixGender(template.PersonalInfo);
            gen5Trace?.Invoke("Gen5 template gender ready");
            regen = t.Regen;
        }
        else
        {
            regen = RegenSet.Default;
        }

        if (template.Version == GameVersion.Any)
            template.Version = dest.Version;

        gen5Trace?.Invoke("Gen5 template details start");
        template.ApplySetDetails(set);
        gen5Trace?.Invoke("Gen5 template details ready");
        template.SetRecordFlags([]); // Validate TR/MS moves for the encounter

        if (template.Species == (ushort)Species.Unown) // Force Unown form on template
            template.Form = set.Form;

        var abilityreq = GetRequestedAbility(template, set);
        var batchedit = AllowBatchCommands && regen.HasBatchSettings;
        var destType = template.GetType();
        var destVer = dest.GetSingleVersion();
        if (destVer <= 0 && dest is SaveFile s)
            destVer = s.Version;
        if (dest.Generation <= 2)
            template.EXP = 0; // no relearn moves in gen 1/2 so pass level 1 to generator

        gen5Trace?.Invoke("Gen5 filtered game list start");
        var gamelist = FilteredGameList(template, destVer, AllowBatchCommands, set);
        gen5Trace?.Invoke($"Gen5 filtered games={string.Join(',', gamelist)}");
        if (gamelist is [GameVersion.DP])
            gamelist = [GameVersion.D, GameVersion.P];
        if (gamelist is [GameVersion.RS])
            gamelist = [GameVersion.R, GameVersion.S];

        var mutations = EncounterMutationUtil.GetSuggested(dest.Context, set.Level);
        // Showdown data often carries a version/location filter for an event
        // encounter without an explicit FatefulEncounter flag. Keep the
        // normal encounter order, but also search the event path for filtered
        // Regen templates so those legacy sets are not made unmatchable by a
        // missing derived field.
        var includeFatefulVariants = regen.EncounterFilters.Count != 0 || regen.VersionFilters.Count != 0;
        var encounters = GetAllEncounters(
            pk: template,
            dest,
            moves: GetRequestedMovesForMatching(set),
            includeFatefulVariants,
            gamelist);
        var requestedCriteria = GetRequestedCriteria(set, template.PersonalInfo, mutations);
        gen5Trace?.Invoke($"Gen5 requested criteria={requestedCriteria}");
        var criteria = requestedCriteria;
        if (regen.EncounterFilters.Any())
            encounters = encounters.Where(enc => BatchEditingUtil.IsFilterMatch(regen.EncounterFilters, enc));
        if (regen.SeedFilters.Any())
            encounters = encounters.Where(enc => enc is (IGenerateSeed32 or IGenerateSeed64)); // Only allow seed generation for seed encounters
        if (ogenc is not null)
            encounters = encounters.OrderByDescending(e => ReferenceEquals(e, ogenc));
        if (set is { Shiny: true, Species: (ushort)Species.Keldeo }) //Keldeo seems to be the only recent shiny unlock impacted by this encounter order failure, add edge case for it until a better solution can be found
            encounters = encounters.OrderByDescending(e => e.Shiny == Shiny.Always);
        PKM? last = null;
        PKM? bestLegal = null;
        int bestLegalScore = int.MinValue;
        var timer = Stopwatch.StartNew();
        gen5Trace?.Invoke("Gen5 encounter enumeration start");
        foreach (var enc in encounters)
        {
            gen5Trace?.Invoke($"Gen5 encounter type={enc.GetType().Name} species={enc.Species} version={enc.Version}");
            if (InvocationExpired())
            {
                satisfied = LegalizationResult.Timeout;
                return bestLegal ?? template;
            }
            if (rejectFixedTrainer && enc is IFixedTrainer { IsFixedTrainer: true })
                continue;

            if (!IsEncounterValid(set, enc, abilityreq, destVer))
                continue;

            // Preserve the unrelaxed request for this exact-only native pilot.
            // Default criteria revision discards most IV constraints.
            bool exactAntiX = dest.Generation == 3 && MatchRequestedBuild &&
                ConstrainedIVStrategy == CorrelationConstrainedIVStrategy.StrictRequestedIVs &&
                !regen.SeedFilters.Any() && requestedCriteria.IsSpecifiedIVsAll() &&
                IsClassicNegaiBoshiAntiX(enc);
            criteria = SetSpecialCriteria(criteria, enc, set);
            bool optimizeConstrainedIVs = ShouldOptimizeConstrainedIVs(enc, set);
            int attempts = GetConstrainedIVOptimizationAttempts(enc, set);
            // Only optimize native, fully specified builds. Explicit seed
            // and batch editing paths keep their existing semantics.
            bool bestAntiX = optimizeConstrainedIVs && dest.Generation == 3 &&
                !batchedit && !regen.SeedFilters.Any() && IsClassicNegaiBoshiAntiX(enc) &&
                requestedCriteria.IsSpecifiedIVsAll() &&
                requestedCriteria.IV_HP == 31 && requestedCriteria.IV_DEF == 31 &&
                requestedCriteria.IV_SPA == 31 && requestedCriteria.IV_SPD == 31 &&
                (requestedCriteria.IV_ATK == 31 && requestedCriteria.IV_SPE == 31 ||
                 ConstrainedIVStrategy == CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes &&
                 requestedCriteria.IV_ATK is (0 or 31) && requestedCriteria.IV_SPE is (0 or 31));

            // Native ordinary genderless static pilot. The bounded helpers
            // perform full request and encounter eligibility checks.
            bool bestGen4Static = optimizeConstrainedIVs && dest.Generation == 4 &&
                !batchedit && !regen.SeedFilters.Any() &&
                (set.Shiny ? regen.Extra.ShinyType == Shiny.Always : regen.Extra.ShinyType == Shiny.Never) &&
                enc is EncounterStatic4 { Species: 150 or 250 or 480 or 482 } &&
                requestedCriteria.IsSpecifiedIVsAll() &&
                requestedCriteria.IV_HP == 31 && requestedCriteria.IV_DEF == 31 &&
                requestedCriteria.IV_SPA == 31 && requestedCriteria.IV_SPD == 31 &&
                (requestedCriteria.IV_ATK == 31 && requestedCriteria.IV_SPE == 31 ||
                 ConstrainedIVStrategy == CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes &&
                 requestedCriteria.IV_ATK is (0 or 31) && requestedCriteria.IV_SPE is (0 or 31));

            // Extend only the audited ordinary grass slots across their
            // corresponding game families. Exact helpers still verify the
            // actual version, frame, criteria and fixed level; no evolution,
            // transfer or special slot is admitted.
            // Showdown normalizes Hidden Power IV parity (31 -> 30).
            // The opt-in highest-legal-IV strategy ranks perfect count and sum,
            // not exact nonzero IV values. Restore its objective only for
            // eligible native wild requests; leave strict and other paths alone.
            var wildCriteria = GetGen4WildOptimumCriteria(requestedCriteria);
            bool bestGen4Grass = optimizeConstrainedIVs && dest.Generation == 4 &&
                !batchedit && !regen.SeedFilters.Any() &&
                (set.Shiny ? regen.Extra.ShinyType == Shiny.Always : regen.Extra.ShinyType == Shiny.Never) &&
                enc is EncounterSlot4 grass && grass.Species == set.Species && grass.Form == set.Form &&
                grass.Type == SlotType4.Grass && grass.LevelMin == grass.LevelMax &&
                grass.FixedBall == Ball.None && !grass.IsRerollMinimum31 &&
                IsVerifiedGen4GrassSlot(grass) &&
                wildCriteria.IsSpecifiedIVsAll() &&
                wildCriteria.IV_HP == 31 && wildCriteria.IV_DEF == 31 &&
                wildCriteria.IV_SPA == 31 && wildCriteria.IV_SPD == 31 &&
                (wildCriteria.IV_ATK == 31 && wildCriteria.IV_SPE == 31 ||
                 ConstrainedIVStrategy == CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes &&
                 wildCriteria.IV_ATK is (0 or 31) && wildCriteria.IV_SPE is (0 or 31));

            // Narrow native Surf pilot: only tested ordinary locations.
            // Preserve all existing strict, transfer, seed and batch paths.
            bool bestGen4Surf = optimizeConstrainedIVs && dest.Generation == 4 &&
                !batchedit && !regen.SeedFilters.Any() &&
                (set.Shiny ? regen.Extra.ShinyType == Shiny.Always : regen.Extra.ShinyType == Shiny.Never) &&
                enc is EncounterSlot4 surf && IsNativeGen4SurfDestination(surf.Version, dest.Version) &&
                surf.Species == set.Species && surf.Form == set.Form &&
                IsVerifiedGen4SurfSlot(surf) &&
                IsGen4SurfOptimumRequest(wildCriteria) &&
                (wildCriteria.IV_ATK == 31 && wildCriteria.IV_SPE == 31 ||
                 ConstrainedIVStrategy == CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes);

            // Ordinary fishing pilot: audited native slots, preserve hard
            // competitive zeroes only under the explicit opt-in strategy.
            bool bestGen4Fishing = optimizeConstrainedIVs && dest.Generation == 4 &&
                !batchedit && !regen.SeedFilters.Any() &&
                (set.Shiny ? regen.Extra.ShinyType == Shiny.Always : regen.Extra.ShinyType == Shiny.Never) &&
                enc is EncounterSlot4 fishing && IsNativeGen4SurfDestination(fishing.Version, dest.Version) &&
                fishing.Species == set.Species && fishing.Form == set.Form &&
                IsVerifiedGen4FishingSlot(fishing) && IsGen4SurfOptimumRequest(wildCriteria) &&
                (wildCriteria.IV_ATK == 31 && wildCriteria.IV_SPE == 31 ||
                 ConstrainedIVStrategy == CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes);

            // Only the two ordinary native species covered by the Gen5 audit.
            var gen5Criteria = GetGen5OrdinaryWildOptimumCriteria(requestedCriteria);
            bool bestGen5Wild = optimizeConstrainedIVs && dest.Generation == 5 &&
                !batchedit && !regen.SeedFilters.Any() &&
                (set.Shiny ? regen.Extra.ShinyType == Shiny.Always : regen.Extra.ShinyType == Shiny.Never) &&
                enc is EncounterSlot5 slot5 && IsVerifiedGen5OrdinaryWildSlot(slot5) &&
                IsNativeGen5Destination(slot5.Version, dest.Version) &&
                slot5.Species == set.Species && slot5.Form == set.Form &&
                IsGen4SurfOptimumRequest(gen5Criteria) &&
                (gen5Criteria.IV_ATK == 31 && gen5Criteria.IV_SPE == 31 ||
                    ConstrainedIVStrategy == CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes);

            bool bestGen5Static = optimizeConstrainedIVs && dest.Generation == 5 &&
                !batchedit && !regen.SeedFilters.Any() &&
                (set.Shiny ? regen.Extra.ShinyType == Shiny.Always : regen.Extra.ShinyType == Shiny.Never) &&
                enc is EncounterStatic5 static5 && static5.IsWildCorrelationPID &&
                static5.Species == set.Species && static5.Form == set.Form &&
                IsGen4SurfOptimumRequest(gen5Criteria) &&
                (gen5Criteria.IV_ATK == 31 && gen5Criteria.IV_SPE == 31 ||
                    ConstrainedIVStrategy == CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes);

            gen5Trace?.Invoke($"Gen5 eligibility wild={bestGen5Wild} static={bestGen5Static} batch={batchedit} optimize={optimizeConstrainedIVs} criteria={gen5Criteria}");
            if (Gen4ShinyDispatchAudit.Value is { } audit && enc is EncounterStatic4 or EncounterSlot4)
                audit($"Gen4 dispatch eligibility={bestGen4Static || bestGen4Grass || bestGen4Surf || bestGen4Fishing} batch={batchedit} optimize={optimizeConstrainedIVs} shiny={set.Shiny} criteria={requestedCriteria} encounter={enc}");

            for (int attempt = 0; attempt < attempts; attempt++)
            {
                if (InvocationExpired() || timer.Elapsed.TotalSeconds >= Timeout)
                {
                    timer.Stop();
                    satisfied = LegalizationResult.Timeout;
                    return bestLegal ?? template;
                }

                var tr = trainerOverride ?? (TradeRestrictions.IsUntradableEncounter(enc) ? dest : GetTrainer(regen, enc, set, dest));
                // A shiny WISHMKR has exactly nine seeds. Exhaust that distribution
                // without falling back to its incorrect fixed-nature shortcut.
                // Explicit seed requests retain their existing path.
                PK3? optimized = null;
                if (bestAntiX && attempt == 0)
                    optimized = requestedCriteria.IV_ATK == 31 && requestedCriteria.IV_SPE == 31
                        ? TryGenerateClassicNegaiBoshiAntiXBestIV(enc, tr, requestedCriteria, out _, out _)
                        : TryGenerateClassicNegaiBoshiAntiXCompetitiveIV(enc, tr, requestedCriteria, out _, out _);
                PK4? optimizedGen4 = bestGen4Static && attempt == 0
                    ? set.Shiny
                        ? TryGenerateGen4StaticMethod1BestShinyIndexed(enc, tr, requestedCriteria, out _, out _, out _)
                        : TryGenerateGen4StaticMethod1BestNonshiny(enc, tr, requestedCriteria, out _, out _)
                    : null;
                if (bestGen4Grass && attempt == 0)
                    optimizedGen4 = set.Shiny
                        ? TryGenerateGen4GrassMethodJKBestShinyIndexed(enc, tr, wildCriteria, out _, out _, out _)
                        : wildCriteria.IsSpecifiedHiddenPower() && IsGen4SurfOptimumRequest(wildCriteria)
                            ? TryGenerateGen4WildBestNonshinyFourDeficit(enc, tr, wildCriteria, out _, out _)
                            : TryGenerateGen4GrassMethodJKBestNonshiny(enc, tr, wildCriteria, out _, out _);
                if (bestGen4Surf && attempt == 0)
                    optimizedGen4 = set.Shiny
                        ? TryGenerateGen4SurfMethodJKBestShinyIndexed(enc, tr, wildCriteria, out _, out _, out _)
                        : wildCriteria.IsSpecifiedHiddenPower() && IsGen4SurfOptimumRequest(wildCriteria)
                            ? TryGenerateGen4WildBestNonshinyFourDeficit(enc, tr, wildCriteria, out _, out _)
                            : TryGenerateGen4SurfMethodJKBestNonshinyTwoDeficit(enc, tr, wildCriteria, out _, out _);
                if (bestGen4Fishing && attempt == 0)
                    optimizedGen4 = set.Shiny
                        ? TryGenerateGen4FishingMethodJKBestShinyIndexed(enc, tr, wildCriteria, out _, out _, out _)
                        : wildCriteria.IsSpecifiedHiddenPower() && IsGen4SurfOptimumRequest(wildCriteria)
                            ? TryGenerateGen4WildBestNonshinyFourDeficit(enc, tr, wildCriteria, out _, out _)
                            : TryGenerateGen4FishingMethodJKBestNonshinyTwoDeficit(enc, tr, wildCriteria, out _, out _);
                if ((bestGen4Static || bestGen4Grass || bestGen4Surf || bestGen4Fishing) && attempt == 0 && Gen4ShinyDispatchAudit.Value is { } before)
                    before($"Gen4 dispatch raw found={optimizedGen4 is not null} trainerGeneration={tr.Generation} pid={optimizedGen4?.PID:X8} iv={optimizedGen4?.IV32:X8}");
                gen5Trace?.Invoke($"Gen5 attempt={attempt} candidate start");
                PK5? optimizedGen5 = bestGen5Wild && attempt == 0 && enc is EncounterSlot5 native5
                    ? TryGenerateGen5OrdinaryWildOptimum(native5, tr, gen5Criteria)
                    : bestGen5Static && attempt == 0 && enc is EncounterStatic5 nativeStatic5 &&
                        IsNativeGen5Destination(tr.Version, dest.Version)
                        ? TryGenerateGen5OrdinaryStaticOptimum(nativeStatic5, tr, gen5Criteria,
                            (uint)Util.Rand.Rand64(), out _) : null;
                uint gen5PID = optimizedGen5?.PID ?? 0;
                uint gen5IV = (optimizedGen5?.IV32 ?? 0) & 0x3FFFFFFF;
                byte gen5Gender = optimizedGen5?.Gender ?? 2;
                int gen5Ability = optimizedGen5?.Ability ?? 0;
                byte gen5Level = optimizedGen5?.MetLevel ?? 0;
                if ((bestGen5Wild || bestGen5Static) && attempt == 0)
                    Gen5WildDispatchAudit.Value?.Invoke($"Gen5 {(bestGen5Static ? "static" : "wild")} raw found={optimizedGen5 is not null}");
                // Remember the verified correlation before the shared edit
                // pipeline; the raw object may itself be mutated.
                uint optimizedPID = optimized?.PID ?? optimizedGen4?.PID ?? 0;
                uint optimizedIV = (optimized?.IV32 ?? optimizedGen4?.IV32 ?? 0) & 0x3FFFFFFF;
                uint optimizedID = optimizedGen4?.ID32 ?? 0;
                byte optimizedGender = optimizedGen4?.Gender ?? 2;
                byte optimizedLevel = optimizedGen4?.MetLevel ?? 0;
                int optimizedAbility = optimizedGen4?.Ability ?? 0;
                gen5Trace?.Invoke($"Gen5 raw construction start optimized={optimizedGen5 is not null}");
                var raw = (PKM?)optimizedGen5 ?? (PKM?)optimizedGen4 ?? optimized ?? (exactAntiX
                    ? TryGenerateClassicNegaiBoshiAntiXExact(enc, tr, requestedCriteria, out _)
                    : IsClassicWishmkrShiny(enc, criteria) && !regen.SeedFilters.Any()
                    ? TryGenerateClassicWishmkrShiny(enc, tr, criteria, out _)
                    : !regen.SeedFilters.Any() && IsClassicBerryFix(enc)
                        ? TryGenerateClassicBerryFix(enc, tr, criteria, out _)
                        : !regen.SeedFilters.Any() && IsClassicRestrictedAnti(enc)
                            ? TryGenerateClassicRestrictedAnti(enc, tr, criteria, out _)
                            : !regen.SeedFilters.Any() && IsClassicNegaiBoshi(enc)
                                ? TryGenerateClassicNegaiBoshi(enc, tr, criteria, out _)
                                : !regen.SeedFilters.Any() && IsClassicMystry(enc)
                                    ? TryGenerateClassicMystry(enc, tr, criteria, out _) ?? enc.GetPokemonFromEncounter(tr, criteria, set)
                                    : enc.GetPokemonFromEncounter(tr, criteria, set));
                gen5Trace?.Invoke($"Gen5 raw construction ready found={raw is not null}");
                if (raw is null)
                    break; // A finite distribution has no matching legal seed; try the next encounter.
                if (raw.OriginalTrainerName.Length == 0 || (enc.Context == EntityContext.Gen1 && enc is EncounterSlot1 or EncounterStatic1 && enc.Species != (ushort)Species.Porygon))
                {
                    raw.Language = tr.Language;
                    tr.ApplyTo(raw);
                }

                raw = raw.SanityCheckLocation(enc);
                if (raw.IsEgg)
                    raw.HandleEggEncounters(enc, tr);

                if (enc is (IGenerateSeed32 or IGenerateSeed64) && regen.SeedFilters.Any())
                {
                    switch (enc)
                    {
                        case IGenerateSeed32 GS32:
                            var converted = Convert.ToUInt32(regen.SeedFilters[0], 16);
                            GS32.GenerateSeed32(raw, converted);
                            if (enc is ITeraRaid9 tr9)
                            {
                                var type = Tera9RNG.GetTeraType(converted, tr9.TeraType, enc.Species, enc.Form);
                                ((PK9)raw).TeraTypeOriginal = (MoveType)type;
                                if (set.TeraType != MoveType.Any && (MoveType)type != set.TeraType && TeraTypeUtil.CanChangeTeraType(enc.Species))
                                    ((PK9)raw).SetTeraType(set.TeraType);
                            }
                            break;
                        case IGenerateSeed64 GS64:
                            var converted64 = Convert.ToUInt64(regen.SeedFilters[0], 16);
                            Seed64Compatibility.Generate(GS64, raw, tr, converted64);
                            break;
                    }
                }
                else if (optimizedGen4 is null && optimizedGen5 is null)
                {
                    gen5Trace?.Invoke("Gen5 legacy PIDIV start");
                    raw.PreSetPIDIV(enc, set, criteria);
                    gen5Trace?.Invoke("Gen5 legacy PIDIV ready");
                }

                if (dest.Generation >= 7 && raw is PK1 basepk1)
                    raw = basepk1.ConvertToPK2();

                var pk = EntityConverter.ConvertToType(raw, destType, out _);
                if (pk == null)
                    continue;

                if (dest.Generation >= 8 && HomeTrackerUtil.IsRequired(enc, pk) && !AllowHOME)
                    continue;

                gen5Trace?.Invoke("Gen5 shared edits start");
                ApplySetDetails(pk, set, dest, enc, regen, criteria, tr, preserveGen4Correlation: optimizedGen4 is not null || optimizedGen5 is not null);
                gen5Trace?.Invoke("Gen5 shared edits ready");
                if (pk is IGigantamax gmax && gmax.CanGigantamax != set.CanGigantamax)
                {
                    if (!Gigantamax.CanToggle(pk.Species, pk.Form, enc.Species, enc.Form))
                        continue;

                    gmax.CanGigantamax = set.CanGigantamax;
                }

                if (batchedit)
                {
                    pk.RefreshChecksum();
                    var b = regen.Batch;
                    EntityBatchEditor.ScreenStrings(b.Filters);
                    EntityBatchEditor.ScreenStrings(b.Instructions);
                    var modified = EntityBatchEditor.Instance.TryModifyIsSuccess(pk, b.Filters, b.Instructions);
                    if (!modified && b.Filters.Count > 0)
                        continue;

                    if (pk is G4PKM g4 && b.Instructions.Any(z => z.PropertyName == nameof(PKM.Version)))
                    {
                        // Version changes affect the split Gen4 ball storage. Re-assign the
                        // display ball after changing Version so the new origin game's byte is valid.
                        var ball = g4.Ball;
                        g4.Ball = ball;
                    }

                    pk.ApplyPostBatchFixes();
                }

                if (pk is PK1 pk1 && pk1.TradebackValid())
                {
                    if (!optimizeConstrainedIVs)
                    {
                        satisfied = LegalizationResult.Regenerated;
                        return pk;
                    }

                    int score = GetConstrainedIVScore(pk, set);
                    if (score > bestLegalScore)
                    {
                        bestLegal = pk;
                        bestLegalScore = score;
                        checkpoint?.Capture(pk);
                    }
                    continue;
                }

                gen5Trace?.Invoke("Gen5 final legality start");
                var la = new LegalityAnalysis(pk);
                gen5Trace?.Invoke($"Gen5 final legality ready valid={la.Valid}");
                if (optimizedGen4 is not null && Gen4ShinyDispatchAudit.Value is { } after)
                    after($"Gen4 dispatch final valid={la.Valid} pid={pk.PID:X8} iv={(pk as PK4)?.IV32:X8} shiny={pk.IsShiny} gender={pk.Gender} sameID={pk.ID32 == optimizedID} match={la.EncounterOriginal} report={la.Report()}");
                // The native strict route must preserve exact IVs and source
                // attribution even after the common edit pipeline.
                if (exactAntiX && (pk is not PK3 exactPk || exactPk.IsShiny ||
                    !requestedCriteria.IsSatisfiedIVs(exactPk.IV32 & 0x3FFFFFFF) ||
                    requestedCriteria.IsSpecifiedNature() && !requestedCriteria.IsSatisfiedNature(exactPk.PID) ||
                    exactPk.OriginalTrainerGender != tr.Gender ||
                    la.EncounterOriginal is not EncounterGift3 { Method: PIDType.BACD_U_AX, ID32: 30719, OriginalTrainerName: "ネガイボシ" }))
                    continue;
                if (optimized is not null && (pk is not PK3 optimizedPK || optimizedPK.IsShiny ||
                    optimizedPK.PID != optimizedPID || (optimizedPK.IV32 & 0x3FFFFFFF) != optimizedIV ||
                    optimizedPK.OriginalTrainerGender != tr.Gender ||
                    la.EncounterOriginal is not EncounterGift3 { Method: PIDType.BACD_U_AX, ID32: 30719, OriginalTrainerName: "ネガイボシ" }))
                    continue; // retry using the old path if shared edits changed the candidate
                if (optimizedGen4 is not null)
                {
                    if (pk is not PK4 optimized4 || optimized4.IsShiny != set.Shiny ||
                        optimized4.Gender != optimizedGender || optimized4.Ability != optimizedAbility ||
                        optimized4.PID != optimizedPID || (optimized4.IV32 & 0x3FFFFFFF) != optimizedIV ||
                        optimized4.ID32 != optimizedID || optimized4.ID32 != tr.ID32 ||
                        MethodFinder.Analyze(optimized4).Type != PIDType.Method_1)
                        continue;
                    if (bestGen4Grass || bestGen4Surf || bestGen4Fishing)
                    {
                        if (enc is not EncounterSlot4 requestedSlot || la.EncounterOriginal is not EncounterSlot4 actualSlot ||
                            actualSlot.Species != requestedSlot.Species || actualSlot.Form != requestedSlot.Form ||
                            actualSlot.Location != requestedSlot.Location || actualSlot.Version != requestedSlot.Version ||
                            actualSlot.Type != requestedSlot.Type || optimized4.MetLevel != optimizedLevel ||
                            actualSlot.LevelMin > optimizedLevel || actualSlot.LevelMax < optimizedLevel)
                            continue;
                        Gen4ShinyDispatchAudit.Value?.Invoke($"Gen4 {(bestGen4Fishing ? "fishing" : bestGen4Surf ? "surf" : "grass")} dispatch accepted valid={la.Valid} shiny={pk.IsShiny} gender={pk.Gender} sameID={pk.ID32 == optimizedID} score={GetConstrainedIVScore(pk, set)}");
                    }
                    else if (optimized4.Gender != 2 ||
                        enc is not EncounterStatic4 requested4 || la.EncounterOriginal is not EncounterStatic4 actual4 ||
                        actual4.Species != requested4.Species || actual4.Location != requested4.Location ||
                        actual4.Level != requested4.Level || actual4.Form != requested4.Form ||
                        actual4.IsEgg || actual4.IsRoaming)
                        continue;
                }
                if (optimizedGen5 is not null)
                {
                    if (pk is not PK5 nativePK5 || nativePK5.PID != gen5PID ||
                        (nativePK5.IV32 & 0x3FFFFFFF) != gen5IV || nativePK5.ID32 != tr.ID32 ||
                        nativePK5.Gender != gen5Gender || nativePK5.Ability != gen5Ability ||
                        nativePK5.Nature != gen5Criteria.Nature || nativePK5.IsShiny != set.Shiny ||
                        nativePK5.MetLevel != gen5Level || MonochromeRNG.GetBitXor(nativePK5, nativePK5.PID) != 0 ||
                        !IsMatchingGen5OptimizedEncounter(enc, la.EncounterOriginal))
                        continue;
                    Gen5WildDispatchAudit.Value?.Invoke($"Gen5 {(bestGen5Static ? "static" : "wild")} accepted valid={la.Valid} sameID=True score={GetConstrainedIVScore(pk, set)}");
                }
                if (la.Valid && pk.Species == set.Species)
                {
                    if (!optimizeConstrainedIVs)
                    {
                        satisfied = LegalizationResult.Regenerated;
                        return pk;
                    }

                    int score = GetConstrainedIVScore(pk, set);
                    if (score > bestLegalScore)
                    {
                        bestLegal = pk;
                        bestLegalScore = score;
                        checkpoint?.Capture(pk);
                    }
                    // A proven global score ceiling can stop the entire
                    // search, not merely this encounter. Do not use the
                    // encounter-local optimum as a global ceiling.
                    if (((bestGen4Grass || bestGen4Surf || bestGen4Fishing) && optimizedGen4 is not null || optimizedGen5 is not null) &&
                        score == GetConstrainedIVScoreUpperBound(set))
                    {
                        if (optimizedGen5 is not null)
                            Gen5WildDispatchAudit.Value?.Invoke($"Gen5 {(bestGen5Static ? "static" : "wild")} dispatch ceiling={score}");
                        else
                            Gen4ShinyDispatchAudit.Value?.Invoke($"Gen4 {(bestGen4Fishing ? "fishing" : bestGen4Surf ? "surf" : "grass")} dispatch ceiling={score}");
                        satisfied = LegalizationResult.Regenerated;
                        return pk;
                    }
                    // The verified reverse result is optimal for this encounter.
                    // Keep evaluating other encounters using the existing score.
                    if (optimized is not null || optimizedGen4 is not null || optimizedGen5 is not null)
                        break;
                    continue;
                }

                last = pk;
                Debug.WriteLine($"{(Species)pk.Species}\n{la.Report()}\n");
            }
        }

        if (bestLegal != null)
        {
            satisfied = LegalizationResult.Regenerated;
            return bestLegal;
        }

        satisfied = LegalizationResult.Failed;
        return last ?? template;
    }

    /// <summary>
    /// 从遭遇中创建基本的 <see cref="PKM"/>（包含一些特例处理，如 Jirachi 的语言调整 与 Wurmple 的演化分支）。
    /// </summary>
    /// <param name="enc">遭遇模板。</param>
    /// <param name="tr">用于生成的训练家信息。</param>
    /// <param name="criteria">生成标准（性格、IV 要求等）。</param>
    /// <param name="set">相关战斗模板（用于特殊判断）。</param>
    /// <returns>基于遭遇生成的基础 <see cref="PKM"/> 实例。</returns>
    private static PKM GetPokemonFromEncounter(this IEncounterable enc, ITrainerInfo tr, EncounterCriteria criteria, IBattleTemplate set)
    {
        if (enc is EncounterGift3 { Species: (ushort)Species.Jirachi })
        {
            if (tr.Language == (byte)LanguageID.Japanese)
                tr = tr.MutateLanguage(LanguageID.English, tr.Version);
        }
        var branch = enc.Species == (ushort)Species.Wurmple
            ? WurmpleUtil.GetWurmpleEvoGroup(set.Species) : WurmpleEvolution.None;
        var fastEgg = TryGenerateClassicShinyEgg(enc, tr, criteria, out int searched, branch);
        if (searched > 0)
            ClassicEggSearchCurrent.Value?.Record(searched, fastEgg is not null);
        var basepkm = fastEgg ?? TryGenerateClassicChannelShiny(enc, tr, criteria, out _)
            ?? enc.ConvertToPKM(tr, criteria);

        // If the encounter is a Wurmple, we need to make sure the evolution is correct.
        if (enc.Species == (int)Species.Wurmple && set.Species != (int)Species.Wurmple)
        {
            var wdest = WurmpleUtil.GetWurmpleEvoGroup(set.Species);
            while (WurmpleUtil.GetWurmpleEvoVal(basepkm.PID) != wdest)
            {
                CheckSearchBudget();
                basepkm = enc.ConvertToPKM(tr, criteria);
            }
        }

        return basepkm;
    }

    // Gen3/4 egg templates explicitly permit independent PID and IVs.
    // Preserve Core's hatch data and generated IVs, and solve the shiny PID
    // directly. Do not use this for fixed gifts, wild or static encounters.
    // Channel has a generated SID, not the recipient's TID/SID.
    // Test the three XDRNG outputs before evaluating the menu/accept history
    // or materializing a PK3. Reuse Core's complete correlated field writer.
    internal static PK3? TryGenerateClassicChannelShiny(IEncounterable encounter, ITrainerInfo trainer, EncounterCriteria criteria, out int searched)
    {
        searched = 0;
        if (encounter is not EncounterGift3 { Species: (ushort)Species.Jirachi, Method: PIDType.Channel } gift ||
            criteria.Shiny != Shiny.Always || gift.Shiny == Shiny.Never ||
            criteria.IsSpecifiedIVs() || criteria.IsSpecifiedHiddenPower() ||
            (criteria.IsSpecifiedGender() && !criteria.IsSatisfiedGender(2)))
            return null;

        CheckSearchBudget();
        const uint tid = 40122;
        const int maxCandidates = 1 << 24;
        uint start = Util.Rand32();
        PK3? template = null;
        for (int i = 0; i < maxCandidates; i++)
        {
            if ((i & 1023) == 0)
                CheckSearchBudget();
            searched++;
            uint seed = unchecked(start + (uint)i * 0x9E3779B9u);
            uint state = seed;
            uint sid = XDRNG.Next16(ref state);
            uint high = XDRNG.Next16(ref state);
            uint low = XDRNG.Next16(ref state);
            uint pid = (high << 16) | low;
            // Identical to EncounterGift3.SetValuesFromSeedChannel.
            if ((low > 7 ? 0u : 1u) != (high ^ sid ^ tid))
                pid ^= 0x80000000u;
            if (!ShinyUtil.GetIsShiny3((sid << 16) | tid, pid))
                continue;
            if (criteria.IsSpecifiedNature() && !IsClassicPIDNatureSatisfied(criteria, pid))
                continue;
            if (criteria.IsSpecifiedAbility() && !criteria.IsSatisfiedAbility((int)(pid & 1)))
                continue;
            if (!ChannelJirachi.IsPossible(seed))
                continue;

            CheckSearchBudget();
            template ??= gift.ConvertToPKM(trainer, EncounterCriteria.Unrestricted with { Shiny = Shiny.Never });
            var candidate = (PK3)template.Clone();
            EncounterGift3.SetValuesFromSeedChannel(candidate, seed);
            candidate.RefreshChecksum();
            // Confirm every generated field using the same Core legality rules.
            var analysis = new LegalityAnalysis(candidate);
            if (candidate.IsShiny && candidate.PID == pid && analysis.Valid &&
                analysis.EncounterOriginal is EncounterGift3 { Method: PIDType.Channel })
                return candidate;
        }
        return null;
    }

    private static bool IsClassicWishmkrShiny(IEncounterable encounter, EncounterCriteria criteria) =>
        encounter is EncounterGift3 { Species: (ushort)Species.Jirachi, Method: PIDType.BACD_R,
            ID32: Wishmkr.TrainerID, OriginalTrainerName: "WISHMKR", Shiny: Shiny.Random } &&
        criteria.Shiny.IsShiny();

    // Use the Core seed writer, but select by the actual generated nature.
    // The pinned Core nature-to-seed table swaps Timid and Serious.
    internal static PK3? TryGenerateClassicWishmkrShiny(IEncounterable encounter, ITrainerInfo trainer, EncounterCriteria criteria, out int searched)
    {
        searched = 0;
        if (!IsClassicWishmkrShiny(encounter, criteria) || encounter is not EncounterGift3 gift)
            return null;

        PK3? template = null;
        foreach (var seed in Wishmkr.All9)
        {
            CheckSearchBudget();
            searched++;
            uint state = seed;
            uint pid = CommonEvent3.GetRegular(ref state);
            if (!ShinyUtil.GetIsShiny3(gift.ID32, pid))
                continue;
            if (criteria.IsSpecifiedNature() && !IsClassicPIDNatureSatisfied(criteria, pid))
                continue;
            if (criteria.IsSpecifiedGender() && !criteria.IsSatisfiedGender(2))
                continue;
            if (criteria.IsSpecifiedAbility() && !criteria.IsSatisfiedAbility((int)(pid & 1)))
                continue;
            uint iv32 = ClassicEraRNG.GetSequentialIVs(ref state);
            if (criteria.IsSpecifiedIVs() && !criteria.IsSatisfiedIVs(iv32))
                continue;
            if (criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(iv32))
                continue;

            template ??= gift.ConvertToPKM(trainer, EncounterCriteria.Unrestricted with { Shiny = Shiny.Never });
            var candidate = (PK3)template.Clone();
            EncounterGift3.GenerateWishmkr(candidate, seed);
            candidate.RefreshAbility((int)(candidate.PID & 1));
            candidate.RefreshChecksum();
            var analysis = new LegalityAnalysis(candidate);
            if (candidate.IsShiny && candidate.PID == pid && analysis.Valid &&
                analysis.EncounterOriginal is EncounterGift3 { Method: PIDType.BACD_R, ID32: Wishmkr.TrainerID })
                return candidate;
        }
        return null;
    }

    private static bool IsClassicMystry(IEncounterable encounter) =>
        encounter is EncounterGift3 { Species: (ushort)Species.Mew, Method: PIDType.BACD_M,
            ID32: 6930, OriginalTrainerName: "MYSTRY", Shiny: Shiny.Never };

    // The released distribution has 86 roots, five sibling positions per root,
    // except 0x6065 where only the released sibling is accepted by Core.
    private static readonly Lazy<uint[]> ClassicMystrySeeds = new(() =>
    {
        var seeds = new List<uint>(426);
        for (int rootIndex = 0; rootIndex < 86; rootIndex++)
        {
            uint root = MystryMew.GetSeed(rootIndex);
            uint seed = root;
            for (int sibling = 0; sibling < 5; sibling++, seed = LCRNG.Next5(seed))
            {
                if (MystryMew.IsValidSeed(root, sibling))
                    seeds.Add(seed);
            }
        }
        return seeds.ToArray();
    });

    internal static PK3? TryGenerateClassicMystry(IEncounterable encounter, ITrainerInfo trainer, EncounterCriteria criteria, out int searched)
    {
        searched = 0;
        if (!IsClassicMystry(encounter) || encounter is not EncounterGift3 gift ||
            criteria.Shiny.IsShiny() || (criteria.IsSpecifiedGender() && !criteria.IsSatisfiedGender(2)))
            return null;

        CheckSearchBudget();
        var seeds = ClassicMystrySeeds.Value;
        int start = (int)(Util.Rand32() % (uint)seeds.Length);
        PK3? template = null;
        for (int i = 0; i < seeds.Length; i++)
        {
            if ((i & 31) == 0)
                CheckSearchBudget();
            searched++;
            uint seed = seeds[(start + i) % seeds.Length];
            uint state = seed;
            uint pid = CommonEvent3.GetRegular(ref state);
            if (ShinyUtil.GetIsShiny3(gift.ID32, pid))
                continue;
            if (criteria.IsSpecifiedNature() && !IsClassicPIDNatureSatisfied(criteria, pid))
                continue;
            if (criteria.IsSpecifiedAbility() && !criteria.IsSatisfiedAbility((int)(pid & 1)))
                continue;
            uint iv32 = ClassicEraRNG.GetSequentialIVs(ref state);
            if (criteria.IsSpecifiedIVs() && !criteria.IsSatisfiedIVs(iv32))
                continue;
            if (criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(iv32))
                continue;

            CheckSearchBudget();
            template ??= gift.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
            var candidate = (PK3)template.Clone();
            if (!gift.GenerateSeed32(candidate, seed))
                continue;
            candidate.OriginalTrainerGender = (byte)CommonEvent3.GetGenderBit0(LCRNG.Next5(seed) >> 16);
            candidate.RefreshAbility((int)(candidate.PID & 1));
            candidate.RefreshChecksum();
            var analysis = new LegalityAnalysis(candidate);
            if (!candidate.IsShiny && candidate.PID == pid &&
                (candidate.IV32 & 0x3FFFFFFF) == iv32 && analysis.Valid &&
                analysis.EncounterOriginal is EncounterGift3 { Method: PIDType.BACD_M, ID32: 6930 })
                return candidate;
        }
        return null;
    }

    private static bool IsClassicBerryFix(IEncounterable encounter) =>
        encounter is EncounterGift3 { Species: (ushort)Species.Zigzagoon, Method: PIDType.BACD_RBCD,
            Shiny: Shiny.Always, ID32: 21121 or 30317,
            OriginalTrainerGender: GiftGender3.RandD3_0 or GiftGender3.RandD3_1 };

    internal static PK3? TryGenerateClassicBerryFix(IEncounterable encounter, ITrainerInfo trainer, EncounterCriteria criteria, out int searched)
    {
        searched = 0;
        if (!IsClassicBerryFix(encounter) || encounter is not EncounterGift3 gift || criteria.Shiny == Shiny.Never)
            return null;

        CheckSearchBudget();
        uint idXor = (gift.ID32 & 0xFFFF) ^ (gift.ID32 >> 16);
        uint gender = gift.OriginalTrainerGender == GiftGender3.RandD3_0 ? 0u : 1u;
        const int count = 214;
        int start = (int)(Util.Rand32() % count);
        PK3? template = null;
        for (int i = 0; i < count; i++)
        {
            if ((i & 31) == 0)
                CheckSearchBudget();
            searched++;
            uint seed = (uint)((start + i) % count);
            if (CommonEvent3.GetGenderBit0(LCRNG.Next6(seed) >> 16) != gender)
                continue;
            uint state = seed;
            uint pid = CommonEvent3.GetForceShiny(ref state, idXor);
            if (criteria.IsSpecifiedNature() && !IsClassicPIDNatureSatisfied(criteria, pid))
                continue;
            if (criteria.IsSpecifiedAbility() && !criteria.IsSatisfiedAbility((int)(pid & 1)))
                continue;
            uint iv32 = ClassicEraRNG.GetSequentialIVs(ref state);
            if (criteria.IsSpecifiedIVs() && !criteria.IsSatisfiedIVs(iv32))
                continue;
            if (criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(iv32))
                continue;

            CheckSearchBudget();
            template ??= gift.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
            var candidate = (PK3)template.Clone();
            if (!gift.GenerateSeed32(candidate, seed))
                continue;
            candidate.OriginalTrainerGender = (byte)gender;
            candidate.RefreshAbility((int)(candidate.PID & 1));
            candidate.RefreshChecksum();
            if (criteria.IsSpecifiedGender() && !criteria.IsSatisfiedGender(candidate.Gender))
                continue;
            var analysis = new LegalityAnalysis(candidate);
            // Old Core rejects some mathematically valid seeds. Never bypass
            // its verifier or return an invalid candidate on that Core.
            if (candidate.IsShiny && candidate.PID == pid &&
                (candidate.IV32 & 0x3FFFFFFF) == iv32 && analysis.Valid &&
                analysis.EncounterOriginal is EncounterGift3 actual &&
                actual.Method == PIDType.BACD_RBCD && actual.ID32 == gift.ID32 &&
                actual.OriginalTrainerGender == gift.OriginalTrainerGender)
                return candidate;
        }
        return null;
    }

    // Restricted anti-shiny non-egg distributions in the pinned Core all
    // use one of these six OT rules. Unknown rules and explicit seeds retain
    // their existing path. Keep final Core legality as the acceptance gate.
    private static bool IsClassicRestrictedAnti(IEncounterable encounter) =>
        encounter is EncounterGift3
        {
            Method: PIDType.BACD_R_A, Shiny: Shiny.Never, IsEgg: false, Version: GameVersion.R,
            OriginalTrainerGender: GiftGender3.Only0 or GiftGender3.Only1 or GiftGender3.RandD3
                or GiftGender3.RandS3 or GiftGender3.RandS7 or GiftGender3.RandSG15,
        };

    private static byte GetClassicRestrictedAntiOTGender(GiftGender3 rule, uint postIVState) =>
        (byte)(rule switch
        {
            GiftGender3.Only0 => 0u,
            GiftGender3.Only1 => 1u,
            GiftGender3.RandD3 => CommonEvent3.GetGenderBit0(LCRNG.Next(postIVState) >> 16),
            GiftGender3.RandS3 => CommonEvent3.GetGenderBit3(LCRNG.Next(postIVState) >> 16),
            GiftGender3.RandS7 => CommonEvent3.GetGenderBit7(LCRNG.Next(postIVState) >> 16),
            GiftGender3.RandSG15 => CommonEvent3.GetGenderBit15(LCRNG.Next2(postIVState) >> 16),
            _ => throw new ArgumentOutOfRangeException(nameof(rule)),
        });

    internal static PK3? TryGenerateClassicRestrictedAnti(IEncounterable encounter, ITrainerInfo trainer, EncounterCriteria criteria, out int searched)
    {
        searched = 0;
        if (!IsClassicRestrictedAnti(encounter) || encounter is not EncounterGift3 gift || criteria.Shiny.IsShiny())
            return null;

        CheckSearchBudget();
        const int count = 1 << 16;
        uint start = Util.Rand32() & 0xFFFF;
        uint idXor = (gift.ID32 & 0xFFFF) ^ (gift.ID32 >> 16);
        PK3? template = null;
        for (int i = 0; i < count; i++)
        {
            if ((i & 255) == 0)
                CheckSearchBudget();
            searched++;
            uint seed = (start + (uint)i) & 0xFFFF;
            uint state = seed;
            uint pid = CommonEvent3.GetRegularAntishiny(ref state, idXor);
            if (criteria.IsSpecifiedNature() && !IsClassicPIDNatureSatisfied(criteria, pid))
                continue;
            uint iv32 = ClassicEraRNG.GetSequentialIVs(ref state);
            if (criteria.IsSpecifiedIVs() && !criteria.IsSatisfiedIVs(iv32))
                continue;
            if (criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(iv32))
                continue;

            CheckSearchBudget();
            template ??= gift.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
            var candidate = (PK3)template.Clone();
            if (!gift.GenerateSeed32(candidate, seed))
                continue;
            candidate.OriginalTrainerGender = GetClassicRestrictedAntiOTGender(gift.OriginalTrainerGender, state);
            candidate.RefreshAbility((int)(candidate.PID & 1));
            candidate.RefreshChecksum();
            if (criteria.IsSpecifiedGender() && !criteria.IsSatisfiedGender(candidate.Gender))
                continue;
            if (criteria.IsSpecifiedAbility() && !criteria.IsSatisfiedAbility(candidate.AbilityNumber >> 1))
                continue;

            var analysis = new LegalityAnalysis(candidate);
            if (!candidate.IsShiny && candidate.PID == pid &&
                (candidate.IV32 & 0x3FFFFFFF) == iv32 && analysis.Valid &&
                analysis.EncounterOriginal is EncounterGift3 actual &&
                actual.Method == PIDType.BACD_R_A && actual.ID32 == gift.ID32 &&
                actual.OriginalTrainerName == gift.OriginalTrainerName &&
                actual.OriginalTrainerGender == gift.OriginalTrainerGender)
                return candidate;
        }
        return null;
    }

    private static bool IsClassicRestrictedEventEgg(IEncounterable encounter) =>
        encounter is EncounterGift3
        {
            IsEgg: true, Method: PIDType.BACD_R, Version: GameVersion.R,
            ID32: 50318, OriginalTrainerName: "ポケパーク",
            OriginalTrainerGender: GiftGender3.Only0,
            Species: 54 or 172 or 174 or 222 or 276 or 283 or 293 or 300 or 311 or 312 or 325 or 327 or 331 or 341 or 360,
        };

    internal static PK3? TryGenerateClassicRestrictedEventEgg(IEncounterable encounter, ITrainerInfo trainer, EncounterCriteria criteria, out int searched)
    {
        searched = 0;
        if (!IsClassicRestrictedEventEgg(encounter) || encounter is not EncounterGift3 gift)
            return null;
        // Hatched Skitty is legal but both pinned Core modes attribute it to
        // the overlapping AZUSA event. Do not claim exact source identity.
        if (trainer.Generation != 3 && gift.Species == (ushort)Species.Skitty)
            return null;

        CheckSearchBudget();
        var template = gift.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
        bool isEgg = template.IsEgg;
        uint start = Util.Rand32() & 0xFFFF;
        for (int i = 0; i < 65536; i++)
        {
            if ((i & 255) == 0)
                CheckSearchBudget();
            searched++;
            uint seed = (start + (uint)i) & 0xFFFF;
            uint state = seed;
            uint pid = CommonEvent3.GetRegular(ref state);
            uint xor = (template.ID32 & 0xFFFF) ^ (template.ID32 >> 16) ^ (pid & 0xFFFF) ^ (pid >> 16);
            bool shiny = xor < 8;
            if (criteria.Shiny == Shiny.Never && shiny)
                continue;
            if (criteria.Shiny.IsShiny() && !shiny)
                continue;
            if (criteria.Shiny == Shiny.AlwaysSquare && xor != 0 ||
                criteria.Shiny == Shiny.AlwaysStar && xor == 0)
                continue;
            if (criteria.IsSpecifiedNature() && !IsClassicPIDNatureSatisfied(criteria, pid))
                continue;
            uint iv32 = ClassicEraRNG.GetSequentialIVs(ref state);
            if (criteria.IsSpecifiedIVs() && !criteria.IsSatisfiedIVs(iv32))
                continue;
            if (criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(iv32))
                continue;

            CheckSearchBudget();
            var candidate = (PK3)template.Clone();
            if (!gift.GenerateSeed32(candidate, seed))
                continue;
            // The Core seed writer overwrites all IV32 bits, including egg state.
            candidate.IsEgg = isEgg;
            candidate.RefreshAbility((int)(candidate.PID & 1));
            candidate.RefreshChecksum();
            if (criteria.IsSpecifiedGender() && !criteria.IsSatisfiedGender(candidate.Gender))
                continue;
            if (criteria.IsSpecifiedAbility() && !criteria.IsSatisfiedAbility(candidate.AbilityNumber >> 1))
                continue;
            var analysis = new LegalityAnalysis(candidate);
            if (candidate.PID == pid && (candidate.IV32 & 0x3FFFFFFF) == iv32 &&
                candidate.IsEgg == isEgg && candidate.FlagIsEgg == isEgg &&
                candidate.ID32 == template.ID32 && candidate.IsShiny == shiny && analysis.Valid &&
                analysis.EncounterOriginal is EncounterGift3 actual &&
                actual.Method == PIDType.BACD_R && actual.IsEgg && actual.ID32 == gift.ID32 &&
                actual.OriginalTrainerName == gift.OriginalTrainerName)
                return candidate;
        }
        return null;
    }

    // The 2003 Negai Boshi table has only one result. Its restricted origin
    // advances two RNG calls before generating the anti-shiny PID and IVs.
    private static bool IsClassicNegaiBoshi(IEncounterable encounter) =>
        encounter is EncounterGift3
        {
            Species: (ushort)Species.Jirachi, Version: GameVersion.R,
            IsEgg: false, Method: PIDType.BACD_TA, ID32: 30719,
            OriginalTrainerName: "ネガイボシ", OriginalTrainerGender: GiftGender3.Only0,
            Shiny: Shiny.Never,
        };

    internal static PK3? TryGenerateClassicNegaiBoshi(IEncounterable encounter, ITrainerInfo trainer, EncounterCriteria criteria, out int searched)
    {
        searched = 0;
        if (!IsClassicNegaiBoshi(encounter) || encounter is not EncounterGift3 gift || criteria.Shiny.IsShiny())
            return null;

        CheckSearchBudget();
        uint start = Util.Rand32() & 0xFFFF;
        uint idXor = (gift.ID32 & 0xFFFF) ^ (gift.ID32 >> 16);
        PK3? template = null;
        for (int i = 0; i < 65536; i++)
        {
            if ((i & 255) == 0)
                CheckSearchBudget();
            searched++;
            uint origin = (start + (uint)i) & 0xFFFF;
            uint seed = LCRNG.Next2(origin);
            uint state = seed;
            uint pid = CommonEvent3.GetRegularAntishiny(ref state, idXor);
            if (criteria.IsSpecifiedNature() && !IsClassicPIDNatureSatisfied(criteria, pid))
                continue;
            uint iv32 = ClassicEraRNG.GetSequentialIVs(ref state);
            if (criteria.IsSpecifiedIVs() && !criteria.IsSatisfiedIVs(iv32))
                continue;
            if (criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(iv32))
                continue;
            CheckSearchBudget();
            template ??= gift.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
            var candidate = (PK3)template.Clone();
            if (!gift.GenerateSeed32(candidate, seed))
                continue;
            candidate.OriginalTrainerGender = 0;
            candidate.RefreshAbility((int)(candidate.PID & 1));
            candidate.RefreshChecksum();
            if (criteria.IsSpecifiedGender() && !criteria.IsSatisfiedGender(candidate.Gender))
                continue;
            if (criteria.IsSpecifiedAbility() && !criteria.IsSatisfiedAbility(candidate.AbilityNumber >> 1))
                continue;
            var analysis = new LegalityAnalysis(candidate);
            if (!candidate.IsShiny && candidate.PID == pid &&
                (candidate.IV32 & 0x3FFFFFFF) == iv32 && analysis.Valid &&
                analysis.EncounterOriginal is EncounterGift3
                {
                    Method: PIDType.BACD_TA, ID32: 30719,
                    OriginalTrainerName: "ネガイボシ", OriginalTrainerGender: GiftGender3.Only0,
                })
                return candidate;
        }
        return null;
    }

    private static bool IsClassicFifthAnniversaryEgg(IEncounterable encounter) =>
        encounter is EncounterGift3
        {
            IsEgg: true, Version: GameVersion.R, OriginalTrainerName: "オヤＮＡＭＥ",
            OriginalTrainerGender: GiftGender3.Only0, ID32: uint.MaxValue,
        } gift && (gift.Method == PIDType.BACD_TA && gift.Shiny == Shiny.Random &&
            gift.Species is 172 or 280 or 359 or 371 ||
            gift.Method == PIDType.BACD_TS && gift.Shiny == Shiny.Always && gift.Species == 172);

    private static int FifthAnniversaryBucket(uint index, bool wish, bool shiny) =>
        index == 0 ? (wish ? 2 : 0) + (shiny ? 1 : 0) : (int)(index * 2 + 2 + (wish ? 1u : 0u));

    private static readonly Lazy<uint[][]> FifthAnniversarySeeds = new(() =>
    {
        var lists = new List<uint>[10];
        for (int i = 0; i < lists.Length; i++)
            lists[i] = new List<uint>();
        for (uint origin = 0; origin < 65536; origin++)
        {
            var (index, wish, shiny) = PCJPFifthAnniversary.GetResult((ushort)origin);
            lists[FifthAnniversaryBucket(index, wish, shiny)].Add(LCRNG.Next2(origin));
        }
        return lists.Select(list => list.ToArray()).ToArray();
    });

    // Native-only pilot. A later-generation trainer changes the egg's IDs
    // after PID creation, so the hatched route must be audited separately.
    internal static PK3? TryGenerateClassicFifthAnniversaryEgg(IEncounterable encounter, ITrainerInfo trainer, EncounterCriteria criteria, out int searched)
    {
        searched = 0;
        if (!IsClassicFifthAnniversaryEgg(encounter) || encounter is not EncounterGift3 gift || trainer.Generation != 3)
            return null;
        bool forced = gift.Method == PIDType.BACD_TS;
        if (forced && criteria.Shiny == Shiny.Never)
            return null;
        CheckSearchBudget();
        var seeds = FifthAnniversarySeeds.Value[FifthAnniversaryBucket(
            PCJPFifthAnniversary.GetIndex(gift.Species), gift.Moves.Contains((ushort)Move.Wish), forced)];
        var template = gift.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
        if (!template.IsEgg)
            return null;
        uint idXor = (template.ID32 & 0xFFFF) ^ (template.ID32 >> 16);
        int start = (int)(Util.Rand32() % (uint)seeds.Length);
        for (int i = 0; i < seeds.Length; i++)
        {
            if ((i & 127) == 0)
                CheckSearchBudget();
            searched++;
            uint seed = seeds[(start + i) % seeds.Length];
            uint state = seed;
            uint pid = forced ? CommonEvent3.GetForceShiny(ref state, idXor) : CommonEvent3.GetRegular(ref state);
            uint xor = idXor ^ (pid & 0xFFFF) ^ (pid >> 16);
            bool shiny = xor < 8;
            if (criteria.Shiny == Shiny.Never && shiny || criteria.Shiny.IsShiny() && !shiny ||
                criteria.Shiny == Shiny.AlwaysSquare && xor != 0 || criteria.Shiny == Shiny.AlwaysStar && xor == 0)
                continue;
            if (criteria.IsSpecifiedNature() && !IsClassicPIDNatureSatisfied(criteria, pid))
                continue;
            uint iv32 = ClassicEraRNG.GetSequentialIVs(ref state);
            if (criteria.IsSpecifiedIVs() && !criteria.IsSatisfiedIVs(iv32))
                continue;
            if (criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(iv32))
                continue;
            CheckSearchBudget();
            var candidate = (PK3)template.Clone();
            if (!gift.GenerateSeed32(candidate, seed))
                continue;
            candidate.IsEgg = true;
            candidate.RefreshAbility((int)(candidate.PID & 1));
            candidate.RefreshChecksum();
            if (criteria.IsSpecifiedGender() && !criteria.IsSatisfiedGender(candidate.Gender))
                continue;
            if (criteria.IsSpecifiedAbility() && !criteria.IsSatisfiedAbility(candidate.AbilityNumber >> 1))
                continue;
            var analysis = new LegalityAnalysis(candidate);
            if (candidate.IsEgg && candidate.FlagIsEgg && candidate.PID == pid &&
                (candidate.IV32 & 0x3FFFFFFF) == iv32 && candidate.ID32 == template.ID32 &&
                candidate.IsShiny == shiny && analysis.Valid &&
                analysis.EncounterOriginal is EncounterGift3 actual &&
                actual.IsEgg && actual.Method == gift.Method && actual.Species == gift.Species &&
                actual.OriginalTrainerName == gift.OriginalTrainerName && actual.Moves.Equals(gift.Moves))
                return candidate;
        }
        return null;
    }

    private static bool IsClassicNegaiBoshiAntiX(IEncounterable encounter) =>
        encounter is EncounterGift3
        {
            Species: (ushort)Species.Jirachi, Version: GameVersion.RS,
            IsEgg: false, Method: PIDType.BACD_U_AX, ID32: 30719,
            OriginalTrainerName: "ネガイボシ", OriginalTrainerGender: GiftGender3.Recipient,
            Shiny: Shiny.Never,
        };

    // All six exact IVs uniquely constrain a small set of pre-IV states.
    // Reverse the two actual PID draws, excluding rejected A values (<8).
    // Any earlier skipped A draws lead to the same PID/IV, so they do not
    // need to be enumerated. Keep full Core validation as the final gate.
    internal static PK3? TryGenerateClassicNegaiBoshiAntiXExact(IEncounterable encounter, ITrainerInfo trainer, EncounterCriteria criteria, out int searched)
    {
        searched = 0;
        if (!IsClassicNegaiBoshiAntiX(encounter) || encounter is not EncounterGift3 gift ||
            criteria.Shiny.IsShiny() || !criteria.IsSpecifiedIVsAll())
            return null;
        CheckSearchBudget();
        Span<uint> states = stackalloc uint[LCRNG.MaxCountSeedsIV];
        int count = LCRNGReversal.GetSeedsIVs(states,
            (uint)criteria.IV_HP, (uint)criteria.IV_ATK, (uint)criteria.IV_DEF,
            (uint)criteria.IV_SPA, (uint)criteria.IV_SPD, (uint)criteria.IV_SPE);
        uint idXor = (gift.ID32 & 0xFFFF) ^ (gift.ID32 >> 16);
        PK3? template = null;
        for (int i = 0; i < count; i++)
        {
            CheckSearchBudget();
            searched++;
            uint origin = LCRNG.Prev2(states[i]);
            if ((LCRNG.Next(origin) >> 16) < 8)
                continue;
            uint state = origin;
            uint pid = CommonEvent3.GetAntishiny(ref state, idXor);
            if (state != states[i] || criteria.IsSpecifiedNature() && !criteria.IsSatisfiedNature(pid))
                continue;
            uint iv32 = ClassicEraRNG.GetSequentialIVs(ref state);
            if (!criteria.IsSatisfiedIVs(iv32) || criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(iv32))
                continue;
            template ??= gift.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
            var candidate = (PK3)template.Clone();
            if (!gift.GenerateSeed32(candidate, origin))
                continue;
            candidate.RefreshAbility((int)(candidate.PID & 1));
            candidate.RefreshChecksum();
            if (criteria.IsSpecifiedGender() && !criteria.IsSatisfiedGender(candidate.Gender))
                continue;
            if (criteria.IsSpecifiedAbility() && !criteria.IsSatisfiedAbility(candidate.AbilityNumber >> 1))
                continue;
            var analysis = new LegalityAnalysis(candidate);
            if (!candidate.IsShiny && candidate.PID == pid &&
                (candidate.IV32 & 0x3FFFFFFF) == iv32 &&
                candidate.OriginalTrainerGender == trainer.Gender && analysis.Valid &&
                analysis.EncounterOriginal is EncounterGift3
                {
                    Method: PIDType.BACD_U_AX, ID32: 30719,
                    OriginalTrainerName: "ネガイボシ", OriginalTrainerGender: GiftGender3.Recipient,
                })
                return candidate;
        }
        return null;
    }

    // Research-only: maximize the number of 31s first, then the IV sum.
    // This bounded pilot covers an all-31 target with at most one lowered IV.
    // Do not route competitive zeroes, partial IV targets or other encounters here.
    internal static PK3? TryGenerateClassicNegaiBoshiAntiXBestIV(IEncounterable encounter, ITrainerInfo trainer,
        EncounterCriteria criteria, out int patterns, out int searched)
    {
        patterns = searched = 0;
        if (!IsClassicNegaiBoshiAntiX(encounter) || criteria.Shiny.IsShiny() ||
            criteria.IV_HP != 31 || criteria.IV_ATK != 31 || criteria.IV_DEF != 31 ||
            criteria.IV_SPA != 31 || criteria.IV_SPD != 31 || criteria.IV_SPE != 31)
            return null;
        return TryGenerateClassicNegaiBoshiAntiXBestIVCore(encounter, trainer, criteria, out patterns, out searched);
    }

    // Keep competitive zeroes hard constraints. Only all-31 remaining stats
    // are supported in this research pilot; no production dispatch.
    internal static PK3? TryGenerateClassicNegaiBoshiAntiXCompetitiveIV(IEncounterable encounter, ITrainerInfo trainer,
        EncounterCriteria criteria, out int patterns, out int searched)
    {
        patterns = searched = 0;
        if (!IsClassicNegaiBoshiAntiX(encounter) || criteria.Shiny.IsShiny() ||
            criteria.IV_HP != 31 || criteria.IV_DEF != 31 || criteria.IV_SPA != 31 || criteria.IV_SPD != 31 ||
            criteria.IV_ATK is not (0 or 31) || criteria.IV_SPE is not (0 or 31) ||
            criteria.IV_ATK != 0 && criteria.IV_SPE != 0)
            return null;
        return TryGenerateClassicNegaiBoshiAntiXBestIVCore(encounter, trainer, criteria, out patterns, out searched);
    }

    private static PK3? TryGenerateClassicNegaiBoshiAntiXBestIVCore(IEncounterable encounter, ITrainerInfo trainer,
        EncounterCriteria criteria, out int patterns, out int searched)
    {
        patterns = searched = 0;
        CheckSearchBudget();
        patterns++;
        var exact = TryGenerateClassicNegaiBoshiAntiXExact(encounter, trainer, criteria, out int count);
        searched += count;
        if (exact is not null)
            return exact;
        // Visit every one-stat deficit pattern in descending sum order.
        // A hit is optimal under perfect-count-first scoring with fixed zeroes;
        // patterns lowering more than one nonzero stat score lower.
        for (int deficit = 1; deficit <= 31; deficit++)
        {
            sbyte value = (sbyte)(31 - deficit);
            for (int stat = 0; stat < 6; stat++)
            {
                if (stat == 1 && criteria.IV_ATK == 0 || stat == 5 && criteria.IV_SPE == 0)
                    continue;
                CheckSearchBudget();
                var request = stat switch
                {
                    0 => criteria with { IV_HP = value },
                    1 => criteria with { IV_ATK = value },
                    2 => criteria with { IV_DEF = value },
                    3 => criteria with { IV_SPA = value },
                    4 => criteria with { IV_SPD = value },
                    _ => criteria with { IV_SPE = value },
                };
                patterns++;
                var candidate = TryGenerateClassicNegaiBoshiAntiXExact(encounter, trainer, request, out count);
                searched += count;
                if (candidate is not null)
                    return candidate;
            }
        }
        return null; // no multi-stat deficit search in this bounded pilot
    }

    // Research-only Gen4 pilot for ordinary genderless static Method 1
    // encounters. Exclude roaming, eggs, fixed nature, forced shiny chains,
    // Pokewalker, and special fateful gifts. No random retry on a miss.
    internal static PK4? TryGenerateGen4StaticMethod1Exact(IEncounterable encounter, ITrainerInfo trainer,
        EncounterCriteria criteria, out int searched)
    {
        searched = 0;
        if (encounter is not EncounterStatic4 enc || enc.IsEgg || enc.IsRoaming ||
            enc.FatefulEncounter || enc.Species == (ushort)Species.Pichu ||
            enc.Shiny == Shiny.Always || enc.Nature != Nature.Random ||
            trainer.Generation != 4 || !criteria.IsSpecifiedIVsAll() ||
            enc.Shiny == Shiny.Never && criteria.Shiny.IsShiny())
            return null;
        var pi = PersonalTable.HGSS[enc.Species];
        if (pi.Gender != 255)
            return null;

        CheckSearchBudget();
        Span<uint> states = stackalloc uint[LCRNG.MaxCountSeedsIV];
        int count = LCRNGReversal.GetSeedsIVs(states,
            (uint)criteria.IV_HP, (uint)criteria.IV_ATK, (uint)criteria.IV_DEF,
            (uint)criteria.IV_SPA, (uint)criteria.IV_SPD, (uint)criteria.IV_SPE);
        PK4? template = null;
        for (int i = 0; i < count; i++)
        {
            CheckSearchBudget();
            searched++;
            uint state = LCRNG.Prev2(states[i]);
            uint pid = ClassicEraRNG.GetSequentialPID(ref state);
            if (state != states[i] || ShinyUtil.GetIsShiny3(trainer.ID32, pid) != criteria.Shiny.IsShiny() ||
                criteria.IsSpecifiedNature() && !criteria.IsSatisfiedNature(pid))
                continue;
            var gender = EntityGender.GetFromPIDAndRatio(pid, pi.Gender);
            int ability = (int)(pid & 1);
            if (criteria.IsSpecifiedGender() && !criteria.IsSatisfiedGender(gender) ||
                criteria.IsSpecifiedAbility() && !criteria.IsSatisfiedAbility(ability))
                continue;
            uint iv32 = ClassicEraRNG.GetSequentialIVs(ref state);
            if (!criteria.IsSatisfiedIVs(iv32) ||
                criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(iv32))
                continue;
            template ??= enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
            var pk = (PK4)template.Clone();
            pk.PID = pid;
            pk.IV32 = iv32;
            pk.Gender = gender;
            pk.RefreshAbility(ability);
            pk.ResetPartyStats();
            pk.RefreshChecksum();
            var la = new LegalityAnalysis(pk);
            if (la.Valid && MethodFinder.Analyze(pk).Type == PIDType.Method_1 &&
                la.EncounterOriginal is EncounterStatic4 matched &&
                matched.Species == enc.Species && matched.Location == enc.Location &&
                matched.Level == enc.Level && matched.Form == enc.Form &&
                !matched.IsEgg && !matched.IsRoaming)
                return pk;
        }
        return null;
    }

    /// <summary>
    /// Bounded identity repair for supported native historical encounters.
    /// Keep the source's exact IVs, nature, ability, gender, moves and encounter;
    /// only copy the solved PID into an already identity-edited detached clone.
    /// No random regeneration or alternate encounter fallback on a miss.
    /// </summary>
    public static PKM? TryRepairNativeHistoricalOT(PKM source, PKM identityCandidate, ITrainerInfo trainer, out int searched)
    {
        searched = 0;
        if (source is not (PK3 or PK4) || source.GetType() != identityCandidate.GetType() ||
            source.Generation != source.Format || trainer.Generation != source.Format ||
            source.Version != identityCandidate.Version || source.Version != trainer.Version ||
            source.FatefulEncounter || source.Species != identityCandidate.Species ||
            source.Form != identityCandidate.Form ||
            identityCandidate.ID32 != trainer.ID32 ||
            identityCandidate.OriginalTrainerName != trainer.OT)
            return null;

        var original = new LegalityAnalysis(source);
        if (!original.Valid || original.EncounterOriginal is IFixedTrainer { IsFixedTrainer: true })
            return null;

        if (source is PK3 pk3 && original.EncounterOriginal is (EncounterStatic3 or EncounterSlot3))
            return TryRepairGen3NativeCorrelation(pk3, identityCandidate, trainer.ID32, original, source.IsShiny, source.Nature, source.Gender, out searched);

        var criteria = EncounterCriteria.Unrestricted with
        {
            Nature = source.Nature,
            Shiny = source.IsShiny ? Shiny.Always : Shiny.Never,
            IV_HP = (sbyte)source.IV_HP, IV_ATK = (sbyte)source.IV_ATK,
            IV_DEF = (sbyte)source.IV_DEF, IV_SPE = (sbyte)source.IV_SPE,
            IV_SPA = (sbyte)source.IV_SPA, IV_SPD = (sbyte)source.IV_SPD,
        };

        // The static solver checks at most six reversed IV states. The egg
        // solver has its own 8192-candidate bound and cooperative deadline.
        if (Timeout <= 0)
            return null;
        using var budget = EnterSearchBudget(Timeout, CancellationToken.None);
        PKM? solved;
        try
        {
            solved = source is PK4 && original.EncounterOriginal is EncounterStatic4
                ? TryGenerateGen4StaticMethod1Exact(original.EncounterOriginal, trainer, criteria, out searched)
                : source is PK4 && original.EncounterOriginal is EncounterSlot4
                    ? TryGenerateGen4GrassMethodJKExact(original.EncounterOriginal, trainer, criteria, out searched)
                    : source.IsShiny && original.EncounterOriginal is (EncounterEgg3 or EncounterEgg4)
                        ? TryGenerateClassicShinyEgg(original.EncounterOriginal, trainer, criteria, out searched)
                        : null;
            if (solved is null || InvocationExpired())
                return null;
        }
        catch (LegalizationDeadlineException)
        {
            return null;
        }

        var result = identityCandidate.Clone();
        result.PID = solved.PID;
        if (result.IsShiny != source.IsShiny || result.Nature != source.Nature ||
            result.Gender != source.Gender || result.Ability != source.Ability ||
            result.IV_HP != source.IV_HP || result.IV_ATK != source.IV_ATK ||
            result.IV_DEF != source.IV_DEF || result.IV_SPE != source.IV_SPE ||
            result.IV_SPA != source.IV_SPA || result.IV_SPD != source.IV_SPD)
            return null;
        result.RefreshChecksum();
        var final = new LegalityAnalysis(result);
        return final.Valid && Equals(final.EncounterOriginal, original.EncounterOriginal) ? result : null;
    }

    // Preserve the original Method 1/2/4 correlation, including the native
    // wild slot and encounter lead constraints checked by Core.
    private static PKM? TryRepairGen3NativeCorrelation(PK3 source, PKM identityCandidate,
        uint targetID32, LegalityAnalysis original, bool shiny, Nature nature, int gender, out int searched, uint? requestedIV32 = null)
    {
        searched = 0;
        if (Timeout <= 0 ||
            original.EncounterOriginal is EncounterStatic3 { IsRoaming: true } ||
            original.EncounterOriginal.IsEgg)
            return null;
        var method = MethodFinder.Analyze(source).Type;
        bool unown = method is PIDType.Method_1_Unown or PIDType.Method_2_Unown or PIDType.Method_3_Unown or PIDType.Method_4_Unown;
        if (unown != (source.Species == (ushort)Species.Unown))
            return null;
        var baseMethod = method switch
        {
            PIDType.Method_1_Unown => PIDType.Method_1,
            PIDType.Method_2_Unown => PIDType.Method_2,
            PIDType.Method_3_Unown => PIDType.Method_3,
            PIDType.Method_4_Unown => PIDType.Method_4,
            _ => method
        };
        if (baseMethod is not (PIDType.Method_1 or PIDType.Method_2 or PIDType.Method_3 or PIDType.Method_4))
            return null;
        using var budget = ActiveBudget.Value is null ? EnterSearchBudget(Timeout, CancellationToken.None) : null;
        uint targetIV = requestedIV32 ?? source.IV32;
        // Skip reversal can have a different maximum than adjacent reversal;
        // reserve a conservative bounded buffer for both.
        Span<uint> states = stackalloc uint[32];
        int count = baseMethod == PIDType.Method_4
            ? LCRNGReversalSkip.GetSeedsIVs(states, targetIV & 31, (targetIV >> 5) & 31,
                (targetIV >> 10) & 31, (targetIV >> 20) & 31, (targetIV >> 25) & 31, (targetIV >> 15) & 31)
            : LCRNGReversal.GetSeedsIVs(states, targetIV & 31, (targetIV >> 5) & 31,
                (targetIV >> 10) & 31, (targetIV >> 20) & 31, (targetIV >> 25) & 31, (targetIV >> 15) & 31);
        try
        {
            foreach (uint ivOrigin in states[..count])
            {
                CheckSearchBudget();
                searched++;
                uint state = baseMethod is PIDType.Method_2 or PIDType.Method_3
                    ? LCRNG.Prev3(ivOrigin) : LCRNG.Prev2(ivOrigin);
                uint first = LCRNG.Next16(ref state);
                if (baseMethod == PIDType.Method_3)
                    state = LCRNG.Next(state);
                uint second = LCRNG.Next16(ref state);
                uint pid = unown ? (first << 16) | second : (second << 16) | first;
                if (pid % 25 != (uint)nature ||
                    ShinyUtil.GetIsShiny3(targetID32, pid) != shiny ||
                    EntityGender.GetFromPID(source.Species, pid) != gender ||
                    (pid & 1) != (source.PID & 1))
                    continue;
                var result = identityCandidate.Clone();
                result.PID = pid;
                if (requestedIV32 is uint requested)
                {
                    ((PK3)result).IV32 = requested;
                    result.ResetPartyStats();
                }
                result.RefreshChecksum();
                if (result.Nature != nature || result.Gender != gender ||
                    result.Form != source.Form || result.Ability != source.Ability || result.IsShiny != shiny ||
                    ((PK3)result).IV32 != targetIV || MethodFinder.Analyze(result).Type != method)
                    continue;
                var final = new LegalityAnalysis(result);
                if (final.Valid && Equals(final.EncounterOriginal, original.EncounterOriginal))
                    return result;
            }
        }
        catch (LegalizationDeadlineException)
        {
            return null;
        }
        return null;
    }

    /// <summary>
    /// Exact-IV native Gen3 attribute search, preserving the original method,
    /// trainer, ability, form and encounter. No random or relaxed-IV fallback.
    /// </summary>
    public static PKM? TryChangeNativeGen3Attributes(PKM source, bool shiny, Nature nature, int gender, out int searched)
    {
        searched = 0;
        if (Timeout <= 0 || source is not PK3 pk3 || source.Generation != source.Format ||
            source.IsEgg || source.FatefulEncounter || (uint)nature >= 25 || (uint)gender > 2 ||
            (source.IsShiny == shiny && source.Nature == nature && source.Gender == gender))
            return null;
        var original = new LegalityAnalysis(source);
        if (!original.Valid || original.EncounterOriginal is IFixedTrainer { IsFixedTrainer: true } ||
            original.EncounterOriginal is not (EncounterStatic3 or EncounterSlot3))
            return null;
        return TryRepairGen3NativeCorrelation(pk3, source, source.ID32, original, shiny, nature, gender, out searched);
    }

    /// <summary>
    /// Opt-in native Gen3 joint attributes with exact-IV first and a bounded
    /// nearest single-stat adjustment. Zero IVs are locked (e.g. Trick Room).
    /// Distance is absolute change, not maximum IV sum. No multi-stat claim.
    /// </summary>
    public static PKM? TryChangeNativeGen3AttributesClosest(PKM source, bool shiny, Nature nature,
        int gender, int maxDistance, out int patterns, out int searched)
    {
        patterns = searched = 0;
        if (Timeout <= 0 || source is not PK3 pk3 || source.Generation != source.Format ||
            source.IsEgg || source.FatefulEncounter || (uint)nature >= 25 || (uint)gender > 2 ||
            (uint)maxDistance > 31 ||
            (source.IsShiny == shiny && source.Nature == nature && source.Gender == gender))
            return null;
        var original = new LegalityAnalysis(source);
        if (!original.Valid || original.EncounterOriginal is IFixedTrainer { IsFixedTrainer: true } ||
            original.EncounterOriginal is not (EncounterStatic3 or EncounterSlot3) ||
            original.EncounterOriginal is EncounterStatic3 { IsRoaming: true })
            return null;
        using var budget = EnterSearchBudget(Timeout, CancellationToken.None);
        uint iv = pk3.IV32;
        try
        {
            patterns++;
            var exact = TryRepairGen3NativeCorrelation(pk3, source, source.ID32, original,
                shiny, nature, gender, out int count);
            searched += count;
            if (exact is not null)
                return InvocationExpired() ? null : exact;
            for (int distance = 1; distance <= maxDistance; distance++)
            {
                for (int stat = 0; stat < 6; stat++)
                {
                    int shift = stat * 5;
                    int current = (int)((iv >> shift) & 31);
                    if (current == 0)
                        continue;
                    // Prefer an increase when two equally distant IVs are available.
                    for (int sign = 1; sign >= -1; sign -= 2)
                    {
                        int value = current + sign * distance;
                        if ((uint)value > 31)
                            continue;
                        CheckSearchBudget();
                        uint request = (iv & ~(31u << shift)) | ((uint)value << shift);
                        patterns++;
                        var candidate = TryRepairGen3NativeCorrelation(pk3, source, source.ID32, original,
                            shiny, nature, gender, out count, request);
                        searched += count;
                        if (candidate is not null)
                            return InvocationExpired() ? null : candidate;
                    }
                }
            }
        }
        catch (LegalizationDeadlineException) { return null; }
        return null;
    }

    /// <summary>
    /// Exact-IV joint edits for native ordinary Gen4 fixed-level grass encounters.
    /// Keep the original capture, identity, moves, level, ability and form.
    /// </summary>
    public static PKM? TryChangeNativeGen4GrassAttributes(PKM source, bool shiny, Nature nature, int gender, out int searched) =>
        TryChangeNativeGen4WildAttributesClosest(source, shiny, nature, gender, 0, out _, out searched);

    public static PKM? TryChangeNativeGen4WildAttributesClosest(PKM source, bool shiny, Nature nature, int gender,
        int maxDistance, out int patterns, out int searched)
    {
        patterns = searched = 0;
        if (Timeout <= 0 || source is not PK4 pk4 || source.Generation != source.Format ||
            source.IsEgg || source.FatefulEncounter || (uint)nature >= 25 || (uint)gender > 2 || (uint)maxDistance > 31 ||
            (source.IsShiny == shiny && source.Nature == nature && source.Gender == gender) ||
            MethodFinder.Analyze(source).Type != PIDType.Method_1)
            return null;
        var original = new LegalityAnalysis(source);
        if (!original.Valid || original.EncounterOriginal is not EncounterSlot4 enc ||
            source.Species != enc.Species || source.Form != enc.Form ||
            source.MetLevel < enc.LevelMin || source.MetLevel > enc.LevelMax ||
            (enc.Type != SlotType4.Grass && !IsOrdinaryGen4WaterAttributeSlot(enc)))
            return null;
        var trainer = new SimpleTrainerInfo(source.Version) { OT = source.OriginalTrainerName,
            TID16 = source.TID16, SID16 = source.SID16, Gender = source.OriginalTrainerGender, Language = source.Language };
        var criteria = EncounterCriteria.Unrestricted with
        {
            Shiny = shiny ? Shiny.Always : Shiny.Never, Nature = nature, Gender = (Gender)gender,
            Ability = (source.PID & 1) == 0 ? AbilityPermission.OnlyFirst : AbilityPermission.OnlySecond,
            IV_HP = (sbyte)source.IV_HP, IV_ATK = (sbyte)source.IV_ATK, IV_DEF = (sbyte)source.IV_DEF,
            IV_SPE = (sbyte)source.IV_SPE, IV_SPA = (sbyte)source.IV_SPA, IV_SPD = (sbyte)source.IV_SPD,
        };
        using var budget = EnterSearchBudget(Timeout, CancellationToken.None);
        try
        {
            patterns++;
            var result = Solve(criteria, out int count);
            searched += count;
            if (result is not null)
                return InvocationExpired() ? null : result;
            uint iv = pk4.IV32;
            for (int distance = 1; distance <= maxDistance; distance++)
            for (int stat = 0; stat < 6; stat++)
            {
                int current = (int)((iv >> (stat * 5)) & 31);
                if (current == 0)
                    continue;
                for (int sign = 1; sign >= -1; sign -= 2)
                {
                    int value = current + sign * distance;
                    if ((uint)value > 31)
                        continue;
                    CheckSearchBudget();
                    var request = stat switch
                    {
                        0 => criteria with { IV_HP = (sbyte)value },
                        1 => criteria with { IV_ATK = (sbyte)value },
                        2 => criteria with { IV_DEF = (sbyte)value },
                        3 => criteria with { IV_SPE = (sbyte)value },
                        4 => criteria with { IV_SPA = (sbyte)value },
                        _ => criteria with { IV_SPD = (sbyte)value },
                    };
                    patterns++;
                    result = Solve(request, out count);
                    searched += count;
                    if (result is not null)
                        return InvocationExpired() ? null : result;
                }
            }
            return null;
        }
        catch (LegalizationDeadlineException) { return null; }

        PK4? Solve(EncounterCriteria request, out int count) => enc.Type switch
        {
            SlotType4.Surf => TryGenerateGen4SurfMethodJKExact(enc, trainer, request, source.MetLevel, out count, pk4),
            SlotType4.Grass => TryGenerateGen4GrassMethodJKExact(enc, trainer, request, out count, pk4),
            _ => TryGenerateGen4FishingMethodJKExact(enc, trainer, request, source.MetLevel, out count, pk4),
        };
    }

    /// <summary>
    /// Exact-IV shiny toggle for native Gen3 and ordinary Gen4 static/grass encounters.
    /// The original identity and all other attributes are mandatory.
    /// </summary>
    public static PKM? TryToggleNativeStaticShiny(PKM source, bool shiny, out int searched)
    {
        searched = 0;
        if (source is PK3)
            return TryChangeNativeGen3Attributes(source, shiny, source.Nature, source.Gender, out searched);
        if (source is PK4 && new LegalityAnalysis(source).EncounterOriginal is EncounterSlot4)
            return TryChangeNativeGen4GrassAttributes(source, shiny, source.Nature, source.Gender, out searched);
        if (Timeout <= 0 || source is not (PK3 or PK4) || source.IsShiny == shiny ||
            source.IsEgg || source.FatefulEncounter || source.Generation != source.Format ||
            MethodFinder.Analyze(source).Type != PIDType.Method_1)
            return null;
        var original = new LegalityAnalysis(source);
        if (!original.Valid || original.EncounterOriginal is IFixedTrainer { IsFixedTrainer: true } ||
            (source is PK3 && original.EncounterOriginal is not EncounterStatic3 { IsRoaming: false, IsEgg: false }) ||
            (source is PK4 && original.EncounterOriginal is not EncounterStatic4 { IsRoaming: false, IsEgg: false, FatefulEncounter: false }))
            return null;
        Span<uint> states = stackalloc uint[32];
        int count = LCRNGReversal.GetSeedsIVs(states, (uint)source.IV_HP, (uint)source.IV_ATK,
            (uint)source.IV_DEF, (uint)source.IV_SPA, (uint)source.IV_SPD, (uint)source.IV_SPE);
        using var budget = EnterSearchBudget(Timeout, CancellationToken.None);
        try
        {
            foreach (uint origin in states[..count])
            {
                CheckSearchBudget();
                searched++;
                uint state = LCRNG.Prev2(origin);
                uint pid = ClassicEraRNG.GetSequentialPID(ref state);
                if (pid % 25 != (uint)source.Nature || (pid & 1) != (source.PID & 1) ||
                    ShinyUtil.GetIsShiny3(source.ID32, pid) != shiny ||
                    EntityGender.GetFromPID(source.Species, pid) != source.Gender)
                    continue;
                var candidate = source.Clone();
                candidate.PID = pid;
                candidate.RefreshChecksum();
                if (candidate.IsShiny != shiny || candidate.Nature != source.Nature ||
                    candidate.Gender != source.Gender || candidate.Ability != source.Ability ||
                    candidate.Form != source.Form || MethodFinder.Analyze(candidate).Type != PIDType.Method_1)
                    continue;
                var final = new LegalityAnalysis(candidate);
                if (final.Valid && Equals(final.EncounterOriginal, original.EncounterOriginal))
                    return candidate;
            }
        }
        catch (LegalizationDeadlineException)
        {
            return null;
        }
        return null;
    }

    // One immutable mathematical index, keyed by the exact target XOR.
    // All 25 natures and both PID parity values share one bounded build.
    // No trainer identity, PKM, encounter or legality result is retained.
    private readonly record struct HistoricalIVFrame(uint PID, uint IV);
    private sealed record HistoricalIVIndex(uint Xor, PIDType Method, HistoricalIVFrame[][] Buckets);
    private static HistoricalIVIndex? historicalIVIndex;
    internal static void ResetHistoricalIVIndex() => Interlocked.Exchange(ref historicalIVIndex, null);

    private static HistoricalIVIndex GetHistoricalIVIndex(uint xor, out int pidKeys, PIDType method = PIDType.Method_1)
    {
        pidKeys = 0;
        CheckSearchBudget();
        var cached = Volatile.Read(ref historicalIVIndex);
        if (cached is not null && cached.Xor == xor && cached.Method == method)
            return cached;

        var buckets = new List<HistoricalIVFrame>[50];
        for (int i = 0; i < buckets.Length; i++)
            buckets[i] = new List<HistoricalIVFrame>();
        Span<uint> states = stackalloc uint[32];
        for (uint key = 0; key < (1u << 19); key++)
        {
            if ((key & 1023) == 0)
                CheckSearchBudget();
            pidKeys++;
            uint low = key >> 3;
            uint high = low ^ xor ^ (key & 7);
            uint pid = (high << 16) | low;
            int bucket = (int)(pid % 25 * 2 + (pid & 1));
            int count = method == PIDType.Method_3
                ? LCRNGReversalSkip.GetSeeds(states, low << 16, high << 16)
                : LCRNGReversal.GetSeeds(states, low << 16, high << 16);
            foreach (uint seed in states[..count])
            {
                uint state = seed;
                uint a = LCRNG.Next16(ref state);
                if (method == PIDType.Method_3)
                    state = LCRNG.Next(state);
                uint b = LCRNG.Next16(ref state);
                if ((a | (b << 16)) != pid)
                    continue;
                if (method == PIDType.Method_2)
                    state = LCRNG.Next(state);
                uint iv1 = LCRNG.Next16(ref state) & 0x7FFF;
                if (method == PIDType.Method_4)
                    state = LCRNG.Next(state);
                uint iv2 = LCRNG.Next16(ref state) & 0x7FFF;
                buckets[bucket].Add(new HistoricalIVFrame(pid, iv1 | (iv2 << 15)));
            }
        }
        var index = new HistoricalIVIndex(xor, method, buckets.Select(x => x.ToArray()).ToArray());
        CheckSearchBudget();
        Interlocked.Exchange(ref historicalIVIndex, index);
        return index;
    }

    /// <summary>
    /// Explicit IV-relaxation research path for native shiny Method 1 static
    /// encounters. Preserve zero IVs, nature, gender, ability and encounter.
    /// Minimize total absolute IV distance, then maximize IV sum. Return no
    /// result on deadline rather than claiming a partially searched optimum.
    /// </summary>
    public static PKM? TryRepairNativeHistoricalOTClosestIV(PKM source, PKM identityCandidate,
        ITrainerInfo trainer, out int pidKeys, out int correlatedStates) =>
        TryFindNativeHistoricalShinyClosestIV(source, identityCandidate, trainer, source.Nature,
            source.Gender, true, out pidKeys, out correlatedStates);

    /// <summary>
    /// Explicit full shiny-PID-domain nearest IV search for ordinary native
    /// Method 1 statics. Keep the trainer, encounter and zero IV locks.
    /// </summary>
    public static PKM? TryChangeNativeStaticShinyClosestIV(PKM source, Nature nature, int gender,
        out int pidKeys, out int correlatedStates)
    {
        pidKeys = correlatedStates = 0;
        if (source is not (PK3 or PK4) || (uint)nature >= 25 || (uint)gender > 2 ||
            (source.IsShiny && source.Nature == nature && source.Gender == gender))
            return null;
        var trainer = new SimpleTrainerInfo(source.Version) { OT = source.OriginalTrainerName,
            TID16 = source.TID16, SID16 = source.SID16, Gender = source.OriginalTrainerGender, Language = source.Language };
        return TryFindNativeHistoricalShinyClosestIV(source, source, trainer, nature, gender,
            false, out pidKeys, out correlatedStates);
    }

    /// <summary>
    /// Full fixed-identity shiny PID search for native Gen3 ordinary wild
    /// Method 1/2/3/4 and Gen4 ordinary fixed-level grass encounters.
    /// </summary>
    public static PKM? TryChangeNativeWildShinyClosestIV(PKM source, Nature nature, int gender,
        out int pidKeys, out int correlatedStates)
    {
        pidKeys = correlatedStates = 0;
        if (source is not (PK3 or PK4) || (uint)nature >= 25 || (uint)gender > 2 ||
            (source.IsShiny && source.Nature == nature && source.Gender == gender))
            return null;
        var trainer = new SimpleTrainerInfo(source.Version) { OT = source.OriginalTrainerName,
            TID16 = source.TID16, SID16 = source.SID16, Gender = source.OriginalTrainerGender, Language = source.Language };
        return TryFindNativeHistoricalShinyClosestIV(source, source, trainer, nature, gender,
            false, out pidKeys, out correlatedStates, wild: true);
    }

    private static PKM? TryFindNativeHistoricalShinyClosestIV(PKM source, PKM identityCandidate,
        ITrainerInfo trainer, Nature nature, int gender, bool requireOriginalShiny,
        out int pidKeys, out int correlatedStates, bool wild = false)
    {
        pidKeys = correlatedStates = 0;
        if (Timeout <= 0 || source is not (PK3 or PK4) || (requireOriginalShiny && !source.IsShiny) ||
            source.IsEgg || source.FatefulEncounter || source.Generation != source.Format ||
            source.GetType() != identityCandidate.GetType() || trainer.Generation != source.Format ||
            source.Version != trainer.Version || source.Version != identityCandidate.Version ||
            source.Species != identityCandidate.Species || source.Form != identityCandidate.Form ||
            identityCandidate.ID32 != trainer.ID32 || identityCandidate.OriginalTrainerName != trainer.OT)
            return null;

        var original = new LegalityAnalysis(source);
        if (!original.Valid || original.EncounterOriginal is IFixedTrainer { IsFixedTrainer: true })
            return null;
        var method = MethodFinder.Analyze(source).Type;
        if (!wild)
        {
            if (method != PIDType.Method_1 ||
                source is PK3 && original.EncounterOriginal is not EncounterStatic3 { IsRoaming: false, IsEgg: false } ||
                source is PK4 && original.EncounterOriginal is not EncounterStatic4 { IsRoaming: false, IsEgg: false, FatefulEncounter: false })
                return null;
        }
        else if (source is PK3)
        {
            if (original.EncounterOriginal is not EncounterSlot3 slot ||
                slot.Species == (ushort)Species.Unown || source.Species == (ushort)Species.Unown ||
                method is not (PIDType.Method_1 or PIDType.Method_2 or PIDType.Method_3 or PIDType.Method_4))
                return null;
        }
        else
        {
            if (original.EncounterOriginal is not EncounterSlot4 slot || method != PIDType.Method_1 ||
                slot.FixedBall != Ball.None ||
                slot.IsRerollMinimum31 || source.Species != slot.Species || source.Form != slot.Form ||
                source.MetLevel < slot.LevelMin || source.MetLevel > slot.LevelMax ||
                slot.Form != 0 || slot.Species == (ushort)Species.Unown ||
                PersonalTable.HGSS[slot.Species].FormCount > 1)
                return null;
            bool hgss = slot.Version is GameVersion.HG or GameVersion.SS;
            if (!hgss && slot.Version is not (GameVersion.D or GameVersion.P or GameVersion.Pt))
                return null;
            bool randomLevel = hgss ? MethodK.IsLevelRand(slot) : MethodJ.IsLevelRand(slot);
            if (slot.Type == SlotType4.Grass)
            {
                if (slot.LevelMin != slot.LevelMax || randomLevel)
                    return null;
            }
            else if (!IsOrdinaryGen4WaterAttributeSlot(slot))
                return null;
        }

        uint originalIV = (source is PK3 p3 ? p3.IV32 : ((PK4)source).IV32) & 0x3FFFFFFF;
        uint xor = (uint)(trainer.TID16 ^ trainer.SID16);
        int bestScore = int.MaxValue;
        PKM? best = null;
        using var budget = EnterSearchBudget(Timeout, CancellationToken.None);
        try
        {
            var index = GetHistoricalIVIndex(xor, out pidKeys, method);
            var frames = index.Buckets[(int)nature * 2 + (int)(source.PID & 1)];
            int inspected = 0;
            foreach (var frame in frames)
            {
                if ((inspected++ & 1023) == 0)
                    CheckSearchBudget();
                uint pid = frame.PID;
                if (EntityGender.GetFromPID(source.Species, pid) != gender)
                    continue;
                correlatedStates++;
                uint iv = frame.IV;
                int distance = 0, sum = 0;
                bool valid = true;
                for (int stat = 0; stat < 6; stat++)
                {
                    int before = (int)((originalIV >> (stat * 5)) & 31);
                    int after = (int)((iv >> (stat * 5)) & 31);
                    if (before == 0 && after != 0)
                    {
                        valid = false;
                        break;
                    }
                    distance += Math.Abs(before - after);
                    sum += after;
                }
                if (!valid)
                    continue;
                int score = distance * 256 + 186 - sum;
                if (score >= bestScore)
                    continue;

                if (wild && original.EncounterOriginal is EncounterSlot4 slot &&
                    !HasNativeGen4WildFrame(slot, pid, iv, source.MetLevel))
                    continue;

                var candidate = identityCandidate.Clone();
                candidate.PID = pid;
                if (candidate is PK3 pk3)
                    pk3.IV32 = (pk3.IV32 & 0xC0000000) | iv;
                else if (candidate is PK4 pk4)
                {
                    pk4.IV32 = (pk4.IV32 & 0xC0000000) | iv;
                    pk4.Gender = (byte)gender;
                }
                candidate.ResetPartyStats();
                candidate.RefreshChecksum();
                if (!candidate.IsShiny || candidate.Nature != nature ||
                    candidate.Gender != gender || candidate.Ability != source.Ability ||
                    candidate.Form != source.Form || MethodFinder.Analyze(candidate).Type != method)
                    continue;
                var final = new LegalityAnalysis(candidate);
                if (!final.Valid || !Equals(final.EncounterOriginal, original.EncounterOriginal))
                    continue;
                best = candidate;
                bestScore = score;
            }
            return InvocationExpired() ? null : best;
        }
        catch (LegalizationDeadlineException)
        {
            return null;
        }
    }

    // Verify the exact PID/IV pair against the same native lead recovery
    // used by the shared Method J/K core. Fishing consumes the bite
    // and level calls even for a fixed-level slot.
    private static bool HasNativeGen4WildFrame(EncounterSlot4 enc, uint pid, uint iv, byte level)
    {
        bool hgss = enc.Version is GameVersion.HG or GameVersion.SS;
        Span<uint> states = stackalloc uint[LCRNG.MaxCountSeedsIV];
        int count = LCRNGReversal.GetSeedsIVs(states, iv & 31, (iv >> 5) & 31,
            (iv >> 10) & 31, (iv >> 20) & 31, (iv >> 25) & 31, (iv >> 15) & 31);
        foreach (uint state in states[..count])
        {
            uint origin = LCRNG.Prev2(state);
            uint replay = origin;
            if (ClassicEraRNG.GetSequentialPID(ref replay) != pid || replay != state)
                continue;
            if (enc.Type == SlotType4.Grass)
            {
                var grass = hgss ? MethodK.GetSeed(enc, origin) : MethodJ.GetSeed(enc, origin);
                if (grass.IsValid)
                    return true;
                continue;
            }
            var exact = new Gen4CaptureLevel(level, level);
            var lead = hgss ? MethodK.GetSeed(enc, origin, exact) : MethodJ.GetSeed(enc, origin, exact);
            if (!lead.IsValid)
                continue;
            uint roll = hgss
                ? MethodK.SkipToLevelRand(enc, lead.Seed, lead.Lead)
                : MethodJ.SkipToLevelRand(enc, lead.Seed);
            uint actual = hgss
                ? MethodK.GetRandomLevel(enc, roll >> 16, lead.Lead)
                : MethodJ.GetRandomLevel(enc, roll >> 16, lead.Lead);
            if (actual == level)
                return true;
        }
        return false;
    }

    // Research-only: exhaust the fixed identity's 19-bit shiny PID domain.
    // Maximize count of perfect IVs, then sum, with optional immutable zeroes.
    // Never change the recipient identity or silently return a nonshiny result.
    internal static PK4? TryGenerateGen4StaticMethod1BestShiny(IEncounterable encounter, ITrainerInfo trainer,
        EncounterCriteria criteria, out int pidKeys, out int searched)
    {
        pidKeys = searched = 0;
        if (encounter is not EncounterStatic4 enc || enc.IsEgg || enc.IsRoaming || enc.FatefulEncounter ||
            enc.Species == (ushort)Species.Pichu || enc.Shiny is Shiny.Always or Shiny.Never ||
            enc.Nature != Nature.Random || trainer.Generation != 4 ||
            PersonalTable.HGSS[enc.Species].Gender != 255 || criteria.Shiny != Shiny.Always ||
            !criteria.IsSpecifiedNature() || criteria.IV_HP != 31 || criteria.IV_DEF != 31 ||
            criteria.IV_SPA != 31 || criteria.IV_SPD != 31 ||
            criteria.IV_ATK is not (0 or 31) || criteria.IV_SPE is not (0 or 31))
            return null;
        CheckSearchBudget();
        uint idXor = (uint)(trainer.TID16 ^ trainer.SID16);
        Span<uint> seeds = stackalloc uint[LCRNG.MaxCountSeedsIV];
        PK4? best = null;
        int bestScore = -1;
        for (uint key = 0; key < (1u << 19); key++)
        {
            if ((key & 1023) == 0)
                CheckSearchBudget();
            pidKeys++;
            uint low = key >> 3;
            uint high = low ^ idXor ^ (key & 7);
            uint pid = (high << 16) | low;
            if (!IsClassicPIDNatureSatisfied(criteria, pid) ||
                criteria.IsSpecifiedAbility() && !criteria.IsSatisfiedAbility((int)(pid & 1)))
                continue;
            int count = LCRNGReversal.GetSeeds(seeds, low << 16, high << 16);
            for (int i = 0; i < count; i++)
            {
                searched++;
                uint state = seeds[i];
                if (ClassicEraRNG.GetSequentialPID(ref state) != pid)
                    continue;
                uint iv = ClassicEraRNG.GetSequentialIVs(ref state);
                if (criteria.IV_ATK == 0 && ((iv >> 5) & 31) != 0 ||
                    criteria.IV_SPE == 0 && ((iv >> 15) & 31) != 0 ||
                    criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(iv))
                    continue;
                int score = 0;
                for (int stat = 0; stat < 6; stat++)
                {
                    int value = (int)((iv >> (stat * 5)) & 31);
                    score += value + (value == 31 ? 256 : 0);
                }
                if (score <= bestScore)
                    continue;
                var request = criteria with
                {
                    IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                    IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                    IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
                };
                var candidate = TryGenerateGen4StaticMethod1Exact(enc, trainer, request, out _);
                if (candidate is null)
                    continue;
                best = candidate;
                bestScore = score;
            }
        }
        return best;
    }

    // One immutable raw index per most recently used identity XOR. No PKM,
    // trainer identity, or encounter legality is cached. Publish only after
    // the entire domain is evaluated, and build outside any lock.
    private sealed record Gen4ShinyRawIndex(uint IdentityXor, uint[] IVs, int[] Scores);
    private static Gen4ShinyRawIndex? gen4ShinyRawIndex;
    // Scoped diagnostic sink for the pilot's end-to-end regression. No
    // production logging or trainer identity output unless a test opts in.
    internal static readonly AsyncLocal<Action<string>?> Gen4ShinyDispatchAudit = new();

    internal static PK4? TryGenerateGen4StaticMethod1BestShinyIndexed(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, out bool cacheHit, out bool usedIndex, out int pidKeys)
    {
        cacheHit = usedIndex = false;
        pidKeys = 0;
        if (encounter is not EncounterStatic4 enc || enc.IsEgg || enc.IsRoaming || enc.FatefulEncounter ||
            enc.Species == (ushort)Species.Pichu || enc.Shiny is Shiny.Always or Shiny.Never ||
            enc.Nature != Nature.Random || trainer.Generation != 4 ||
            PersonalTable.HGSS[enc.Species].Gender != 255 || criteria.Shiny != Shiny.Always ||
            !criteria.IsSpecifiedNature() || (uint)criteria.Nature >= 25 ||
            criteria.IV_HP != 31 || criteria.IV_DEF != 31 || criteria.IV_SPA != 31 || criteria.IV_SPD != 31 ||
            criteria.IV_ATK is not (0 or 31) || criteria.IV_SPE is not (0 or 31))
            return null;
        CheckSearchBudget();
        // The index does not encode these request filters. The existing
        // exhaustive solver remains authoritative for constrained queries.
        if (criteria.IsSpecifiedAbility() || criteria.IsSpecifiedHiddenPower())
            return TryGenerateGen4StaticMethod1BestShiny(enc, trainer, criteria, out pidKeys, out _);

        uint xor = (uint)(trainer.TID16 ^ trainer.SID16);
        var index = Volatile.Read(ref gen4ShinyRawIndex);
        cacheHit = index is not null && index.IdentityXor == xor;
        if (!cacheHit)
        {
            index = BuildGen4ShinyRawIndex(xor);
            pidKeys = 1 << 19;
            Interlocked.Exchange(ref gen4ShinyRawIndex, index);
        }

        int mask = (criteria.IV_ATK == 0 ? 1 : 0) | (criteria.IV_SPE == 0 ? 2 : 0);
        int row = mask * 25 + (int)criteria.Nature;
        if (index!.Scores[row] >= 0)
        {
            uint iv = index.IVs[row];
            var request = criteria with
            {
                IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
            };
            // A legal result at the raw mathematical upper bound proves
            // optimality for this particular encounter and identity.
            var result = TryGenerateGen4StaticMethod1Exact(enc, trainer, request, out _);
            if (result is not null)
            {
                usedIndex = true;
                return result;
            }
        }

        // The mathematical maximum may be illegal for a specific source.
        // Do not infer no legal result from a failed maximum.
        var fallback = TryGenerateGen4StaticMethod1BestShiny(enc, trainer, criteria, out int keys, out _);
        pidKeys += keys;
        return fallback;
    }

    private static Gen4ShinyRawIndex BuildGen4ShinyRawIndex(uint xor)
    {
        uint[] ivs = new uint[100];
        int[] scores = new int[100];
        Array.Fill(scores, -1);
        Span<uint> seeds = stackalloc uint[LCRNG.MaxCountSeedsIV];
        for (uint key = 0; key < (1u << 19); key++)
        {
            if ((key & 1023) == 0)
                CheckSearchBudget();
            uint low = key >> 3;
            uint high = low ^ xor ^ (key & 7);
            uint pid = (high << 16) | low;
            int nature = (int)(pid % 25);
            int count = LCRNGReversal.GetSeeds(seeds, low << 16, high << 16);
            for (int i = 0; i < count; i++)
            {
                uint state = seeds[i];
                if (ClassicEraRNG.GetSequentialPID(ref state) != pid)
                    continue;
                uint iv = ClassicEraRNG.GetSequentialIVs(ref state);
                int score = 0;
                for (int stat = 0; stat < 6; stat++)
                {
                    int value = (int)((iv >> (stat * 5)) & 31);
                    score += value + (value == 31 ? 256 : 0);
                }
                for (int mask = 0; mask < 4; mask++)
                {
                    if ((mask & 1) != 0 && ((iv >> 5) & 31) != 0 ||
                        (mask & 2) != 0 && ((iv >> 15) & 31) != 0)
                        continue;
                    int row = mask * 25 + nature;
                    if (score <= scores[row])
                        continue;
                    scores[row] = score;
                    ivs[row] = iv;
                }
            }
        }
        CheckSearchBudget();
        return new Gen4ShinyRawIndex(xor, ivs, scores);
    }

    // Research-only bounded nonshiny solver. Exact first, then one lowered
    // target-31 stat in ascending deficit order. Any accepted result is
    // optimal by perfect-count then sum; a miss is not a proof of no solution.
    internal static PK4? TryGenerateGen4StaticMethod1BestNonshiny(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, out int patterns, out int searched)
    {
        patterns = searched = 0;
        if (encounter is not EncounterStatic4 enc || enc.IsEgg || enc.IsRoaming ||
            enc.FatefulEncounter || enc.Species == (ushort)Species.Pichu ||
            enc.Shiny == Shiny.Always || enc.Nature != Nature.Random ||
            trainer.Generation != 4 || PersonalTable.HGSS[enc.Species].Gender != 255 ||
            criteria.Shiny != Shiny.Never || !criteria.IsSpecifiedNature() ||
            criteria.IV_HP != 31 || criteria.IV_DEF != 31 ||
            criteria.IV_SPA != 31 || criteria.IV_SPD != 31 ||
            criteria.IV_ATK is not (0 or 31) || criteria.IV_SPE is not (0 or 31))
            return null;
        CheckSearchBudget();
        patterns++;
        var exact = TryGenerateGen4StaticMethod1Exact(enc, trainer, criteria, out int count);
        searched += count;
        if (exact is not null)
            return exact;

        for (int deficit = 1; deficit <= 31; deficit++)
        {
            sbyte iv = (sbyte)(31 - deficit);
            for (int stat = 0; stat < 6; stat++)
            {
                if (stat == 1 && criteria.IV_ATK == 0 || stat == 3 && criteria.IV_SPE == 0)
                    continue;
                CheckSearchBudget();
                var request = stat switch
                {
                    0 => criteria with { IV_HP = iv },
                    1 => criteria with { IV_ATK = iv },
                    2 => criteria with { IV_DEF = iv },
                    3 => criteria with { IV_SPE = iv },
                    4 => criteria with { IV_SPA = iv },
                    _ => criteria with { IV_SPD = iv },
                };
                patterns++;
                var result = TryGenerateGen4StaticMethod1Exact(enc, trainer, request, out count);
                searched += count;
                if (result is not null)
                    return result;
            }
        }
        return null;
    }

    // Research-only Method J/K regular fixed-level grass encounters.
    // The PID/IV relationship is Method 1, but the origin must also admit
    // a valid J/K encounter frame. Do not use random fallback on a miss.
    // Explicit slot allowlist from the five-version dual-Core exact and
    // optimum audits. Do not widen to random levels or untested slot types.
    private static bool IsVerifiedGen4GrassSlot(EncounterSlot4 enc)
    {
        var key = (enc.Species, enc.Location, enc.SlotNumber, enc.LevelMin);
        if (enc.Version is GameVersion.D or GameVersion.P or GameVersion.Pt)
        {
            if (key is (399, 16, 1, 2) or (399, 17, 1, 3) or
                (396, 16, 0, 2) or (396, 17, 2, 4) or
                (403, 17, 0, 3) or (403, 18, 1, 4))
                return true;
            return enc.Version == GameVersion.Pt
                ? key is (401, 16, 3, 3) or (401, 17, 3, 3)
                : key is (401, 17, 3, 3) or (401, 18, 3, 4);
        }
        return enc.Version is (GameVersion.HG or GameVersion.SS) &&
            key is ((16, 149, 0, 2) or (16, 150, 1, 3) or
                (19, 149, 1, 2) or (19, 151, 1, 5) or
                (161, 149, 4, 3) or (161, 177, 1, 3) or
                (163, 149, 0, 2) or (163, 150, 0, 3));
    }

    internal static PK4? TryGenerateGen4GrassMethodJKExact(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, out int searched, PK4? nativeSource = null)
    {
        searched = 0;
        if (encounter is not EncounterSlot4 enc || enc.Type != SlotType4.Grass ||
            enc.LevelMin != enc.LevelMax || enc.FixedBall != Ball.None ||
            enc.IsRerollMinimum31 || enc.Species == (ushort)Species.Unown ||
            enc.Form != 0 || PersonalTable.HGSS[enc.Species].FormCount > 1 ||
            trainer.Generation != 4 || !criteria.IsSpecifiedIVsAll() ||
            criteria.Shiny is not (Shiny.Always or Shiny.Never) ||
            criteria.IsSpecifiedLevelRange() && !criteria.IsSatisfiedLevelRange(enc.LevelMin))
            return null;

        bool hgss = enc.Version is GameVersion.HG or GameVersion.SS;
        if (!hgss && enc.Version is not (GameVersion.D or GameVersion.P or GameVersion.Pt))
            return null;
        if (hgss ? MethodK.IsLevelRand(enc) : MethodJ.IsLevelRand(enc))
            return null;

        return TryGenerateGen4MethodJKExactCore(enc, trainer, criteria, hgss, null, out searched, nativeSource);
    }

    private readonly record struct Gen4CaptureLevel(byte LevelMin, byte LevelMax) : ILevelRange;

    // Research entry point for the audited ordinary variable-level Surf
    // domain. The caller supplies an exact original capture level.
    internal static PK4? TryGenerateGen4SurfMethodJKExact(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, byte level, out int searched, PK4? nativeSource = null)
    {
        searched = 0;
        if (encounter is not EncounterSlot4 enc || enc.Type != SlotType4.Surf ||
            enc.LevelMin >= enc.LevelMax || level < enc.LevelMin || level > enc.LevelMax ||
            enc.FixedBall != Ball.None || enc.IsRerollMinimum31 ||
            enc.Species == (ushort)Species.Unown || enc.Form != 0 ||
            PersonalTable.HGSS[enc.Species].FormCount > 1 ||
            trainer.Generation != 4 || !criteria.IsSpecifiedIVsAll() ||
            criteria.Shiny is not (Shiny.Always or Shiny.Never) ||
            criteria.IsSpecifiedLevelRange() && !criteria.IsSatisfiedLevelRange(level))
            return null;
        bool hgss = enc.Version is GameVersion.HG or GameVersion.SS;
        if (!hgss && enc.Version is not (GameVersion.D or GameVersion.P or GameVersion.Pt))
            return null;
        if (hgss ? !MethodK.IsLevelRand(enc) || MethodK.IsEncounterCheckApplicable(enc.Type)
            : !MethodJ.IsLevelRand(enc) || MethodJ.IsEncounterCheckApplicable(enc.Type))
            return null;
        return TryGenerateGen4MethodJKExactCore(enc, trainer, criteria, hgss, new Gen4CaptureLevel(level, level), out searched, nativeSource);
    }

    // Ordinary fishing, including fixed-level slots which
    // still consume a native random level call. Exclude special tile/Safari
    // logic; the native J/K reverse frame validates the bite activation.
    internal static PK4? TryGenerateGen4FishingMethodJKExact(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, byte level, out int searched, PK4? nativeSource = null)
    {
        searched = 0;
        if (encounter is not EncounterSlot4 enc ||
            enc.Type is not (SlotType4.Old_Rod or SlotType4.Good_Rod or SlotType4.Super_Rod) ||
            enc.Parent.IsCoronetFeebasArea || enc.LevelMin > enc.LevelMax ||
            level < enc.LevelMin || level > enc.LevelMax ||
            enc.FixedBall != Ball.None || enc.IsRerollMinimum31 ||
            enc.Species == (ushort)Species.Unown || enc.Form != 0 ||
            PersonalTable.HGSS[enc.Species].FormCount > 1 ||
            trainer.Generation != 4 || criteria.Mutations != 0 || !criteria.IsSpecifiedIVsAll() ||
            criteria.Shiny is not (Shiny.Always or Shiny.Never) ||
            criteria.IsSpecifiedLevelRange() && !criteria.IsSatisfiedLevelRange(level))
            return null;
        bool hgss = enc.Version is GameVersion.HG or GameVersion.SS;
        if (!hgss && enc.Version is not (GameVersion.D or GameVersion.P or GameVersion.Pt))
            return null;
        if (hgss ? !MethodK.IsLevelRand(enc) || !MethodK.IsEncounterCheckApplicable(enc.Type)
            : !MethodJ.IsLevelRand(enc) || !MethodJ.IsEncounterCheckApplicable(enc.Type))
            return null;
        return TryGenerateGen4MethodJKExactCore(enc, trainer, criteria, hgss,
            new Gen4CaptureLevel(level, level), out searched, nativeSource);
    }

    private static PK4? TryGenerateGen4MethodJKExactCore(EncounterSlot4 enc,
        ITrainerInfo trainer, EncounterCriteria criteria, bool hgss, Gen4CaptureLevel? captureLevels, out int searched, PK4? nativeSource = null)
    {
        searched = 0;
        CheckSearchBudget();
        var pi = PersonalTable.HGSS[enc.Species];
        Span<uint> states = stackalloc uint[LCRNG.MaxCountSeedsIV];
        int count = LCRNGReversal.GetSeedsIVs(states,
            (uint)criteria.IV_HP, (uint)criteria.IV_ATK, (uint)criteria.IV_DEF,
            (uint)criteria.IV_SPA, (uint)criteria.IV_SPD, (uint)criteria.IV_SPE);
        PK4? template = null;
        for (int i = 0; i < count; i++)
        {
            CheckSearchBudget();
            searched++;
            uint origin = LCRNG.Prev2(states[i]);
            uint state = origin;
            uint pid = ClassicEraRNG.GetSequentialPID(ref state);
            if (state != states[i] || ShinyUtil.GetIsShiny3(trainer.ID32, pid) != criteria.Shiny.IsShiny() ||
                criteria.IsSpecifiedNature() && !IsClassicPIDNatureSatisfied(criteria, pid))
                continue;
            byte gender = EntityGender.GetFromPIDAndRatio(pid, pi.Gender);
            int ability = (int)(pid & 1);
            if (criteria.IsSpecifiedGender() && !criteria.IsSatisfiedGender(gender) ||
                criteria.IsSpecifiedAbility() && !criteria.IsSatisfiedAbility(ability))
                continue;
            uint iv32 = ClassicEraRNG.GetSequentialIVs(ref state);
            if (!criteria.IsSatisfiedIVs(iv32) ||
                criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(iv32))
                continue;
            // Reverse each IV vector once, then check every allowed level for
            // the recovered origin. The IV ranking is independent of level.
            int first = captureLevels?.LevelMin ?? enc.LevelMin;
            int last = captureLevels?.LevelMax ?? enc.LevelMin;
            for (int candidate = first; candidate <= last; candidate++)
            {
                CheckSearchBudget();
                byte level = (byte)candidate;
                if (criteria.IsSpecifiedLevelRange() && !criteria.IsSatisfiedLevelRange(level))
                    continue;
                LeadSeed lead;
                if (captureLevels.HasValue)
                {
                    var exact = new Gen4CaptureLevel(level, level);
                    lead = hgss ? MethodK.GetSeed(enc, origin, exact) : MethodJ.GetSeed(enc, origin, exact);
                    if (!lead.IsValid)
                        continue;
                    uint actual = hgss
                        ? MethodK.GetRandomLevel(enc, MethodK.SkipToLevelRand(enc, lead.Seed, lead.Lead) >> 16, lead.Lead)
                        : MethodJ.GetRandomLevel(enc, MethodJ.SkipToLevelRand(enc, lead.Seed) >> 16, lead.Lead);
                    if (actual != level)
                        continue;
                }
                else
                {
                    lead = hgss ? MethodK.GetSeed(enc, origin) : MethodJ.GetSeed(enc, origin);
                    if (!lead.IsValid)
                        continue;
                }

                // Only construct an unrestricted metadata template after a
                // correlated frame is found. Never call the random exact-IV path.
                template ??= nativeSource ?? enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                var pk = (PK4)template.Clone();
                pk.PID = pid;
                pk.IV32 = nativeSource is null ? iv32 : (nativeSource.IV32 & 0xC0000000u) | iv32;
                pk.Gender = gender;
                pk.RefreshAbility(ability);
                if (nativeSource is null)
                    pk.MetLevel = pk.CurrentLevel = level;
                else if (pk.Ability != nativeSource.Ability || pk.Form != nativeSource.Form || pk.MetLevel != level)
                    continue;
                pk.ResetPartyStats();
                pk.RefreshChecksum();
                var la = new LegalityAnalysis(pk);
                if (la.Valid && MethodFinder.Analyze(pk).Type == PIDType.Method_1 &&
                    la.EncounterOriginal is EncounterSlot4 matched &&
                    matched.Species == enc.Species && matched.Form == enc.Form &&
                    matched.Location == enc.Location && matched.Version == enc.Version &&
                    matched.Type == enc.Type && matched.LevelMin <= pk.MetLevel &&
                    matched.LevelMax >= pk.MetLevel &&
                    (nativeSource is null || Equals(matched, enc)))
                    return pk;
            }
        }
        return null;
    }

    // Research-only regular grass optimum within the exact + one-deficit
    // search domain. A found optimum has maximal perfect count and sum;
    // a miss does not exclude solutions requiring multiple lowered IVs.
    internal static PK4? TryGenerateGen4GrassMethodJKBestNonshiny(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, out int patterns, out int searched)
    {
        patterns = searched = 0;
        if (encounter is not EncounterSlot4 enc || enc.Type != SlotType4.Grass ||
            enc.LevelMin != enc.LevelMax || enc.FixedBall != Ball.None ||
            enc.IsRerollMinimum31 || enc.Species == (ushort)Species.Unown ||
            enc.Form != 0 || PersonalTable.HGSS[enc.Species].FormCount > 1 ||
            trainer.Generation != 4 || criteria.Shiny != Shiny.Never ||
            !criteria.IsSpecifiedNature() || criteria.IV_HP != 31 ||
            criteria.IV_DEF != 31 || criteria.IV_SPA != 31 || criteria.IV_SPD != 31 ||
            criteria.IV_ATK is not (0 or 31) || criteria.IV_SPE is not (0 or 31))
            return null;
        bool hgss = enc.Version is GameVersion.HG or GameVersion.SS;
        if (!hgss && enc.Version is not (GameVersion.D or GameVersion.P or GameVersion.Pt))
            return null;
        if ((hgss ? MethodK.IsLevelRand(enc) : MethodJ.IsLevelRand(enc)) ||
            criteria.IsSpecifiedLevelRange() && !criteria.IsSatisfiedLevelRange(enc.LevelMin))
            return null;
        return TryGenerateGen4WildSingleDeficitCore(enc, trainer, criteria, hgss, null, out patterns, out searched);
    }

    // Fixed grass keeps the native no-level-roll frame, unlike Surf and rods.
    internal static PK4? TryGenerateGen4GrassMethodJKBestNonshinyTwoDeficit(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, out int patterns, out int searched)
    {
        patterns = searched = 0;
        if (encounter is not EncounterSlot4 enc || enc.Type != SlotType4.Grass ||
            enc.LevelMin != enc.LevelMax || enc.FixedBall != Ball.None || enc.IsRerollMinimum31 ||
            enc.Species == (ushort)Species.Unown || enc.Form != 0 ||
            PersonalTable.HGSS[enc.Species].FormCount > 1 || trainer.Generation != 4 ||
            criteria.Shiny != Shiny.Never || !IsGen4SurfOptimumRequest(criteria) ||
            criteria.IsSpecifiedLevelRange() && !criteria.IsSatisfiedLevelRange(enc.LevelMin))
            return null;
        bool hgss = enc.Version is GameVersion.HG or GameVersion.SS;
        if (!hgss && enc.Version is not (GameVersion.D or GameVersion.P or GameVersion.Pt))
            return null;
        if (hgss ? MethodK.IsLevelRand(enc) : MethodJ.IsLevelRand(enc))
            return null;
        return TryGenerateGen4WildTwoDeficitCore(enc, trainer, criteria, hgss, null, out patterns, out searched);
    }

    // Narrow research path: dual zeroes plus Fighting Hidden Power force
    // at least three initially perfect IVs to become even. Search that
    // domain directly in score order, without repeating impossible tiers.
    internal static PK4? TryGenerateGen4GrassFightingDualZeroThreeDeficit(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, out int patterns, out int searched)
    {
        patterns = searched = 0;
        if (encounter is not EncounterSlot4 enc || enc.Type != SlotType4.Grass ||
            enc.LevelMin != enc.LevelMax || enc.FixedBall != Ball.None || enc.IsRerollMinimum31 ||
            enc.Species == (ushort)Species.Unown || enc.Form != 0 ||
            PersonalTable.HGSS[enc.Species].FormCount > 1 || trainer.Generation != 4 ||
            criteria.Shiny != Shiny.Never || !IsGen4SurfOptimumRequest(criteria) ||
            criteria.IV_ATK != 0 || criteria.IV_SPE != 0 || criteria.HiddenPowerType != 0 ||
            criteria.IsSpecifiedLevelRange() && !criteria.IsSatisfiedLevelRange(enc.LevelMin))
            return null;
        bool hgss = enc.Version is GameVersion.HG or GameVersion.SS;
        if (!hgss && enc.Version is not (GameVersion.D or GameVersion.P or GameVersion.Pt))
            return null;
        if (hgss ? MethodK.IsLevelRand(enc) : MethodJ.IsLevelRand(enc))
            return null;

        // Both special stats must be even. Exactly one of HP and Defense
        // must remain 31 in a three-deficit solution. All deficits are odd.
        // Increasing their sum visits the globally descending score tiers.
        const uint target = 31u | (31u << 10) | (31u << 20) | (31u << 25);
        for (int total = 3; total <= 93; total += 2)
        {
            CheckSearchBudget();
            for (int shift = 0; shift <= 10; shift += 10)
            {
                for (int a = 1; a <= 31; a += 2)
                for (int b = 1; b <= 31; b += 2)
                {
                    int d = total - a - b;
                    if (d < 1 || d > 31)
                        continue;
                    uint iv = target - ((uint)a << shift) - ((uint)b << 20) - ((uint)d << 25);
                    if (!criteria.IsSatisfiedHiddenPower(iv))
                        continue;
                    CheckSearchBudget();
                    var request = criteria with
                    {
                        IV_HP = (sbyte)(iv & 31), IV_DEF = (sbyte)((iv >> 10) & 31),
                        IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
                    };
                    patterns++;
                    var pk = TryGenerateGen4MethodJKExactCore(enc, trainer, request, hgss, null, out int count);
                    searched += count;
                    if (pk is not null)
                        return pk;
                }
            }
        }
        // No three-deficit solution does not exclude four-deficit solutions.
        return null;
    }

    // Research-only fixed-identity shiny search. Every shiny PID key is
    // visited; native J/K frame and final source legality are mandatory.
    // Native fixed nature and no mutations: pinned Core's predicate is
    // exactly PID modulo 25. Avoid repeated Enum.HasFlag on the hot path;
    // preserve upstream semantics for every other criteria combination.
    internal static bool IsClassicPIDNatureSatisfied(EncounterCriteria criteria, uint pid) =>
        criteria.Mutations == 0 && (uint)criteria.Nature < 25
            ? pid % 25 == (uint)criteria.Nature
            : criteria.IsSatisfiedNature(pid);

    internal static PK4? TryGenerateGen4GrassMethodJKBestShiny(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, out int pidKeys, out int searched)
    {
        pidKeys = searched = 0;
        if (encounter is not EncounterSlot4 enc || enc.Type != SlotType4.Grass ||
            enc.LevelMin != enc.LevelMax || enc.FixedBall != Ball.None ||
            enc.IsRerollMinimum31 || enc.Species == (ushort)Species.Unown ||
            enc.Form != 0 || PersonalTable.HGSS[enc.Species].FormCount > 1 ||
            trainer.Generation != 4 || criteria.Shiny != Shiny.Always ||
            !criteria.IsSpecifiedNature() || criteria.IV_HP != 31 ||
            criteria.IV_DEF != 31 || criteria.IV_SPA != 31 || criteria.IV_SPD != 31 ||
            criteria.IV_ATK is not (0 or 31) || criteria.IV_SPE is not (0 or 31))
            return null;
        bool hgss = enc.Version is GameVersion.HG or GameVersion.SS;
        if (!hgss && enc.Version is not (GameVersion.D or GameVersion.P or GameVersion.Pt))
            return null;
        if ((hgss ? MethodK.IsLevelRand(enc) : MethodJ.IsLevelRand(enc)) ||
            criteria.IsSpecifiedLevelRange() && !criteria.IsSatisfiedLevelRange(enc.LevelMin))
            return null;
        CheckSearchBudget();
        var pi = PersonalTable.HGSS[enc.Species];
        uint xor = (uint)(trainer.TID16 ^ trainer.SID16);
        Span<uint> seeds = stackalloc uint[LCRNG.MaxCountSeedsIV];
        PK4? best = null;
        int bestScore = -1;
        for (uint key = 0; key < (1u << 19); key++)
        {
            if ((key & 1023) == 0)
                CheckSearchBudget();
            pidKeys++;
            uint low = key >> 3;
            uint high = low ^ xor ^ (key & 7);
            uint pid = (high << 16) | low;
            if (!IsClassicPIDNatureSatisfied(criteria, pid) ||
                criteria.IsSpecifiedAbility() && !criteria.IsSatisfiedAbility((int)(pid & 1)) ||
                criteria.IsSpecifiedGender() && !criteria.IsSatisfiedGender(EntityGender.GetFromPIDAndRatio(pid, pi.Gender)))
                continue;
            int count = LCRNGReversal.GetSeeds(seeds, low << 16, high << 16);
            for (int i = 0; i < count; i++)
            {
                searched++;
                uint origin = seeds[i];
                uint state = origin;
                if (ClassicEraRNG.GetSequentialPID(ref state) != pid)
                    continue;
                uint iv = ClassicEraRNG.GetSequentialIVs(ref state);
                if (criteria.IV_ATK == 0 && ((iv >> 5) & 31) != 0 ||
                    criteria.IV_SPE == 0 && ((iv >> 15) & 31) != 0 ||
                    criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(iv))
                    continue;
                int score = 0;
                for (int stat = 0; stat < 6; stat++)
                {
                    int value = (int)((iv >> (stat * 5)) & 31);
                    score += value + (value == 31 ? 256 : 0);
                }
                if (score <= bestScore)
                    continue;
                var lead = hgss ? MethodK.GetSeed(enc, origin) : MethodJ.GetSeed(enc, origin);
                if (!lead.IsValid)
                    continue;
                var request = criteria with
                {
                    IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                    IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                    IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
                };
                var pk = TryGenerateGen4GrassMethodJKExact(enc, trainer, request, out _);
                if (pk is null)
                    continue;
                best = pk;
                bestScore = score;
            }
        }
        return best;
    }

    // Bounded complete raw IV domains for recently used identity XORs.
    // Unlike the static optimum index, retain every distinct IV vector:
    // the best raw vector can fail a particular wild encounter frame.
    // No PKM, encounter, trainer object, or legality result is cached.
    private sealed record Gen4GrassShinyIndex(uint IdentityXor, uint[][] ByNature)
    {
        // Publish complete, immutable partitions only on first use of a
        // nature with an explicit HP request. No-HP lookups allocate nothing.
        private readonly uint[][]?[] byNatureAndHP = new uint[25][][];
        // 17 HP domains (16 types + unrestricted), three competitive masks.
        // Allocate the small reference table only for natures using hard zeroes.
        private readonly uint[][]?[] byNatureAndZero = new uint[25][][];

        public uint[] GetRow(EncounterCriteria criteria)
        {
            int nature = (int)criteria.Nature;
            int hp = criteria.IsSpecifiedHiddenPower() && (uint)criteria.HiddenPowerType < 16
                ? criteria.HiddenPowerType : 16;
            var row = ByNature[nature];
            if (hp != 16)
            {
                var partitions = Volatile.Read(ref byNatureAndHP[nature]);
                if (partitions is null)
                {
                    var built = PartitionGen4ShinyRowByHiddenPower(row);
                    partitions = Interlocked.CompareExchange(ref byNatureAndHP[nature], built, null) ?? built;
                }
                row = partitions[hp];
            }

            int zero = (criteria.IV_ATK == 0 ? 1 : 0) | (criteria.IV_SPE == 0 ? 2 : 0);
            if (zero == 0)
                return row;
            var zeroRows = Volatile.Read(ref byNatureAndZero[nature]);
            if (zeroRows is null)
            {
                var built = new uint[17 * 3][];
                zeroRows = Interlocked.CompareExchange(ref byNatureAndZero[nature], built, null) ?? built;
            }
            int key = hp * 3 + zero - 1;
            var result = Volatile.Read(ref zeroRows[key]);
            if (result is not null)
                return result;
            uint mask = ((zero & 1) != 0 ? 31u << 5 : 0u) |
                ((zero & 2) != 0 ? 31u << 15 : 0u);
            var filtered = FilterGen4ShinyRowByCompetitiveZero(row, mask);
            return Interlocked.CompareExchange(ref zeroRows[key], filtered, null) ?? filtered;
        }
    }

    // Stable subsequence of the original rank order. No PKM or identity
    // data beyond the existing XOR key is stored; no legality result is cached.
    internal static uint[] FilterGen4ShinyRowByCompetitiveZero(uint[] sortedRow, uint mask)
    {
        if (mask == 0)
            return sortedRow;
        CheckSearchBudget();
        int count = 0;
        foreach (uint iv in sortedRow)
            if ((iv & mask) == 0)
                count++;
        if (count == 0)
            return Array.Empty<uint>();
        var result = new uint[count];
        int index = 0;
        foreach (uint iv in sortedRow)
            if ((iv & mask) == 0)
                result[index++] = iv;
        CheckSearchBudget();
        return result;
    }

    internal static uint[][] PartitionGen4ShinyRowByHiddenPower(uint[] sortedRow)
    {
        Span<int> counts = stackalloc int[16];
        counts.Clear();
        CheckSearchBudget();
        foreach (uint iv in sortedRow)
            counts[HiddenPower.GetType(iv)]++;
        var partitions = new uint[16][];
        for (int type = 0; type < partitions.Length; type++)
            partitions[type] = counts[type] == 0 ? Array.Empty<uint>() : new uint[counts[type]];
        counts.Clear();
        foreach (uint iv in sortedRow)
        {
            int type = HiddenPower.GetType(iv);
            partitions[type][counts[type]++] = iv;
        }
        CheckSearchBudget();
        return partitions;
    }
    private const int Gen4WildShinyCacheCapacity = 3;
    private static readonly object Gen4WildShinyCacheGate = new();
    // Most recently accessed first. Cached rows are immutable after build.
    private static readonly List<Gen4GrassShinyIndex> Gen4WildShinyCache = new(Gen4WildShinyCacheCapacity);

    private static Gen4GrassShinyIndex? FindGen4WildShinyIndexLocked(uint xor)
    {
        for (int i = 0; i < Gen4WildShinyCache.Count; i++)
        {
            var entry = Gen4WildShinyCache[i];
            if (entry.IdentityXor != xor)
                continue;
            if (i != 0)
            {
                Gen4WildShinyCache.RemoveAt(i);
                Gen4WildShinyCache.Insert(0, entry);
            }
            return entry;
        }
        return null;
    }

    private static Gen4GrassShinyIndex GetGen4WildShinyIndex(uint xor, out bool cacheHit, out int pidKeys)
    {
        CheckSearchBudget();
        lock (Gen4WildShinyCacheGate)
        {
            var cached = FindGen4WildShinyIndexLocked(xor);
            if (cached is not null)
            {
                cacheHit = true;
                pidKeys = 0;
                return cached;
            }
        }

        // Build outside the short metadata lock. Concurrent cold requests
        // may duplicate work but never publish partial rows or block warm hits.
        var built = BuildGen4GrassShinyIndex(xor);
        cacheHit = false;
        pidKeys = 1 << 19;
        CheckSearchBudget();
        lock (Gen4WildShinyCacheGate)
        {
            var cached = FindGen4WildShinyIndexLocked(xor);
            if (cached is not null)
                return cached;
            if (Gen4WildShinyCache.Count == Gen4WildShinyCacheCapacity)
                Gen4WildShinyCache.RemoveAt(Gen4WildShinyCache.Count - 1);
            Gen4WildShinyCache.Insert(0, built);
            return built;
        }
    }

    // Serialized specialist tests explicitly reset cache state for cold
    // benchmarks; no production generation path calls this method.
    internal static void ClearGen4WildShinyIndexCacheForAudit()
    {
        lock (Gen4WildShinyCacheGate)
            Gen4WildShinyCache.Clear();
    }

    private static int ScoreGen4RawIV(uint iv)
    {
        int score = 0;
        for (int stat = 0; stat < 6; stat++)
        {
            int value = (int)((iv >> (stat * 5)) & 31);
            score += value + (value == 31 ? 256 : 0);
        }
        return score;
    }

    private static Gen4GrassShinyIndex BuildGen4GrassShinyIndex(uint xor) =>
        new(xor, BuildGen4GrassShinyIndexRows(xor));

    // Pack descending score and ascending IV into a 41-bit sortable key.
    // Numeric in-place sort and adjacent dedup eliminate the old HashSet
    // and LINQ sort buffers. Every vector remains present; no top-K cutoff.
    internal static uint[][] BuildGen4GrassShinyIndexRows(uint xor)
    {
        const uint ivMask = 0x3FFFFFFF;
        const int maxScore = 6 * 287;
        var buckets = new List<ulong>[25];
        for (int n = 0; n < buckets.Length; n++)
            buckets[n] = new List<ulong>(22000);
        Span<uint> seeds = stackalloc uint[LCRNG.MaxCountSeedsIV];
        for (uint key = 0; key < (1u << 19); key++)
        {
            if ((key & 1023) == 0)
                CheckSearchBudget();
            uint low = key >> 3;
            uint high = low ^ xor ^ (key & 7);
            uint pid = (high << 16) | low;
            int count = LCRNGReversal.GetSeeds(seeds, low << 16, high << 16);
            for (int i = 0; i < count; i++)
            {
                uint state = seeds[i];
                if (ClassicEraRNG.GetSequentialPID(ref state) != pid)
                    continue;
                uint iv = ClassicEraRNG.GetSequentialIVs(ref state);
                ulong packed = ((ulong)(maxScore - ScoreGen4RawIV(iv)) << 30) | iv;
                buckets[(int)(pid % 25)].Add(packed);
            }
        }
        var rows = new uint[25][];
        for (int n = 0; n < rows.Length; n++)
        {
            CheckSearchBudget();
            var bucket = buckets[n];
            bucket.Sort();
            int distinct = 0;
            ulong previous = ulong.MaxValue;
            foreach (ulong packed in bucket)
            {
                if (packed == previous)
                    continue;
                distinct++;
                previous = packed;
            }
            var row = new uint[distinct];
            int index = 0;
            previous = ulong.MaxValue;
            foreach (ulong packed in bucket)
            {
                if (packed == previous)
                    continue;
                row[index++] = (uint)packed & ivMask;
                previous = packed;
            }
            rows[n] = row;
        }
        CheckSearchBudget();
        return rows;
    }

    internal static PK4? TryGenerateGen4GrassMethodJKBestShinyIndexed(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, out bool cacheHit, out int pidKeys, out int vectors)
    {
        cacheHit = false;
        pidKeys = vectors = 0;
        if (encounter is not EncounterSlot4 enc || enc.Type != SlotType4.Grass ||
            enc.LevelMin != enc.LevelMax || enc.FixedBall != Ball.None ||
            enc.IsRerollMinimum31 || enc.Species == (ushort)Species.Unown ||
            enc.Form != 0 || PersonalTable.HGSS[enc.Species].FormCount > 1 ||
            trainer.Generation != 4 || criteria.Shiny != Shiny.Always ||
            !criteria.IsSpecifiedNature() || (uint)criteria.Nature >= 25 ||
            criteria.IV_HP != 31 || criteria.IV_DEF != 31 ||
            criteria.IV_SPA != 31 || criteria.IV_SPD != 31 ||
            criteria.IV_ATK is not (0 or 31) || criteria.IV_SPE is not (0 or 31))
            return null;
        bool hgss = enc.Version is GameVersion.HG or GameVersion.SS;
        if (!hgss && enc.Version is not (GameVersion.D or GameVersion.P or GameVersion.Pt))
            return null;
        if ((hgss ? MethodK.IsLevelRand(enc) : MethodJ.IsLevelRand(enc)) ||
            criteria.IsSpecifiedLevelRange() && !criteria.IsSatisfiedLevelRange(enc.LevelMin))
            return null;
        CheckSearchBudget();
        if (GetGen4WildHiddenPowerMinimumDeficits(criteria) == int.MaxValue)
            return null;

        uint xor = (uint)(trainer.TID16 ^ trainer.SID16);
        var index = GetGen4WildShinyIndex(xor, out cacheHit, out pidKeys);
        foreach (uint iv in index.GetRow(criteria))
        {
            if (criteria.IV_ATK == 0 && ((iv >> 5) & 31) != 0 ||
                criteria.IV_SPE == 0 && ((iv >> 15) & 31) != 0 ||
                criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(iv))
                continue;
            CheckSearchBudget();
            vectors++;
            var request = criteria with
            {
                IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
            };
            // Every vector is checked with this request's trainer, gender,
            // ability, Hidden Power and actual J/K encounter. A different
            // origin sharing an IV vector may satisfy these conditions.
            var pk = TryGenerateGen4GrassMethodJKExact(enc, trainer, request, out _);
            if (pk is not null)
                return pk;
        }
        return null;
    }

    // Public pilot allowlist for audited ordinary random-level Surf slots.
    // No activation-roll encounters or mutation approximation.
    // SAV4DP exposes the shared DP save format, not an individual ROM.
    // The encounter still carries the exact origin version and is checked
    // again after the common edit pipeline. Do not broaden to other families.
    internal static bool IsNativeGen4SurfDestination(GameVersion origin, GameVersion destination) =>
        origin == destination ||
        destination == GameVersion.DP && origin is (GameVersion.D or GameVersion.P) ||
        destination == GameVersion.HGSS && origin is (GameVersion.HG or GameVersion.SS);

    internal static bool IsVerifiedGen4SurfSlot(EncounterSlot4 enc) =>
        enc.Type == SlotType4.Surf && enc.Form == 0 && enc.Species == 72 &&
        enc.SlotNumber == 0 && enc.FixedBall == Ball.None && !enc.IsRerollMinimum31 &&
        (enc.Version is (GameVersion.D or GameVersion.P or GameVersion.Pt) && enc.Location == 7 && enc.LevelMin == 20 && enc.LevelMax == 30 ||
         enc.Version is (GameVersion.HG or GameVersion.SS) && enc.Location == 126 && enc.LevelMin == 15 && enc.LevelMax == 25);

    private static bool IsGen4SurfRangeEligible(EncounterSlot4 enc, ITrainerInfo trainer,
        EncounterCriteria criteria, out bool hgss)
    {
        hgss = enc.Version is GameVersion.HG or GameVersion.SS;
        if ((!hgss && enc.Version is not (GameVersion.D or GameVersion.P or GameVersion.Pt)) ||
            enc.Type != SlotType4.Surf || enc.LevelMin >= enc.LevelMax || enc.FixedBall != Ball.None ||
            enc.IsRerollMinimum31 || enc.Species == (ushort)Species.Unown || enc.Form != 0 ||
            PersonalTable.HGSS[enc.Species].FormCount > 1 || trainer.Generation != 4 ||
            criteria.Shiny is not (Shiny.Always or Shiny.Never) || !criteria.IsSpecifiedIVsAll())
            return false;
        if (hgss ? !MethodK.IsLevelRand(enc) || MethodK.IsEncounterCheckApplicable(enc.Type)
            : !MethodJ.IsLevelRand(enc) || MethodJ.IsEncounterCheckApplicable(enc.Type))
            return false;
        for (int level = enc.LevelMin; level <= enc.LevelMax; level++)
            if (!criteria.IsSpecifiedLevelRange() || criteria.IsSatisfiedLevelRange((byte)level))
                return true;
        return false;
    }

    internal static PK4? TryGenerateGen4SurfMethodJKExactRange(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, out int searched)
    {
        searched = 0;
        if (encounter is not EncounterSlot4 enc || !IsGen4SurfRangeEligible(enc, trainer, criteria, out bool hgss))
            return null;
        return TryGenerateGen4MethodJKExactCore(enc, trainer, criteria, hgss,
            new Gen4CaptureLevel(enc.LevelMin, enc.LevelMax), out searched);
    }

    // Historical attributes only. Keep public generation dispatch unchanged.
    // CT-015J dual-Core evidence: 40 version-specific ordinary water slots.
    // Structural eligibility is checked separately from the audited evidence.
    // Native historical attribute editing only: use the same structural
    // requirements as the exact Method J/K water reversal, with the
    // original encounter and capture level verified again after solving.
    // Fixed-level Surf and special Feebas/Safari mechanics stay excluded.
    internal static bool IsOrdinaryGen4WaterAttributeSlot(EncounterSlot4 enc)
    {
        if (enc.Form != 0 || enc.FixedBall != Ball.None || enc.IsRerollMinimum31 ||
            enc.Parent.IsCoronetFeebasArea || enc.LevelMin > enc.LevelMax ||
            enc.Species == (ushort)Species.Unown || PersonalTable.HGSS[enc.Species].FormCount > 1)
            return false;
        bool hgss = enc.Version is GameVersion.HG or GameVersion.SS;
        if (!hgss && enc.Version is not (GameVersion.D or GameVersion.P or GameVersion.Pt))
            return false;
        bool surf = enc.Type == SlotType4.Surf;
        if (!surf && enc.Type is not (SlotType4.Old_Rod or SlotType4.Good_Rod or SlotType4.Super_Rod))
            return false;
        bool randomLevel = hgss ? MethodK.IsLevelRand(enc) : MethodJ.IsLevelRand(enc);
        bool activation = hgss ? MethodK.IsEncounterCheckApplicable(enc.Type) : MethodJ.IsEncounterCheckApplicable(enc.Type);
        return randomLevel && activation != surf && (!surf || enc.LevelMin < enc.LevelMax);
    }

    internal static bool IsAuditedGen4WaterAttributeSlot(EncounterSlot4 enc)
    {
        if (!IsOrdinaryGen4WaterAttributeSlot(enc) || enc.LevelMin < 2 ||
            PersonalTable.HGSS[enc.Species].FormCount != 1)
            return false;
        bool hgss = enc.Version is GameVersion.HG or GameVersion.SS;

        if (hgss)
        {
            if (enc.Species != 118)
                return false;
            return enc.Type switch
            {
                SlotType4.Surf => enc.Location == 190 &&
                    (enc.SlotNumber == 0 && enc.LevelMin == 15 && enc.LevelMax == 25 ||
                     enc.SlotNumber == 1 && enc.LevelMin == 10 && enc.LevelMax == 20),
                SlotType4.Old_Rod => enc.Location == 141 && enc.SlotNumber is 3 or 4 && enc.LevelMin == 10 && enc.LevelMax == 10,
                SlotType4.Good_Rod => enc.Location == 141 && enc.SlotNumber is 1 or 2 && enc.LevelMin == 20 && enc.LevelMax == 20,
                SlotType4.Super_Rod => enc.Location == 141 && enc.SlotNumber is 0 or 1 && enc.LevelMin == 40 && enc.LevelMax == 40,
                _ => false,
            };
        }

        bool pt = enc.Version == GameVersion.Pt;
        return enc.Type switch
        {
            SlotType4.Surf => enc.Species == 60 && enc.Location is 42 or 43 && enc.SlotNumber == 1 &&
                enc.LevelMin == (pt ? 35 : 20) && enc.LevelMax == (pt ? 45 : 30),
            SlotType4.Old_Rod => enc.Species == 129 && enc.Location == 1 &&
                (enc.SlotNumber == 1 && enc.LevelMin == 3 && enc.LevelMax == 7 ||
                 enc.SlotNumber == 2 && enc.LevelMin == 5 && enc.LevelMax == 10),
            SlotType4.Good_Rod => enc.Species == 118 && enc.Location == 1 &&
                (enc.SlotNumber == 1 && enc.LevelMin == 15 && enc.LevelMax == 20 ||
                 enc.SlotNumber == 3 && enc.LevelMin == (pt ? 25 : 10) && enc.LevelMax == (pt ? 35 : 25)),
            SlotType4.Super_Rod => enc.Species == 90 && enc.Location is 20 or 47 && enc.SlotNumber == 2 &&
                enc.LevelMin == 20 && enc.LevelMax == (pt ? 50 : 40),
            _ => false,
        };
    }

    internal static bool IsVerifiedGen4FishingSlot(EncounterSlot4 enc)
    {
        if (enc.Form != 0 || enc.FixedBall != Ball.None || enc.IsRerollMinimum31 ||
            enc.Parent.IsCoronetFeebasArea)
            return false;
        if (enc.Version is GameVersion.D or GameVersion.P or GameVersion.Pt)
        {
            if (enc.Species == 129 && enc.Location == 1 && enc.SlotNumber == 0 &&
                (enc.Type == SlotType4.Old_Rod && enc.LevelMin == 4 && enc.LevelMax == 6 ||
                 enc.Type == SlotType4.Good_Rod && enc.LevelMin == 15 && enc.LevelMax == 20))
                return true;
            if (enc.Type != SlotType4.Super_Rod)
                return false;
            return enc.Version == GameVersion.Pt
                ? enc.Species == 129 && enc.Location == 83 && enc.SlotNumber == 0 && enc.LevelMin == 40 && enc.LevelMax == 60
                : enc.Species == 120 && enc.Location == 7 && enc.SlotNumber == 2 && enc.LevelMin == 20 && enc.LevelMax == 40;
        }
        if (enc.Version is not (GameVersion.HG or GameVersion.SS) || enc.Species != 129)
            return false;
        return enc.Type switch
        {
            SlotType4.Old_Rod => enc.Location == 126 && enc.SlotNumber == 0 && enc.LevelMin == 10 && enc.LevelMax == 10,
            SlotType4.Good_Rod => enc.Location == 126 && enc.SlotNumber == 0 && enc.LevelMin == 20 && enc.LevelMax == 20,
            SlotType4.Super_Rod => (enc.Location == 126 && enc.SlotNumber == 0 || enc.Location == 128 && enc.SlotNumber == 2)
                                  && enc.LevelMin == 40 && enc.LevelMax == 40,
            _ => false,
        };
    }

    private static bool IsGen4FishingRangeEligible(EncounterSlot4 enc, ITrainerInfo trainer,
        EncounterCriteria criteria, out bool hgss)
    {
        hgss = enc.Version is GameVersion.HG or GameVersion.SS;
        if ((!hgss && enc.Version is not (GameVersion.D or GameVersion.P or GameVersion.Pt)) ||
            enc.Type is not (SlotType4.Old_Rod or SlotType4.Good_Rod or SlotType4.Super_Rod) ||
            enc.Parent.IsCoronetFeebasArea || enc.LevelMin > enc.LevelMax || enc.FixedBall != Ball.None ||
            enc.IsRerollMinimum31 || enc.Species == (ushort)Species.Unown || enc.Form != 0 ||
            PersonalTable.HGSS[enc.Species].FormCount > 1 || trainer.Generation != 4 ||
            criteria.Mutations != 0 || criteria.Shiny is not (Shiny.Always or Shiny.Never) ||
            !criteria.IsSpecifiedIVsAll())
            return false;
        if (hgss ? !MethodK.IsLevelRand(enc) || !MethodK.IsEncounterCheckApplicable(enc.Type)
            : !MethodJ.IsLevelRand(enc) || !MethodJ.IsEncounterCheckApplicable(enc.Type))
            return false;
        for (int level = enc.LevelMin; level <= enc.LevelMax; level++)
            if (!criteria.IsSpecifiedLevelRange() || criteria.IsSatisfiedLevelRange((byte)level))
                return true;
        return false;
    }

    internal static readonly AsyncLocal<Action<string>?> Gen5WildDispatchAudit = new();

    private static bool IsMatchingGen5OptimizedEncounter(IEncounterable source, IEncounterable actual) =>
        (source, actual) switch
        {
            (EncounterSlot5 a, EncounterSlot5 b) => !b.IsHiddenGrotto &&
                a.Species == b.Species && a.Form == b.Form && a.Version == b.Version &&
                a.Location == b.Location && a.Type == b.Type,
            (EncounterStatic5 a, EncounterStatic5 b) => b.IsWildCorrelationPID && !b.IsEgg && !b.IsRoaming &&
                a.Species == b.Species && a.Form == b.Form && a.Version == b.Version &&
                a.Location == b.Location && a.Level == b.Level && a.Gender == b.Gender &&
                a.Ability == b.Ability && a.FixedBall == b.FixedBall,
            _ => false,
        };

    internal static bool IsNativeGen5Destination(GameVersion origin, GameVersion destination) =>
        origin == destination || destination == GameVersion.BW && origin is (GameVersion.B or GameVersion.W) ||
        destination == GameVersion.B2W2 && origin is (GameVersion.B2 or GameVersion.W2);

    internal static bool IsVerifiedGen5OrdinaryWildSlot(EncounterSlot5 slot) =>
        slot.Version is (GameVersion.B or GameVersion.W or GameVersion.B2 or GameVersion.W2) &&
        slot.Species is 504 or 506 && slot.Form == 0 && !slot.IsHiddenGrotto &&
        slot.Ability == AbilityPermission.Any12 && slot.Shiny == Shiny.Random;

    internal static EncounterCriteria GetGen5OrdinaryWildOptimumCriteria(EncounterCriteria criteria)
    {
        // Reuse the merged Gen4 shiny/nonshiny normalization policy.
        if (criteria.Shiny is not (Shiny.Always or Shiny.Never))
            return criteria;
        return GetGen4WildOptimumCriteria(criteria);
    }

    internal static PK5? TryGenerateGen5OrdinaryWildOptimum(EncounterSlot5 enc, ITrainerInfo trainer,
        EncounterCriteria criteria)
    {
        if (!IsVerifiedGen5OrdinaryWildSlot(enc) || trainer.Generation != 5 ||
            !IsGen4SurfOptimumRequest(criteria) ||
            criteria.IsSpecifiedLevelRange() && !criteria.IsSatisfiedLevelRange(enc.LevelMin) ||
            !TryGetGen5OrdinaryWildOptimumIV(criteria, out uint iv))
            return null;
        CheckSearchBudget();
        var pi = PersonalTable.B2W2[enc.Species];
        uint salt = (uint)Util.Rand.Rand64();
        if (!TryGetGen5OrdinaryWildPID(trainer.ID32, pi.Gender, criteria, salt, out uint pid, out _))
            return null;
        // Native constructor supplies source metadata/moves; overwrite only
        // the independently solved PID, nature, ability and IV fields.
        var pk = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
        pk.PID = pid;
        pk.Gender = EntityGender.GetFromPIDAndRatio(pid, pi.Gender);
        pk.Nature = criteria.Nature;
        pk.RefreshAbility((int)(pid >> 16) & 1);
        pk.IV32 = iv;
        pk.ResetPartyStats();
        pk.RefreshChecksum();
        return pk;
    }

    // Research-only Gen5 ordinary wild PID construction. Unlike Gen4,
    // native PK5 nature and IVs are independent of the PID in the pinned Core.
    // This solves the verifier's constraints, not a retail startup seed.
    internal static bool TryGetGen5OrdinaryWildPID(uint id32, byte ratio, EncounterCriteria criteria,
        uint salt, out uint pid, out int candidates)
    {
        pid = 0;
        candidates = 0;
        if (criteria.Shiny is not (Shiny.Always or Shiny.Never) ||
            criteria.Mutations != 0)
            return false;
        // Fixed ratios are independent of the PID low byte; reject a contradictory
        // explicit gender before entering the ordinary search.
        if ((ratio is 0 or 254 or 255) && criteria.IsSpecifiedGender() &&
            !criteria.IsSatisfiedGender(EntityGender.GetFromPIDAndRatio(0, ratio)))
            return false;
        uint identityXor = (id32 & 0xFFFF) ^ (id32 >> 16);
        for (uint offset = 0; offset < 256; offset++)
        {
            uint lowByte = (salt + offset) & 0xFF;
            uint low = lowByte | (salt & 0x7F00) |
                (((lowByte & 1) ^ (identityXor & 1) ^ (identityXor >> 15)) << 15);
            if (criteria.IsSpecifiedGender() &&
                !criteria.IsSatisfiedGender(EntityGender.GetFromPIDAndRatio(low, ratio)))
                continue;
            for (uint delta = 0; delta < 8; delta++)
            {
                candidates++;
                uint shinyXor = (delta + (salt >> 16)) & 7;
                uint high = low ^ identityXor ^ shinyXor;
                uint value = (high << 16) | low;
                if (criteria.Shiny == Shiny.Never)
                    value ^= 0x10000000;
                if (value == 0 || value == uint.MaxValue ||
                    criteria.IsSpecifiedAbility() && !criteria.IsSatisfiedAbility((int)(value >> 16) & 1))
                    continue;
                pid = value;
                return true;
            }
        }
        return false;
    }

    // Research pilot: only the 12 native ordinary static samples audited in
    // both Core modes. Do not opt special statics or public dispatch into this.
    internal static PK5? TryGenerateGen5OrdinaryStaticOptimum(EncounterStatic5 enc,
        ITrainerInfo trainer, EncounterCriteria criteria, uint salt, out int candidates)
    {
        candidates = 0;
        if (trainer.Generation != 5 || trainer.Version is not (GameVersion.B or GameVersion.W or GameVersion.B2 or GameVersion.W2) ||
            enc.Form != 0 || !enc.IsWildCorrelationPID || enc.IsEgg || enc.IsRoaming ||
            enc.FixedBall != Ball.None || enc.Gender != FixedGenderUtil.GenderRandom ||
            enc.Ability != AbilityPermission.Any12)
            return null;
        bool sequel = trainer.Version is GameVersion.B2 or GameVersion.W2;
        (int location, int level) = enc.Species switch
        {
            590 => (19, sequel ? 29 : 20),
            591 => (sequel ? 24 : 23, sequel ? 43 : 40),
            637 => (35, sequel ? 35 : 70),
            _ => (-1, -1),
        };
        if (enc.Location != location || enc.Level != level ||
            criteria.IsSpecifiedLevelRange() && !criteria.IsSatisfiedLevelRange(enc.Level) ||
            !TryGetGen5OrdinaryWildOptimumIV(criteria, out uint iv))
            return null;
        CheckSearchBudget();
        var pi = PersonalTable.B2W2[enc.Species];
        if (!TryGetGen5OrdinaryWildPID(trainer.ID32, pi.Gender, criteria, salt, out uint pid, out candidates))
            return null;

        var pk = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
        pk.PID = pid;
        pk.Gender = EntityGender.GetFromPIDAndRatio(pid, pi.Gender);
        pk.Nature = criteria.Nature;
        pk.RefreshAbility((int)(pid >> 16) & 1);
        pk.IV32 = iv;
        pk.ResetPartyStats();
        pk.RefreshChecksum();
        if (pk.ID32 != trainer.ID32 || pk.Version != trainer.Version ||
            pk.Species != enc.Species || pk.Form != enc.Form || pk.MetLocation != enc.Location ||
            pk.MetLevel != enc.Level || pk.IsShiny != (criteria.Shiny == Shiny.Always) ||
            (pk.IV32 & 0x3FFFFFFF) != iv || MonochromeRNG.GetBitXor(pk, pid) != 0)
            return null;
        var la = new LegalityAnalysis(pk);
        if (!la.Valid || la.EncounterOriginal is not EncounterStatic5 actual ||
            actual.Species != enc.Species || actual.Form != enc.Form ||
            actual.Location != enc.Location || actual.Level != enc.Level || !actual.IsWildCorrelationPID ||
            actual.IsEgg || actual.IsRoaming || actual.FixedBall != enc.FixedBall ||
            actual.Gender != enc.Gender || actual.Ability != enc.Ability)
            return null;
        return pk;
    }

    // IV objective independent of PID: each admissible parity has an
    // optimal 30/31 vector, except explicitly preserved competitive zeroes.
    internal static bool TryGetGen5OrdinaryWildOptimumIV(EncounterCriteria criteria, out uint iv)
    {
        iv = 0;
        if (!IsGen4SurfOptimumRequest(criteria))
            return false;
        int best = -1;
        for (int parity = 0; parity < 64; parity++)
        {
            if (criteria.IV_ATK == 0 && (parity & 2) != 0 ||
                criteria.IV_SPE == 0 && (parity & 8) != 0)
                continue;
            uint candidate = 0;
            for (int stat = 0; stat < 6; stat++)
            {
                uint value = (stat == 1 && criteria.IV_ATK == 0 || stat == 3 && criteria.IV_SPE == 0)
                    ? 0u : (uint)(30 + ((parity >> stat) & 1));
                candidate |= value << (stat * 5);
            }
            if (criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(candidate))
                continue;
            int score = ScoreGen4RawIV(candidate);
            if (score <= best)
                continue;
            best = score;
            iv = candidate;
        }
        return best >= 0;
    }

    internal static EncounterCriteria GetGen4WildOptimumCriteria(EncounterCriteria criteria)
    {
        if (!MatchRequestedBuild || !RequiresRequestedNature() ||
            ConstrainedIVStrategy == CorrelationConstrainedIVStrategy.StrictRequestedIVs ||
            !criteria.IsSpecifiedHiddenPower() || criteria.Mutations != 0 ||
            criteria.Shiny is not (Shiny.Never or Shiny.Always) ||
            criteria.IV_HP is not (30 or 31) || criteria.IV_DEF is not (30 or 31) ||
            criteria.IV_SPA is not (30 or 31) || criteria.IV_SPD is not (30 or 31) ||
            criteria.IV_ATK is not (0 or 30 or 31) || criteria.IV_SPE is not (0 or 30 or 31) ||
            ((criteria.IV_ATK == 0 || criteria.IV_SPE == 0) &&
                ConstrainedIVStrategy != CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes))
            return criteria;
        return criteria with
        {
            IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
            IV_ATK = (sbyte)(criteria.IV_ATK == 0 ? 0 : 31),
            IV_SPE = (sbyte)(criteria.IV_SPE == 0 ? 0 : 31),
        };
    }

    private static bool IsGen4SurfOptimumRequest(EncounterCriteria criteria) =>
        criteria.IsSpecifiedNature() && (uint)criteria.Nature < 25 && criteria.Mutations == 0 &&
        criteria.IV_HP == 31 && criteria.IV_DEF == 31 && criteria.IV_SPA == 31 && criteria.IV_SPD == 31 &&
        criteria.IV_ATK is 0 or 31 && criteria.IV_SPE is 0 or 31;

    internal static PK4? TryGenerateGen4SurfMethodJKBestShinyIndexed(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, out bool cacheHit, out int pidKeys, out int vectors)
    {
        cacheHit = false;
        pidKeys = vectors = 0;
        if (encounter is not EncounterSlot4 enc || criteria.Shiny != Shiny.Always ||
            !IsGen4SurfOptimumRequest(criteria) || !IsGen4SurfRangeEligible(enc, trainer, criteria, out bool hgss))
            return null;
        return TryGenerateGen4RandomLevelBestShinyCore(enc, trainer, criteria, hgss, out cacheHit, out pidKeys, out vectors);
    }

    internal static PK4? TryGenerateGen4FishingMethodJKBestShinyIndexed(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, out bool cacheHit, out int pidKeys, out int vectors)
    {
        cacheHit = false;
        pidKeys = vectors = 0;
        if (encounter is not EncounterSlot4 enc || criteria.Shiny != Shiny.Always ||
            !IsGen4SurfOptimumRequest(criteria) || !IsGen4FishingRangeEligible(enc, trainer, criteria, out bool hgss))
            return null;
        return TryGenerateGen4RandomLevelBestShinyCore(enc, trainer, criteria, hgss, out cacheHit, out pidKeys, out vectors);
    }

    private static PK4? TryGenerateGen4RandomLevelBestShinyCore(EncounterSlot4 enc,
        ITrainerInfo trainer, EncounterCriteria criteria, bool hgss, out bool cacheHit, out int pidKeys, out int vectors)
    {
        cacheHit = false;
        pidKeys = vectors = 0;
        CheckSearchBudget();
        if (GetGen4WildHiddenPowerMinimumDeficits(criteria) == int.MaxValue)
            return null;
        uint xor = (uint)(trainer.TID16 ^ trainer.SID16);
        var index = GetGen4WildShinyIndex(xor, out cacheHit, out pidKeys);

        var levels = new Gen4CaptureLevel(enc.LevelMin, enc.LevelMax);
        foreach (uint iv in index.GetRow(criteria))
        {
            if (criteria.IV_ATK == 0 && ((iv >> 5) & 31) != 0 ||
                criteria.IV_SPE == 0 && ((iv >> 15) & 31) != 0 ||
                criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(iv))
                continue;
            CheckSearchBudget();
            vectors++;
            var request = criteria with
            {
                IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
            };
            var pk = TryGenerateGen4MethodJKExactCore(enc, trainer, request, hgss, levels, out _);
            if (pk is not null)
                return pk;
        }
        return null;
    }

    // Exact and single-deficit domain only. A hit proves maximal score
    // for this request; a miss is not proof of global impossibility.
    internal static PK4? TryGenerateGen4SurfMethodJKBestNonshiny(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, out int patterns, out int searched)
    {
        patterns = searched = 0;
        if (encounter is not EncounterSlot4 enc || criteria.Shiny != Shiny.Never ||
            !IsGen4SurfOptimumRequest(criteria) || !IsGen4SurfRangeEligible(enc, trainer, criteria, out bool hgss))
            return null;
        return TryGenerateGen4WildSingleDeficitCore(enc, trainer, criteria, hgss,
            new Gen4CaptureLevel(enc.LevelMin, enc.LevelMax), out patterns, out searched);
    }

    // Lower bound on lost perfect stats forced solely by Hidden Power
    // parity. It says nothing about the existence of a native RNG frame.
    // int.MaxValue means the type is impossible with the hard zeroes.
    internal static int GetGen4WildHiddenPowerMinimumDeficits(EncounterCriteria criteria)
    {
        // Leave all nonstandard/mutation-bearing requests on the old path.
        if (!IsGen4SurfOptimumRequest(criteria) || !criteria.IsSpecifiedHiddenPower())
            return 0;
        int type = criteria.HiddenPowerType;
        if ((uint)type >= 16)
            return int.MaxValue;
        int target = 63;
        if (criteria.IV_ATK == 0) target &= ~(1 << 1);
        if (criteria.IV_SPE == 0) target &= ~(1 << 3);
        int best = int.MaxValue;
        for (int parity = 0; parity < 64; parity++)
        {
            if ((parity & ~target) != 0 || parity * 15 / 63 != type)
                continue;
            int count = System.Numerics.BitOperations.PopCount((uint)(target ^ parity));
            if (count < best) best = count;
        }
        return best;
    }

    private static PK4? TryGenerateGen4WildSingleDeficitCore(EncounterSlot4 enc,
        ITrainerInfo trainer, EncounterCriteria criteria, bool hgss, Gen4CaptureLevel? levels,
        out int patterns, out int searched)
    {
        patterns = searched = 0;
        CheckSearchBudget();
        if (GetGen4WildHiddenPowerMinimumDeficits(criteria) > 1)
            return null;
        // For standard, immutable optimum requests, a wrong parity vector
        // can never satisfy the native exact solver. Reject before reversal.
        bool prune = IsGen4SurfOptimumRequest(criteria) && criteria.IsSpecifiedHiddenPower();
        uint target = (uint)criteria.IV_HP | ((uint)criteria.IV_ATK << 5) |
            ((uint)criteria.IV_DEF << 10) | ((uint)criteria.IV_SPE << 15) |
            ((uint)criteria.IV_SPA << 20) | ((uint)criteria.IV_SPD << 25);
        int count;
        if (!prune || criteria.IsSatisfiedHiddenPower(target))
        {
            patterns++;
            var exact = TryGenerateGen4MethodJKExactCore(enc, trainer, criteria, hgss, levels, out count);
            searched += count;
            if (exact is not null)
                return exact;
        }
        for (int deficit = 1; deficit <= 31; deficit++)
        {
            sbyte iv = (sbyte)(31 - deficit);
            for (int stat = 0; stat < 6; stat++)
            {
                if (stat == 1 && criteria.IV_ATK == 0 || stat == 3 && criteria.IV_SPE == 0)
                    continue;
                if (prune && !criteria.IsSatisfiedHiddenPower(target - ((uint)deficit << (stat * 5))))
                    continue;
                CheckSearchBudget();
                var request = stat switch
                {
                    0 => criteria with { IV_HP = iv },
                    1 => criteria with { IV_ATK = iv },
                    2 => criteria with { IV_DEF = iv },
                    3 => criteria with { IV_SPE = iv },
                    4 => criteria with { IV_SPA = iv },
                    _ => criteria with { IV_SPD = iv },
                };
                patterns++;
                var pk = TryGenerateGen4MethodJKExactCore(enc, trainer, request, hgss, levels, out count);
                searched += count;
                if (pk is not null)
                    return pk;
            }
        }
        return null;
    }

    // Research-only: exact, one-deficit and two-deficit optimum.
    // A hit is globally optimal under perfect-count then IV sum; a miss
    // does not rule out three or more lowered nonzero target stats.
    internal static PK4? TryGenerateGen4SurfMethodJKBestNonshinyTwoDeficit(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, out int patterns, out int searched)
    {
        patterns = searched = 0;
        if (encounter is not EncounterSlot4 enc || criteria.Shiny != Shiny.Never ||
            !IsGen4SurfOptimumRequest(criteria) || !IsGen4SurfRangeEligible(enc, trainer, criteria, out bool hgss))
            return null;
        return TryGenerateGen4WildTwoDeficitCore(enc, trainer, criteria, hgss,
            new Gen4CaptureLevel(enc.LevelMin, enc.LevelMax), out patterns, out searched);
    }

    internal static PK4? TryGenerateGen4FishingMethodJKBestNonshinyTwoDeficit(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, out int patterns, out int searched)
    {
        patterns = searched = 0;
        if (encounter is not EncounterSlot4 enc || criteria.Shiny != Shiny.Never ||
            !IsGen4SurfOptimumRequest(criteria) || !IsGen4FishingRangeEligible(enc, trainer, criteria, out bool hgss))
            return null;
        return TryGenerateGen4WildTwoDeficitCore(enc, trainer, criteria, hgss,
            new Gen4CaptureLevel(enc.LevelMin, enc.LevelMax), out patterns, out searched);
    }

    private static PK4? TryGenerateGen4WildTwoDeficitCore(EncounterSlot4 enc,
        ITrainerInfo trainer, EncounterCriteria criteria, bool hgss, Gen4CaptureLevel? levels,
        out int patterns, out int searched)
    {
        patterns = searched = 0;
        CheckSearchBudget();
        if (GetGen4WildHiddenPowerMinimumDeficits(criteria) > 2)
            return null;
        var best = TryGenerateGen4WildSingleDeficitCore(enc, trainer, criteria, hgss, levels, out patterns, out searched);
        if (best is not null)
            return best;

        uint target = (uint)criteria.IV_HP | ((uint)criteria.IV_ATK << 5) |
            ((uint)criteria.IV_DEF << 10) | ((uint)criteria.IV_SPE << 15) |
            ((uint)criteria.IV_SPA << 20) | ((uint)criteria.IV_SPD << 25);
        // Every pair has the same perfect-count penalty. Increasing total
        // deficit therefore gives a globally nonincreasing score order.
        for (int total = 2; total <= 62; total++)
        {
            CheckSearchBudget();
            for (int i = 0; i < 6; i++)
            {
                int shiftI = i * 5;
                if (((target >> shiftI) & 31) != 31)
                    continue;
                for (int j = i + 1; j < 6; j++)
                {
                    int shiftJ = j * 5;
                    if (((target >> shiftJ) & 31) != 31)
                        continue;
                    for (int d = Math.Max(1, total - 31); d <= Math.Min(31, total - 1); d++)
                    {
                        CheckSearchBudget();
                        uint iv = target - ((uint)d << shiftI) - ((uint)(total - d) << shiftJ);
                        // Preserve hard Hidden Power and zero-IV constraints.
                        // No need to reverse a vector with the wrong parity.
                        if (criteria.IsSpecifiedHiddenPower() && !criteria.IsSatisfiedHiddenPower(iv))
                            continue;
                        var request = criteria with
                        {
                            IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                            IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                            IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
                        };
                        patterns++;
                        var pk = TryGenerateGen4MethodJKExactCore(enc, trainer, request, hgss, levels, out int count);
                        searched += count;
                        if (pk is not null)
                            return pk;
                    }
                }
            }
        }
        return null;
    }

    // Research-only shared wild search through three lowered perfect stats.
    // A hit is optimal in the perfect-count/IV-sum order; a miss is bounded.
    internal static PK4? TryGenerateGen4WildBestNonshinyThreeDeficit(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, out int patterns, out int searched)
        => TryGenerateGen4WildBestNonshinyBounded(encounter, trainer, criteria, 3, out patterns, out searched);

    internal static PK4? TryGenerateGen4WildBestNonshinyFourDeficit(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, out int patterns, out int searched)
        => TryGenerateGen4WildBestNonshinyBounded(encounter, trainer, criteria, 4, out patterns, out searched);

    private static PK4? TryGenerateGen4WildBestNonshinyBounded(IEncounterable encounter,
        ITrainerInfo trainer, EncounterCriteria criteria, int maxDeficits, out int patterns, out int searched)
    {
        patterns = searched = 0;
        if (encounter is not EncounterSlot4 enc || criteria.Shiny != Shiny.Never ||
            !IsGen4SurfOptimumRequest(criteria))
            return null;
        bool hgss = enc.Version is GameVersion.HG or GameVersion.SS;
        Gen4CaptureLevel? levels = null;
        if (enc.Type == SlotType4.Grass)
        {
            if ((!hgss && enc.Version is not (GameVersion.D or GameVersion.P or GameVersion.Pt)) ||
                enc.LevelMin != enc.LevelMax || enc.FixedBall != Ball.None || enc.IsRerollMinimum31 ||
                enc.Species == (ushort)Species.Unown || enc.Form != 0 ||
                PersonalTable.HGSS[enc.Species].FormCount > 1 || trainer.Generation != 4 ||
                (hgss ? MethodK.IsLevelRand(enc) : MethodJ.IsLevelRand(enc)) ||
                criteria.IsSpecifiedLevelRange() && !criteria.IsSatisfiedLevelRange(enc.LevelMin))
                return null;
        }
        else
        {
            if (enc.Type == SlotType4.Surf
                ? !IsGen4SurfRangeEligible(enc, trainer, criteria, out hgss)
                : !IsGen4FishingRangeEligible(enc, trainer, criteria, out hgss))
                return null;
            levels = new Gen4CaptureLevel(enc.LevelMin, enc.LevelMax);
        }

        CheckSearchBudget();
        int minimum = GetGen4WildHiddenPowerMinimumDeficits(criteria);
        if (minimum > maxDeficits)
            return null;
        var best = TryGenerateGen4WildTwoDeficitCore(enc, trainer, criteria, hgss, levels, out patterns, out searched);
        if (best is not null)
            return best;

        uint target = (uint)criteria.IV_HP | ((uint)criteria.IV_ATK << 5) |
            ((uint)criteria.IV_DEF << 10) | ((uint)criteria.IV_SPE << 15) |
            ((uint)criteria.IV_SPA << 20) | ((uint)criteria.IV_SPD << 25);
        int initialParity = 63;
        if (criteria.IV_ATK == 0) initialParity &= ~(1 << 1);
        if (criteria.IV_SPE == 0) initialParity &= ~(1 << 3);
        ulong allowedFlips = ulong.MaxValue;
        if (criteria.IsSpecifiedHiddenPower())
        {
            allowedFlips = 0;
            for (int flips = 0; flips < 64; flips++)
                if ((flips & ~initialParity) == 0 &&
                    (initialParity ^ flips) * 15 / 63 == criteria.HiddenPowerType)
                    allowedFlips |= 1UL << flips;
        }

        // Every triple loses exactly three perfect stats. Ascending deficit
        // sum is descending score. Hard zeroes never participate.
        for (int total = 3; minimum <= 3 && total <= 93; total++)
        {
            CheckSearchBudget();
            for (int i = 0; i < 4; i++)
            for (int j = i + 1; j < 5; j++)
            for (int k = j + 1; k < 6; k++)
            {
                int triple = (1 << i) | (1 << j) | (1 << k);
                if ((triple & ~initialParity) != 0)
                    continue;
                // A triple can only flip parity bits belonging to itself.
                bool possible = false;
                for (int sub = triple; ; sub = (sub - 1) & triple)
                {
                    if ((allowedFlips & (1UL << sub)) != 0)
                    {
                        possible = true;
                        break;
                    }
                    if (sub == 0) break;
                }
                if (!possible)
                    continue;
                for (int a = Math.Max(1, total - 62); a <= Math.Min(31, total - 2); a++)
                for (int b = Math.Max(1, total - a - 31); b <= Math.Min(31, total - a - 1); b++)
                {
                    int d = total - a - b;
                    int flips = ((a & 1) << i) | ((b & 1) << j) | ((d & 1) << k);
                    if ((allowedFlips & (1UL << flips)) == 0)
                        continue;
                    CheckSearchBudget();
                    uint iv = target - ((uint)a << (i * 5)) -
                        ((uint)b << (j * 5)) - ((uint)d << (k * 5));
                    var request = criteria with
                    {
                        IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                        IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                        IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
                    };
                    patterns++;
                    var pk = TryGenerateGen4MethodJKExactCore(enc, trainer, request, hgss, levels, out int count);
                    searched += count;
                    if (pk is not null)
                        return pk;
                }
            }
        }

        if (maxDeficits < 4)
            return null;

        // Precompute feasible four-stat subsets once; hard zeroes cannot participate.
        Span<int> masks = stackalloc int[15];
        int maskCount = 0;
        for (int mask = 0; mask < 64; mask++)
        {
            if ((mask & ~initialParity) != 0 || System.Numerics.BitOperations.PopCount((uint)mask) != 4)
                continue;
            for (int sub = mask; ; sub = (sub - 1) & mask)
            {
                if ((allowedFlips & (1UL << sub)) != 0)
                {
                    masks[maskCount++] = mask;
                    break;
                }
                if (sub == 0) break;
            }
        }
        Span<int> indices = stackalloc int[4];
        for (int total = 4; maskCount != 0 && total <= 124; total++)
        {
            CheckSearchBudget();
            for (int m = 0; m < maskCount; m++)
            {
                int n = 0;
                for (int stat = 0; stat < 6; stat++)
                    if ((masks[m] & (1 << stat)) != 0)
                        indices[n++] = stat;
                int i = indices[0], j = indices[1], k = indices[2], l = indices[3];
                for (int a = Math.Max(1, total - 93); a <= Math.Min(31, total - 3); a++)
                for (int b = Math.Max(1, total - a - 62); b <= Math.Min(31, total - a - 2); b++)
                for (int c = Math.Max(1, total - a - b - 31); c <= Math.Min(31, total - a - b - 1); c++)
                {
                    int d = total - a - b - c;
                    int flips = ((a & 1) << i) | ((b & 1) << j) | ((c & 1) << k) | ((d & 1) << l);
                    if ((allowedFlips & (1UL << flips)) == 0)
                        continue;
                    CheckSearchBudget();
                    uint iv = target - ((uint)a << (i * 5)) - ((uint)b << (j * 5)) -
                        ((uint)c << (k * 5)) - ((uint)d << (l * 5));
                    var request = criteria with
                    {
                        IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                        IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                        IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
                    };
                    patterns++;
                    var pk = TryGenerateGen4MethodJKExactCore(enc, trainer, request, hgss, levels, out int count);
                    searched += count;
                    if (pk is not null)
                        return pk;
                }
            }
        }
        return null;
    }

    private static readonly AsyncLocal<ClassicEggSearchScope?> ClassicEggSearchCurrent = new();

    internal static ClassicEggSearchScope BeginClassicEggSearch() => new();

    // One scope per diagnosed target; flows only through its execution context.
    // Count raw candidate calls, not final accepted Living Dex outputs.
    internal sealed class ClassicEggSearchScope : IDisposable
    {
        private readonly ClassicEggSearchScope? previous;
        private int attempts, hits, candidates, fallbacks;
        internal ClassicEggSearchScope()
        {
            previous = ClassicEggSearchCurrent.Value;
            ClassicEggSearchCurrent.Value = this;
        }
        internal void Record(int searched, bool hit)
        {
            Interlocked.Increment(ref attempts);
            Interlocked.Add(ref candidates, searched);
            if (hit)
                Interlocked.Increment(ref hits);
            else
                Interlocked.Increment(ref fallbacks);
        }
        internal LivingDexEggSearch Snapshot => new(
            Volatile.Read(ref attempts), Volatile.Read(ref hits),
            Volatile.Read(ref candidates), Volatile.Read(ref fallbacks));
        public void Dispose() => ClassicEggSearchCurrent.Value = previous;
    }

    internal static PKM? TryGenerateClassicShinyEgg(IEncounterable encounter, ITrainerInfo trainer, EncounterCriteria criteria, out int searched, WurmpleEvolution branch = WurmpleEvolution.None)
    {
        searched = 0;
        if (criteria.Shiny != Shiny.Always || encounter is not (EncounterEgg3 or EncounterEgg4) ||
            (branch != WurmpleEvolution.None && encounter.Species != (ushort)Species.Wurmple))
            return null;

        // Preserve the actual IV criteria (including constrained breeding IVs)
        // and all other settings while avoiding the rare-shiny random loop.
        CheckSearchBudget();
        var pk = encounter.ConvertToPKM(trainer, criteria with { Shiny = Shiny.Never });
        if (pk is not (PK3 or PK4))
            return null;
        byte ratio = pk.PersonalInfo.Gender;
        uint trainerXor = (uint)pk.TID16 ^ pk.SID16;
        uint start = (uint)Random.Shared.Next(1 << 19);
        const int maxCandidates = 8192;
        for (int i = 0; i < maxCandidates; i++)
        {
            if ((i & 1023) == 0)
                CheckSearchBudget();
            searched++;
            // A contiguous 8192-key window spans only ~1024 low PID halves,
            // so bit 15 may never change. Split-breed eggs (Nidoran and
            // Volbeat/Illumise) explicitly constrain that bit. An odd stride
            // permutes the entire 19-bit shiny candidate space without repeats.
            uint key = (start + (uint)i * 0x1E377u) & 0x7FFFF;
            uint low = key >> 3;
            uint high = low ^ trainerXor ^ (key & 7);
            uint pid = (high << 16) | low;
            if (branch != WurmpleEvolution.None && WurmpleUtil.GetWurmpleEvoVal(pid) != branch)
                continue;
            byte gender = EntityGender.GetFromPIDAndRatio(pid, ratio);
            if (criteria.IsSpecifiedGender() && !criteria.IsSatisfiedGender(gender))
                continue;
            if (criteria.IsSpecifiedNature() && !IsClassicPIDNatureSatisfied(criteria, pid))
                continue;
            int ability = (int)(pid & 1);
            if (criteria.IsSpecifiedAbility() && !criteria.IsSatisfiedAbility(ability))
                continue;
            if (Breeding.IsGenderSpeciesDetermination(encounter.Species) &&
                !Breeding.IsValidSpeciesBit34(pid, gender))
                continue;
            if (pk is PK3 && !Daycare3.IsValidProcPID(pid, pk.Version))
                continue;

            pk.PID = pid;
            if (pk is PK4)
                pk.Gender = gender;
            pk.RefreshAbility(ability);
            pk.ResetPartyStats();
            pk.RefreshChecksum();
            // Validate the actual hatch before returning to the existing
            // evolution, transfer and battle-build legalization pipeline.
            if (pk.IsShiny && new LegalityAnalysis(pk).Valid)
                return pk;
        }
        return null;
    }

    /// <summary>
    /// 获取所有可能匹配的遭遇序列（包含不同形态的额外尝试）。
    /// </summary>
    /// <param name="pk">用于生成的 PKM 模板（用于读取个人表信息等）。</param>
    /// <param name="sav">目标存档/训练家信息，用于地区/版本等上下文。</param>
    /// <param name="moves">所请求的招式数组（用于遇遭生成的过滤）。</param>
    /// <param name="vers">要尝试的游戏版本集合。</param>
    /// <returns>按优先顺序枚举的遭遇项集合。</returns>
    private static IEnumerable<IEncounterable> GetAllEncounters(PKM pk, ITrainerInfo sav, ReadOnlyMemory<ushort> moves, bool includeFatefulVariants, params GameVersion[] vers)
    {
        // An empty filtered list means no supported origin, not the core default range.
        if (vers.Length == 0)
            yield break;

        var orig_encs = EncounterMovesetGenerator.GenerateEncounters(pk, sav, moves, vers);
        foreach (var enc in orig_encs)
            yield return enc;

        if (includeFatefulVariants && !pk.FatefulEncounter)
        {
            var eventTemplate = pk.Clone();
            eventTemplate.FatefulEncounter = true;
            foreach (var enc in EncounterMovesetGenerator.GenerateEncounters(eventTemplate, sav, moves, vers))
                yield return enc;
        }

        var pi = pk.PersonalInfo;
        var orig_form = pk.Form;
        var fc = pi.FormCount;
        if (fc == 0) // not present in game
        {
            // try again using past-gen table
            pi = PersonalTable.USUM.GetFormEntry(pk.Species, 0);
            fc = pi.FormCount;
        }
        for (byte f = 0; f < fc; f++)
        {
            if (f == orig_form)
                continue;

            if (FormInfo.IsBattleOnlyForm(pk.Species, f, pk.Format))
                continue;

            pk.Form = f;
            pk.SetGender(pk.GetSaneGender());
            var encs = EncounterMovesetGenerator.GenerateEncounters(pk, moves, vers);
            foreach (var enc in encs)
                yield return enc;

            if (includeFatefulVariants && !pk.FatefulEncounter)
            {
                var eventTemplate = pk.Clone();
                eventTemplate.FatefulEncounter = true;
                var eventEncs = EncounterMovesetGenerator.GenerateEncounters(eventTemplate, moves, vers);
                foreach (var enc in eventEncs)
                    yield return enc;
            }
        }
    }

    /// <summary>
    /// 根据模板与请求参数决定所需的特性类型（普通 / 隐性 / 任意等）。
    /// </summary>
    /// <param name="template">PKM 模板（含当前特性/能力信息）。</param>
    /// <param name="set">战斗模板（可能包含对特性的指定）。</param>
    /// <returns>所请求的能力类型（Hidden / PossiblyHidden / NotHidden / Any）。</returns>
    public static AbilityRequest GetRequestedAbility(PKM template, IBattleTemplate set)
    {
        if (template.AbilityNumber == 4)
            return AbilityRequest.Hidden;

        var pi = template.PersonalInfo;
        var abils_count = pi.AbilityCount;
        if (abils_count <= 2 || pi is not IPersonalAbility12H h)
            return AbilityRequest.NotHidden;

        if (h.AbilityH == template.Ability)
            return AbilityRequest.PossiblyHidden;

        // if no set ability is specified, it is assumed as the first ability which can be the same as the HA
        if (set.Ability == -1 && h.Ability1 == h.AbilityH)
            return AbilityRequest.PossiblyHidden;

        return set.Ability == -1 ? AbilityRequest.Any : AbilityRequest.NotHidden; // Will allow any ability if ability is unspecified
    }

    private static bool TradebackValid(this PK1 pk1)
    {
        var valid = new LegalityAnalysis(pk1).Valid;
        if (!valid)
            pk1.CatchRate = pk1.Gen2Item;

        return valid;
    }

    /// <summary>
    /// Filter down the game list to search based on requested sets
    /// </summary>
    /// <param name="template">Template Pokémon with basic details set</param>
    /// <param name="destVer">Version in which the Pokémon needs to be imported</param>
    /// <param name="batchEdit">Whether settings currently allow batch commands</param>
    /// <param name="set">Set information to be used to filter the game list</param>
    /// <returns>List of filtered games to check encounters for</returns>


    /// <summary>
    /// 过滤可用于生成的游戏版本列表，基于模板、目标版本与优先设置。
    /// </summary>
    /// <param name="template">被用作生成基础的 PKM 模板。</param>
    /// <param name="destVer">目标导入版本（用于判断兼容性）。</param>
    /// <param name="batchEdit">当前是否允许批量命令（影响 RegenTemplate 的版本过滤）。</param>
    /// <param name="set">战斗模板（可能包含版本过滤指令）。</param>
    /// <returns>按优先级排列或过滤后的游戏版本数组。</returns>
    internal static GameVersion[] FilteredGameList(PKM template, GameVersion destVer, bool batchEdit, IBattleTemplate set)
    {
        if (batchEdit && set is RegenTemplate { Regen.VersionFilters: { Count: not 0 } x } && TryGetSingleVersion(x, out var single))
            return [.. single.Where(SettingsUtil.IsSupportedEncounterVersion)];

        var versionlist = GameUtil.GetVersionsWithinRange(template, template.Context)
            .Where(SettingsUtil.IsSupportedEncounterVersion).ToArray();
        GameVersion[] gamelist = APILegality.GameVersionPriority switch
        {
            GameVersionPriorityType.NativeOnly => [.. GetPairedVersions(destVer, versionlist).OrderByDescending(j => j == destVer)],
            GameVersionPriorityType.PriorityOrder => [.. PriorityOrder.Where(z => versionlist.Contains(z))],
            _ => [.. versionlist.OrderByDescending(z => z).ToArray()]
        };

        if (template.AbilityNumber == 4 && destVer.Generation < 8)
            gamelist = [.. gamelist.Where(z => z.Generation is not 3 and not 4)];
        if (gamelist.Contains(GameVersion.HGSS))
        {
            gamelist = [.. gamelist.Where(z => z != GameVersion.HGSS)];
            gamelist = [.. gamelist, GameVersion.HG];
            gamelist = [.. gamelist, GameVersion.SS];
        }
        if (gamelist.Contains(GameVersion.FRLG))
        {
            gamelist = [.. gamelist.Where(z => z != GameVersion.FRLG)];
            gamelist = [.. gamelist, GameVersion.FR];
            gamelist = [.. gamelist, GameVersion.LG];
        }
        return gamelist;
    }

    private static bool TryGetSingleVersion(IReadOnlyList<StringInstruction> filters, [NotNullWhen(true)] out GameVersion[]? gamelist)
    {
        gamelist = null;
        foreach (var filter in filters)
        {
            if (filter.PropertyName != nameof(IVersion.Version))
                continue;

            GameVersion value;
            if (int.TryParse(filter.PropertyValue, out var i))
            {
                value = (GameVersion)i;
            }
            else if (Enum.TryParse<GameVersion>(filter.PropertyValue, out var g))
            {
                value = g;
            }
            else
            {
                return false;
            }

            GameVersion[] result;
            if (value.IsValidSavedVersion())
            {
                result = [value];
            }
            else
            {
                result = [.. GameUtil.GameVersions.Where(z => value.Contains(z))];
            }

            gamelist = filter.Comparer switch
            {
                InstructionComparer.IsEqual => result,
                InstructionComparer.IsNotEqual => [.. GameUtil.GameVersions.Where(z => !result.Contains(z))],
                InstructionComparer.IsGreaterThan => [.. GameUtil.GameVersions.Where(z => result.Any(g => z > g))],
                InstructionComparer.IsGreaterThanOrEqual => [.. GameUtil.GameVersions.Where(z => result.Any(g => z >= g))],
                InstructionComparer.IsLessThan => [.. GameUtil.GameVersions.Where(z => result.Any(g => z < g))],
                InstructionComparer.IsLessThanOrEqual => [.. GameUtil.GameVersions.Where(z => result.Any(g => z <= g))],
                _ => result,
            };
            return gamelist.Length != 0;
        }
        return false;
    }

    private static readonly string[] MeisterNicknames =
    [
        "",
        "ポッちゃん",
        "Foppa",
        "Bloupi",
        "Mossy",
        "Pador",
        "",
        "",
        "",
        "",
        "",
    ];

    /// <summary>
    /// Grab a trainer from trainer database with mutated language
    /// </summary>
    /// <returns>ITrainerInfo of the trainer details</returns>

    /// <summary>
    /// 从 RegenSet / 存档或默认来源获取并返回用于生成的训练家信息（可能会按语言变体修改）。
    /// </summary>
    /// <param name="regen">再生配置集（可包含覆盖训练家设置）。</param>
    /// <param name="enc">当前遭遇模板（用于版本信息）。</param>
    /// <param name="set">战斗模板（用于昵称特殊处理等）。</param>
    /// <param name="dest">目标训练家信息，作为回退或默认来源。</param>
    /// <returns>用于生成 PKM 的训练家信息实例（可能已变更语言或来源）。</returns>
    private static ITrainerInfo GetTrainer(RegenSet regen, IEncounterTemplate enc, IBattleTemplate set, ITrainerInfo dest)
    {
        var ver = ResolveTrainerVersion(enc, dest);
        var mutate = regen.Extra.Language;

        bool isFarawayIslandMew = enc is EncounterStatic3 { Species: (ushort)Species.Mew, Location: 201 };
        if (isFarawayIslandMew)
            mutate = LanguageID.Japanese;

        // Edge case override for Meister Magikarp
        var idx = Array.IndexOf(MeisterNicknames, set.Nickname);
        if (idx > 0)
            mutate = (LanguageID)idx;

        if (AllowTrainerOverride && regen is { HasTrainerSettings: true, Trainer: not null })
            return mutate is null
                ? regen.Trainer
                : regen.Trainer.MutateLanguage(GetSafeTrainerLanguage(mutate.Value, ver), ver);

        var language = GetSafeTrainerLanguage(mutate ?? (LanguageID)dest.Language, ver);
        if (UseTrainerData)
            return TrainerSettings.GetSavedTrainerData(ver).MutateLanguage(language, ver);

        return isFarawayIslandMew
            ? GetFallbackTrainerForEventSource(ver, language, dest)
            : TrainerSettings.DefaultFallback(ver, language);
    }

    private static GameVersion ResolveTrainerVersion(IEncounterTemplate enc, ITrainerInfo dest)
    {
        // Some event templates intentionally use a generation mask (for example,
        // Gen4). When the destination is in that generation, use its concrete
        // version so the generated PKM receives the matching generation-specific
        // trainer fields instead of an arbitrary fallback version.
        if (enc.Generation == 4 && !enc.Version.IsValidSavedVersion() && dest.Version.IsValidSavedVersion() && dest.Generation == enc.Generation)
            return dest.Version;

        return enc.Version;
    }

    private static ITrainerInfo GetFallbackTrainerForEventSource(GameVersion version, LanguageID language, ITrainerInfo dest)
    {
        if (!version.IsValidSavedVersion())
            version = GameUtil.GameVersions.First(z => version.Contains(z));

        var consoleRegion = (byte)1;
        var country = (byte)49;
        var region = (byte)7;
        if (dest is IRegionOrigin origin)
        {
            consoleRegion = origin.ConsoleRegion;
            country = origin.Country;
            region = origin.Region;
        }

        var trainer = new SimpleTrainerInfo(version)
        {
            OT = dest.OT,
            TID16 = dest.TID16,
            SID16 = dest.SID16,
            Gender = dest.Gender,
            Language = (int)language,
            Context = version.Context,
            Generation = version.Generation,
            ConsoleRegion = consoleRegion,
            Country = country,
            Region = region,
        };

        return trainer.MutateLanguage(language, version);
    }

    private static LanguageID GetSafeTrainerLanguage(LanguageID language, GameVersion version) => version.Context switch
    {
        EntityContext.Gen1 => Language.GetSafeLanguage1(language, version),
        EntityContext.Gen2 => Language.GetSafeLanguage2(language),
        EntityContext.Gen3 => Language.GetSafeLanguage3(language),
        EntityContext.Gen4 or EntityContext.Gen5 or EntityContext.Gen6 => Language.GetSafeLanguage456(language),
        EntityContext.Gen9a => Language.GetSafeLanguage9a(language),
        _ => Language.GetSafeLanguage789(language),
    };

    /// <summary>
    /// Checks if the encounter is even valid before processing it
    /// </summary>
    /// <param name="set">showdown set</param>
    /// <param name="enc">encounter object</param>
    /// <param name="abilityreq">is HA requested</param>
    /// <param name="destVer">version to generate in</param>
    /// <returns>if the encounter is valid or not</returns>


    /// <summary>
    /// 在生成前检查遭遇是否符合模板的基本要求（等级、精灵球、性别、隐藏特性要求、shiny 匹配等）。
    /// </summary>
    /// <param name="set">期望的战斗模板。</param>
    /// <param name="enc">候选遭遇模板。</param>
    /// <param name="abilityreq">根据模板计算出的特性请求类型。</param>
    /// <param name="destVer">目标导入的游戏版本。</param>
    /// <returns>如果遭遇有效则返回 true，否则 false。</returns>
    private static bool IsEncounterValid(IBattleTemplate set, IEncounterTemplate enc, AbilityRequest abilityreq, GameVersion destVer)
    {
        if (enc is EncounterShadow3Colo { IsEReader: true } && set is not RegenTemplate { Regen.EncounterFilters.Count: > 0 })
            return false;

        if (enc is EncounterSlot3 && enc.Species == (ushort)Species.Unown && enc.Form != set.Form)
            return false;
        // Don't process if encounter min level is higher than requested level
        if (!IsRequestedLevelValid(set, enc))
            return false;

        // Don't process if the ball requested is invalid
        if (!IsRequestedBallValid(set, enc))
            return false;

        // Don't process if encounter and set shinies don't match
        if (!IsRequestedShinyValid(set, enc))
            return false;

        // Don't process if the requested set is Alpha and the Encounter is not
        if (!IsRequestedAlphaValid(set, enc, destVer))
            return false;

        // Don't process if the gender does not match the set
        if (set.Gender is not null && enc is IFixedGender { IsFixedGender: true } fg && fg.Gender != set.Gender)
            return false;

        // Don't process if PKM is definitely Hidden Ability and the PKM is from Gen 3 or Gen 4 and Hidden Capsule doesn't exist
        var gen = enc.Generation;
        if (abilityreq == AbilityRequest.Hidden && gen is 3 or 4 && destVer.Generation < 8)
            return false;

        if (set.Species == (ushort)Species.Pikachu)
        {
            switch (enc.Generation)
            {
                case 6 when set.Form != (enc is EncounterStatic6 ? enc.Form : 0):
                case >= 7 when set.Form != (enc is EncounterInvalid or IEncounterEgg ? 0 : enc.Form):
                    return false;
            }
        }
        if (ShouldMatchRequestedEVs() && enc.Generation > 2 && set.EVs.Sum() > 510 && destVer is not GameVersion.GP and not GameVersion.GE)
            return false;

        return destVer.ExistsInGame(set.Species, set.Form);
    }

    /// <summary>
    /// 检查所请求的等级是否在遭遇的可下调/最低等级范围内。
    /// </summary>
    /// <param name="set">战斗模板（包含 Level）。</param>
    /// <param name="enc">遭遇模板（包含 LevelMin 或 Downlevel 信息）。</param>
    /// <returns>如果请求等级有效则返回 true。</returns>
    public static bool IsRequestedLevelValid(IBattleTemplate set, IEncounterTemplate enc)
    {
        if (enc.LevelMin <= set.Level)
            return true;

        if (enc is IEncounterDownlevel dl && dl.GetDownleveledMin() <= set.Level)
            return true;

        return false;
    }

    /// <summary>
    /// 检查所请求的精灵球在该遭遇中是否有效（包含 Regen override 的特殊规则）。
    /// </summary>
    /// <param name="set">战斗模板（可能为 RegenTemplate 包含 Extra.Ball）。</param>
    /// <param name="enc">遭遇模板（可能包含 FixedBall）。</param>
    /// <returns>如果请求的精灵球在该遭遇下有效则返回 true。</returns>
    public static bool IsRequestedBallValid(IBattleTemplate set, IEncounterTemplate enc)
    {
        if (set is RegenTemplate rt && enc.FixedBall != Ball.None && ForceSpecifiedBall)
        {
            var reqball = rt.Regen.Extra.Ball;
            if (reqball != enc.FixedBall && reqball != Ball.None)
                return false;
        }
        return true;
    }

    /// <summary>
    /// 检查 Alpha 请求（仅在 RegenTemplate 中可用）是否与遭遇的 Alpha 状态一致。
    /// </summary>
    /// <param name="set">战斗模板，可能为 RegenTemplate。</param>
    /// <param name="enc">遭遇模板，可能实现 <see cref="IAlphaReadOnly"/>。</param>
    /// <returns>如果 Alpha 请求与遭遇一致或未指定则返回 true。</returns>
    public static bool IsRequestedAlphaValid(IBattleTemplate set, IEncounterTemplate enc) =>
        IsRequestedAlphaValid(set, enc, GameVersion.Any);

    public static bool IsRequestedAlphaValid(IBattleTemplate set, IEncounterTemplate enc, GameVersion destVer)
    {
        // No Alpha setting in base showdown
        if (set is not RegenTemplate rt)
            return true;

        // Check alpha request
        var requested = false;
        if (rt.Regen.HasExtraSettings)
            requested = rt.Regen.Extra.Alpha;

        if (enc is not IAlphaReadOnly a)
            return !requested || !IsAlphaSupportedDestination(destVer);

        return requested ? a.IsAlpha : !a.IsAlpha;
    }

    private static bool IsAlphaSupportedDestination(GameVersion destVer) => destVer is GameVersion.PLA or GameVersion.ZA;

    /// <summary>
    /// 检查所请求的 shiny 类型是否与遭遇允许的 shiny 类型兼容（包括 Regen 中的额外类型过滤）。
    /// </summary>
    /// <param name="set">战斗模板（可能包含 Shiny/Extra.ShinyType）。</param>
    /// <param name="enc">遭遇模板（包含 Shiny 字段或 MysteryGift 特例）。</param>
    /// <returns>如果 shiny 匹配/兼容则返回 true。</returns>
    public static bool IsRequestedShinyValid(IBattleTemplate set, IEncounterTemplate enc)
    {
        // Don't process if shiny value doesn't match
        if (set.Shiny && enc.Shiny == Shiny.Never)
            return false;

        if (!set.Shiny && enc.Shiny.IsShiny())
            return false;

        // Further shiny filtering if set is regen template
        if (set is RegenTemplate { Regen: { HasExtraSettings: true } regen } && enc.Generation != 9)
        {
            var shinytype = regen.Extra.ShinyType;
            if (shinytype == Shiny.AlwaysStar && enc.Shiny == Shiny.AlwaysSquare)
                return false;
            if (shinytype == Shiny.AlwaysSquare && enc.Shiny == Shiny.AlwaysStar)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Method to check if PID/IV has already set
    /// </summary>
    /// <param name="pk">pkm to check</param>
    /// <param name="enc">enc to check</param>

    /// <summary>
    /// 检查是否在 PreSetPIDIV 已设置了 PID/IV（某些遭遇会在 PreSet 阶段处理 PID/IV）。
    /// </summary>
    /// <param name="pk">当前 PKM 实例。</param>
    /// <param name="enc">遭遇模板。</param>
    /// <returns>若 PID/IV 已在 PreSet 阶段处理则返回 true。</returns>
    public static bool IsPIDIVSet(PKM pk, IEncounterTemplate enc) => enc switch
    {
        // If PID and IV is handled in PreSetPIDIV, don't set it here again and return out
        WA9 or IEncounter9a or ITeraRaid9 or EncounterStatic8N or EncounterStatic8NC or EncounterStatic8ND or EncounterStatic8U => true,
        IOverworldCorrelation8 o when o.GetRequirement(pk) == OverworldCorrelation8Requirement.MustHave => true,
        IStaticCorrelation8b s when s.GetRequirement(pk) == StaticCorrelation8bRequirement.MustHave => true,
        EncounterSlot3 when pk.Species == (ushort)Species.Unown => true,
        EncounterEgg8b => true,
        EncounterGift3 when pk.Species == (ushort)Species.Jirachi => true, //PKHeX handles this now for both Wishmkr and CHANNEL
        _ => false,
    };

    /// <summary>
    /// Sanity checking locations before passing them into ApplySetDetails.
    /// Some encounters may have an empty met location leading to an encounter mismatch. Use this function for all encounter pre-processing!
    /// </summary>
    /// <param name="pk">Entity to fix</param>
    /// <param name="enc">Matched encounter</param>
    private static PKM SanityCheckLocation(this PKM pk, IEncounterTemplate enc)
    {
        const int SharedNest = 162; // Shared Nest for online encounter
        pk.MetLocation = enc switch
        {
            EncounterStatic8N or EncounterStatic8ND or EncounterStatic8NC => SharedNest,
            _ => pk.MetLocation,
        };
        return pk;
    }

    /// <summary>
    /// Modifies the provided <see cref="pk"/> to the specifications required by <see cref="set"/>.
    /// </summary>
    /// <param name="pk">Converted final pkm to apply details to</param>
    /// <param name="set">Set details required</param>
    /// <param name="handler">Trainer to handle the Pokémon</param>
    /// <param name="enc">Encounter details matched to the Pokémon</param>
    /// <param name="regen">Regeneration information</param>
    /// <param name="criteria"></param>
    private static void ApplySetDetails(PKM pk, IBattleTemplate set, ITrainerInfo handler, IEncounterTemplate enc, RegenSet regen, EncounterCriteria criteria, ITrainerInfo? origin = null, bool preserveGen4Correlation = false)
    {
        // Faraway Island Mew is Japanese-only; other encounters inherit the origin trainer language.
        // 远方孤岛梦幻仅限日语；其他遭遇继承来源训练家语言，当前处理人仍使用目标存档。
        var originLanguage = (LanguageID)(origin?.Language ?? handler.Language);
        var language = regen.Extra.Language ??
            (enc is IFixedTrainer { IsFixedTrainer: true } or MysteryGift
                ? (LanguageID)pk.Language
                : enc is EncounterStatic3 { Species: (ushort)Species.Mew, Location: 201 }
                    ? LanguageID.Japanese
                    : originLanguage);
        var pidiv = MethodFinder.Analyze(pk);

        byte verifiedGender = pk.Gender;
        if (!preserveGen4Correlation)
            pk.SetPINGA(set, pidiv.Type, set.HiddenPowerType, enc);
        pk.SetSpeciesLevel(set, set.Form, enc, language);
        if (preserveGen4Correlation)
        {
            Gen4ShinyDispatchAudit.Value?.Invoke($"Gen4 dispatch species edit gender={pk.Gender} verified={verifiedGender}");
            pk.Gender = verifiedGender;
        }

        pk.SetDateLocks(enc);
        pk.SetHeldItem(set);

        // Actions that do not affect set legality
        pk.SetHandlerAndMemory(handler, enc);
        pk.SetFriendship(enc, set.Friendship);
        pk.SetRecordFlags(set.Moves);

        // Legality Fixing
        pk.SetALMMoves(set, enc);
        if (ShouldMatchRequestedEVs())
            pk.SetEV(set);
        pk.SetCorrectMetLevel(enc);
        pk.SetGVs();
        pk.SetPlusFlags();
        pk.SetHyperTrainingFlags(set, enc, criteria);
        pk.SetEncryptionConstant(enc);
        if (!preserveGen4Correlation)
        {
            pk.SetShinyBoolean(set.Shiny, enc, regen.Extra.ShinyType, pidiv.Type, criteria);
            pk.FixGender(set);
        }
        else
        {
            // Verified native static or regular grass candidates already
            // satisfy PID gender constraints; do not rewrite that gender.
            pk.Gender = verifiedGender;
        }

        // Final tweaks
        pk.SetGimmicks(set);
        pk.SetGigantamaxFactor(set, enc);
        pk.SetSuggestedRibbons(set, enc, SetAllLegalRibbons);
        pk.SetBelugaValues();
        pk.SetSuggestedContestStats(enc);
        pk.FixEdgeCases(enc);

        // Aesthetics
        pk.ApplyHeightWeight(enc);
        pk.SetSuggestedBall(enc, SetMatchingBalls, ForceSpecifiedBall, regen.Extra.Ball);
        pk.ApplyMarkings(UseMarkings);
        pk.ApplyBattleVersion(handler);
    }

    internal static IBattleTemplate GetEffectiveTemplate(IBattleTemplate set, byte generation)
    {
        if (set is not RegenTemplate regen)
            return set;

        bool relaxBuild = !MatchRequestedBuild;
        bool relaxNature = !MatchRequestedBuild || RequestedNatureMatchPolicy == RequestedNatureMatchPolicy.Ignore;
        if (!relaxBuild && !relaxNature)
            return set;

        var clone = new RegenTemplate(new ShowdownSet(regen.Text), generation) { Regen = regen.Regen };
        if (relaxNature)
            clone.Nature = Nature.Random;

        if (relaxBuild)
        {
            clone.Moves = [0, 0, 0, 0];
            Array.Fill(clone.IVs, -1);
        }
        return clone;
    }

    private static ReadOnlyMemory<ushort> GetRequestedMovesForMatching(IBattleTemplate set) =>
        MatchRequestedBuild ? new ReadOnlyMemory<ushort>(set.Moves) : ReadOnlyMemory<ushort>.Empty;

    private static EncounterCriteria GetRequestedCriteria(IBattleTemplate set, IPersonalInfo pi, EncounterMutation mutations)
    {
        var criteria = EncounterCriteria.GetCriteria(set, pi, mutations);
        if (!MatchRequestedBuild)
        {
            return criteria with
            {
                Nature = Nature.Random,
                IV_HP = -1,
                IV_ATK = -1,
                IV_DEF = -1,
                IV_SPA = -1,
                IV_SPD = -1,
                IV_SPE = -1,
            };
        }

        if (RequestedNatureMatchPolicy == RequestedNatureMatchPolicy.Ignore)
            return criteria with { Nature = Nature.Random };

        return criteria;
    }

    private static bool ShouldMatchRequestedEVs() => MatchRequestedBuild && MatchRequestedEVs;

    internal static bool AllowsMintAdjustedNature(PKM pk) =>
        MatchRequestedBuild &&
        RequestedNatureMatchPolicy == RequestedNatureMatchPolicy.AllowMintAdjusted &&
        pk.Format >= 8;

    internal static bool RequiresRequestedNature() =>
        MatchRequestedBuild && RequestedNatureMatchPolicy != RequestedNatureMatchPolicy.Ignore;

    private static bool ShouldOptimizeConstrainedIVs(IEncounterTemplate enc, IBattleTemplate set) =>
        MatchRequestedBuild &&
        RequiresRequestedNature() &&
        ConstrainedIVStrategy != CorrelationConstrainedIVStrategy.StrictRequestedIVs &&
        enc.Generation is 3 or 4 or 5;

    private static int GetConstrainedIVOptimizationAttempts(IEncounterTemplate enc, IBattleTemplate set) =>
        ShouldOptimizeConstrainedIVs(enc, set) ? 24 : 1;

    // Each IV contributes at most 287 (31 + 256). For a requested
    // competitive zero the 10000 bonus exceeds that maximum, so the
    // unconstrained upper bound is 10000 for that stat. Extra legality
    // constraints can only reduce this bound, never increase it.
    internal static int GetConstrainedIVScoreUpperBound(IBattleTemplate set)
    {
        int ceiling = 6 * 287;
        if (ConstrainedIVStrategy != CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes)
            return ceiling;
        if (set.IVs[1] == 0)
            ceiling += 10000 - 287;
        if (set.IVs[3] == 0)
            ceiling += 10000 - 287;
        return ceiling;
    }

    private static int GetConstrainedIVScore(PKM pk, IBattleTemplate set)
    {
        int score = 0;
        if (ConstrainedIVStrategy == CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes)
        {
            if (set.IVs[1] == 0 && pk.IV_ATK == 0)
                score += 10_000;
            // IBattleTemplate IV storage is HP/Atk/Def/Spe/SpA/SpD.
            if (set.IVs[3] == 0 && pk.IV_SPE == 0)
                score += 10_000;
        }

        Span<int> ivs = stackalloc int[6];
        pk.GetIVs(ivs);
        int perfectCount = 0;
        int total = 0;
        for (int i = 0; i < ivs.Length; i++)
        {
            if (ivs[i] == 31)
                perfectCount++;
            total += ivs[i];
        }

        score += perfectCount * 256;
        score += total;
        return score;
    }

    private static bool ShouldRelaxConstrainedEggIVs(EntityContext context, IBattleTemplate set) =>
        MatchRequestedBuild &&
        RequiresRequestedNature() &&
        ConstrainedIVStrategy != CorrelationConstrainedIVStrategy.StrictRequestedIVs &&
        context is EntityContext.Gen3 or EntityContext.Gen4 or EntityContext.Gen5;

    private static RegenTemplate GetEffectiveEggTemplate(RegenTemplate set, EntityContext context, byte generation)
    {
        if (!ShouldRelaxConstrainedEggIVs(context, set))
            return set;

        var clone = new RegenTemplate(new ShowdownSet(set.Text), generation) { Regen = set.Regen };
        for (int i = 0; i < clone.IVs.Length; i++)
        {
            if (ConstrainedIVStrategy == CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes && clone.IVs[i] == 0)
                continue;

            clone.IVs[i] = -1;
        }
        return clone;
    }

    /// <summary>
    /// Competitive IVs or PKHeX default IVs implementation
    /// </summary>
    /// <param name="pk"></param>
    /// <param name="apply">boolean to apply or not to apply markings</param>
    private static void ApplyMarkings(this PKM pk, bool apply = true)
    {
        if (!apply || pk.Format <= 3) // No markings if pk.Format is less than or equal to 3
            return;

        pk.SetMarkings();
    }

    /// <summary>
    /// Custom Marking applicator method
    /// </summary>
    public static Func<int, int, int> CompetitiveMarking(PKM pk)
    {
        return pk.Format < 7 ? GetSimpleMarking : GetComplexMarking;

        static int GetSimpleMarking(int val, int _) => val == 31 ? 1 : 0;
        static int GetComplexMarking(int val, int _) => val switch
        {
            31 => 1,
            30 => 2,
            _ => 0,
        };
    }

    /// <summary>
    /// Proper method to hyper train based on Showdown Sets. Also handles edge cases like ultra beasts
    /// </summary>
    /// <param name="pk">passed pkm object</param>
    /// <param name="set">showdown set to base hyper training on</param>
    /// <param name="enc">Encounter used to generate the Pokémon</param>
    /// <param name="criteria">Criteria used to generate the encounter</param>
    private static void SetHyperTrainingFlags(this PKM pk, IBattleTemplate set, IEncounterTemplate enc, EncounterCriteria criteria)
    {
        if (pk is not IHyperTrain t || pk.Species == (ushort)Species.Stakataka)
            return;

        // Game exceptions (IHyperTrain exists because of the field but game disallows hyper training)
        var history = EvolutionChain.GetEvolutionChainsAllGens(pk, enc);
        if (!t.IsHyperTrainingAvailable())
            return;
        if (t.GetHyperTrainMinLevel(history, pk.Context) > pk.CurrentLevel)
            return;

        // Try setting IVs to 31 directly if requested and legal before resorting to Hyper Training
        Span<int> ivs = stackalloc int[6];
        pk.GetIVs(ivs);
        bool modified = false;
        for (int i = 0; i < 6; i++)
        {
            if (set.IVs[i] != 31 || ivs[i] == 31)
                continue;

            var old = ivs[i];
            ivs[i] = 31;
            pk.SetIVs(ivs);
            if (new LegalityAnalysis(pk).Valid)
            {
                modified = true;
                continue;
            }

            ivs[i] = old;
            pk.SetIVs(ivs);
        }

        if (modified)
            pk.RefreshChecksum();

        t.HyperTrain(pk, set.IVs, criteria);

        // Handle special cases here for ultrabeasts
        switch (pk.Species)
        {
            case (int)Species.Kartana when pk.Nature == Nature.Timid && set.IVs[1] <= 21: // Speed boosting Timid Kartana ATK IVs <= 19
                t.HT_ATK = false;
                break;
            case (int)Species.Stakataka when pk.StatAlignment == Nature.Lonely && set.IVs[2] <= 17: // Atk boosting Lonely Stakataka DEF IVs <= 15
                t.HT_DEF = false;
                break;
            case (int)Species.Pyukumuku when set.IVs[2] == 0 && set.IVs[5] == 0 && pk.Ability == (int)Ability.InnardsOut: // 0 Def / 0 Spd Pyukumuku with innards out
                t.HT_DEF = false;
                t.HT_SPD = false;
                break;
        }
    }

    /// <summary>
    /// Sets past-generation Pokémon as Battle Ready for games that support it
    /// </summary>
    /// <param name="pk">Return PKM</param>
    /// <param name="trainer">Trainer to handle the <see cref="pk"/></param>
    private static void ApplyBattleVersion(this PKM pk, ITrainerInfo trainer)
    {
        if (!SetBattleVersion)
            return;

        if (pk is PK8 { SWSH: false } pk8)
        {
            Span<ushort> relearn = stackalloc ushort[4];
            pk8.GetRelearnMoves(relearn);

            pk8.ClearRelearnMoves();
            pk8.BattleVersion = trainer.Version == GameVersion.SWSH ? GameVersion.SW : trainer.Version;

            if (!new LegalityAnalysis(pk8).Valid)
            {
                pk8.BattleVersion = GameVersion.Any;
                pk8.SetRelearnMoves(relearn);
            }
        }
    }

    /// <summary>
    /// Set forms of specific species to form 0 since they cannot have a form while boxed
    /// </summary>
    /// <param name="pk">Pokémon passed to the method</param>

    /// <summary>
    /// 在将 Pokémon 装箱（box）时，针对无法有形态的物种将形态强制为 0。
    /// </summary>
    /// <param name="pk">要修改的 Pokémon 实例。</param>
    public static void SetBoxForm(this PKM pk)
    {
        if (pk.Format > 6)
            return;

        switch (pk.Species)
        {
            case (int)Species.Shaymin when pk.Form != 0:
            case (int)Species.Hoopa when pk.Form != 0:
            case (int)Species.Furfrou when pk.Form != 0:
                pk.Form = 0;
                if (pk is IFormArgument f)
                    f.FormArgument = 0;

                break;
        }
    }

    /// <summary>
    /// Handle Egg encounters (for example PGF events that were distributed as eggs)
    /// </summary>
    /// <param name="pk">pkm distributed as an egg</param>
    /// <param name="enc">encounter detail</param>
    /// <param name="tr">save file</param>

    /// <summary>
    /// 处理蛋类遭遇（例如某些事件会以蛋形式分发），将蛋强制孵化并设置相关属性。
    /// </summary>
    /// <param name="pk">分发为蛋的 PKM。</param>
    /// <param name="enc">对应的遭遇模板。</param>
    /// <param name="tr">用于生成的训练家信息（用于设置语言等）。</param>
    private static void HandleEggEncounters(this PKM pk, IEncounterTemplate enc, ITrainerInfo tr)
    {
        if (!pk.IsEgg)
            return; // should be checked before, but condition added for future usecases
        // Handle egg encounters. Set them as traded and force hatch them before proceeding
        pk.ForceHatchPKM();
        if (enc is MysteryGift { IsEgg: true })
        {
            if (enc is EncounterGift3)
                pk.MetLevel = 0; // hatched

            pk.Language = tr.Language;
            pk.SetTrainerData(tr);
        }
        if (pk.Species is not (ushort)Species.Manaphy)
            pk.EggLocation = Locations.TradedEggLocation(enc.Generation, enc.Version);
    }

    /// <summary>
    /// Set IV Values for the Pokémon
    /// </summary>

    /// <summary>
    /// 根据传入的 set 与 PID/IV 方法设置 IV（以及必要时的 PID/EC 相关处理）。
    /// </summary>
    /// <param name="pk">要设置的 Pokémon。</param>
    /// <param name="set">战斗模板，包含期望的 IV/隐性属性等。</param>
    /// <param name="method">PID/IV 的确定方法（由 MethodFinder 分析得出）。</param>
    /// <param name="hpType">Hidden Power 类型（HP IV 类型）。</param>
    /// <param name="enc">生成该 Pokémon 的遭遇模板。</param>
    private static void SetPINGA(this PKM pk, IBattleTemplate set, PIDType method, int hpType, IEncounterTemplate enc)
    {
        if (enc is not EncounterStatic4Pokewalker && (enc.Generation > 2 || (enc.Generation <= 2 && pk.Format >= 7)))
            ShowdownEdits.SetNature(pk, set, enc);

        // If PID and IV is handled in PreSetPIDIV, don't set it here again and return out
        bool changeEC = false;
        if (AllowBatchCommands && set is RegenTemplate { Regen: { HasBatchSettings: true } regen })
        {
            if (regen.TryGetBatchValue(nameof(IRibbonSetMark8.RibbonMarkCurry), out var hasCurry))
            {
                bool setCurryMark = string.Equals(hasCurry, "true", StringComparison.OrdinalIgnoreCase);
                if (setCurryMark)
                {
                    changeEC = enc.Context == EntityContext.Gen8; // for Gen8 encounters, we need to break the correlation
                    // Eagerly set the mark so that verifiers can know it was curry.
                    if (pk is IRibbonSetMark8 r8)
                        r8.RibbonMarkCurry = true;
                }
            }
        }

        if (IsPIDIVSet(pk, enc) && !changeEC)
            return;

        if (changeEC)
            pk.SetRandomEC(); // break correlation

        if (enc is MysteryGift mg && enc.Species != (ushort)Species.Manaphy)
        {
            Span<int> ivs = stackalloc int[6];
            pk.GetIVs(ivs);
            Span<int> mgIvs = stackalloc int[6];
            mg.GetIVs(mgIvs);
            for (int i = 0; i < mgIvs.Length; i++)
                ivs[i] = mgIvs[i] > 31 ? set.IVs[i] : mgIvs[i];

            pk.SetIVs(ivs);
            if (enc.Generation is not (3 or 4))
                return;
        }

        if (enc is IFixedIVSet { IVs.IsSpecified: true })
            return;

        if (enc.Generation is not (3 or 4))
        {
            pk.SetIVs(set.IVs);
            if (pk is not IAwakened)
                return;

            pk.SetAwakenedValues(set);
            return;
        }

        switch (enc)
        {
            case EncounterSlot3XD:
            case EncounterShadow3XD:
            case EncounterShadow3Colo:
            case PCD:
            case IEncounterEgg:
                return;
            // EncounterTrade4 doesn't have fixed PIDs, so don't early return
            case EncounterTrade3:
            case EncounterTrade4PID:
            case EncounterTrade4RanchGift:
                pk.SetEncounterTradeIVs();
                return; // Fixed PID, no need to mutate
        }
        // Handle mismatching abilities due to a PID re-roll
        // Check against ability index because the Pokémon could be a pre-evo at this point
        if (pk.Ability != set.Ability)
            pk.RefreshAbility(pk is PK5 { HiddenAbility: true } ? 2 : pk.AbilityNumber >> 1);

        var ability_idx = GetRequiredAbilityIdx(pk, set);
        if (set.Ability == -1 || set.Ability == pk.Ability || pk.AbilityNumber >> 1 == ability_idx || ability_idx == -1)
            return;

        var abilitypref = enc.Ability;
        ShowdownEdits.SetAbility(pk, set, abilitypref);
    }

    /// <summary>
    /// Set Ganbaru Values after IVs are fully set
    /// </summary>
    /// <param name="pk">PKM to set GVs on</param>

    /// <summary>
    /// 为实现了 IGanbaru 的 PKM 设置建议的 Ganbaru 值（GVs）。
    /// </summary>
    /// <param name="pk">要设置的 Pokémon。</param>
    private static void SetGVs(this PKM pk)
    {
        if (pk is not IGanbaru g)
            return;

        g.SetSuggestedGanbaruValues(pk);
    }

    /// <summary>
    /// Set PIDIV for raid PKM via XOROSHIRO incase it is transferred to future generations to preserve the IVs
    /// </summary>
    /// <param name="pk">Pokémon to be edited</param>
    /// <param name="enc">Raid encounter encounterable</param>
    /// <param name="set">Set to pass in requested IVs</param>
    /// <param name="criteria"></param>

    /// <summary>
    /// 为 Tera 及其它 raid/遭遇的 PKM 预先设置 PID/IV（使用特定 RNG/种子策略以匹配遭遇规则）。
    /// </summary>
    /// <param name="pk">要设置的 Pokémon 对象。</param>
    /// <param name="enc">遭遇模板（可能为 ITeraRaid9、IOverworldCorrelation8 等）。</param>
    /// <param name="set">战斗模板（包含期望的 IV/Tr 等）。</param>
    /// <param name="criteria">用于生成的标准（性格、性别、IV 限制等）。</param>
    private static void PreSetPIDIV(this PKM pk, IEncounterTemplate enc, IBattleTemplate set, EncounterCriteria criteria)
    {
        var pidiv = MethodFinder.Analyze(pk);
        if (enc is ITeraRaid9)
        {
            var pk9 = (PK9)pk;
            if (enc is EncounterTera9 t) FindTeraPIDIV(pk9, t, set, criteria);
            else if (enc is EncounterDist9 d) FindTeraPIDIV(pk9, d, set, criteria);
            else if (enc is EncounterMight9 m) FindTeraPIDIV(pk9, m, set, criteria);
            if (set.TeraType != MoveType.Any && set.TeraType != pk9.TeraType)
                pk9.SetTeraType(set.TeraType);
        }
        else if (enc is IOverworldCorrelation8 eo)
        {
            if (eo.GetRequirement(pk) != OverworldCorrelation8Requirement.MustHave)
                return;
            var flawless = 0;
            if (enc is EncounterStatic8 estatic8)
                flawless = estatic8.FlawlessIVCount;

            // Attempt to give them requested 0 ivs at the very least unless they specifically request for all random ivs
            Span<int> cloned = stackalloc int[set.IVs.Length];
            if (set.IVs.Contains(31) || set.IVs.Contains(0))
            {
                for (int i = 0; i < set.IVs.Length; i++)
                    cloned[i] = set.IVs[i] != 0 ? 31 : 0;
            }
            else
            {
                cloned = set.IVs;
            }

            var pk8 = (PK8)pk;
            var shiny = set is RegenTemplate r ? r.Regen.Extra.ShinyType : set.Shiny ? Shiny.Always : Shiny.Never;
            if (!SimpleEdits.TryApplyHardcodedSeedWild8(pk8, enc, cloned, shiny))
                FindWildPIDIV8(pk8, shiny, flawless);
        }
        else if (enc is EncounterSlot3 { Species: (ushort)Species.Unown } enc3)
        {
            enc3.SetFromIVsUnown((PK3)pk, criteria);
        }

    }

    private static void FindTeraPIDIV<T>(PK9 pk, T enc, IBattleTemplate set, EncounterCriteria criteria) where T : ITeraRaid9, IEncounterTemplate
    {
        if (IsMatchCriteria9(pk, set, criteria))
            return;

        // A raid with a fixed shiny state cannot satisfy the opposite request.
        // Skip it so the legalizer can try another encounter instead of searching forever.
        if ((set.Shiny && enc.Shiny == Shiny.Never) || (!set.Shiny && enc.Shiny == Shiny.Always))
            return;

        // Bound seed searches during bulk generation; an impossible criteria combination
        // must not spend billions of iterations on a single encounter candidate.
        const uint MaxTeraPIDIVSearchAttempts = 1_000_000;

        uint count = 0;
        uint finalseed = 0;
        ulong seed = Util.Rand.Rand64();
        Span<int> ivs = stackalloc int[6];
        do
        {
            CheckSearchBudget();
            var pi = PersonalTable.SV.GetFormEntry(enc.Species, enc.Form);
            var rand = new Xoroshiro128Plus(seed);
            seed = rand.NextInt(uint.MaxValue);
            if (!enc.CanBeEncountered((uint)seed))
                continue;
            rand = new Xoroshiro128Plus(seed);
            pk.EncryptionConstant = (uint)rand.NextInt(uint.MaxValue);
            var fakeTID = (uint)rand.NextInt();
            uint pid = (uint)rand.NextInt();
            if (enc.Shiny == Shiny.Random) // let's decide if it's shiny or not!
            {
                int i = 1;
                bool isShiny;
                uint xor;
                while (true)
                {
                    xor = ShinyUtil.GetShinyXor(pid, fakeTID);
                    isShiny = xor < 16;
                    if (isShiny)
                    {
                        if (xor != 0)
                            xor = 1;
                        break;
                    }
                    if (i >= 1)
                        break;
                    pid = (uint)rand.NextInt();
                    i++;
                }
                ShinyUtil.ForceShinyState(isShiny, ref pid, pk.ID32, xor);
            }
            else if (enc.Shiny == Shiny.Always)
            {
                var tid = (ushort)fakeTID;
                var sid = (ushort)(fakeTID >> 16);
                if (!ShinyUtil.GetIsShiny6(fakeTID, pid)) // battled
                    pid = ShinyUtil.GetShinyPID(tid, sid, pid, 0);
                if (!ShinyUtil.GetIsShiny6(pk.ID32, pid)) // captured
                    pid = ShinyUtil.GetShinyPID(pk.TID16, pk.SID16, pid, ShinyUtil.GetShinyXor(pid, fakeTID) == 0 ? 0u : 1u);
            }
            else // Never
            {
                if (ShinyUtil.GetIsShiny6(fakeTID, pid)) // battled
                    pid ^= 0x1000_0000;
                if (ShinyUtil.GetIsShiny6(pk.ID32, pid)) // captured
                    pid ^= 0x1000_0000;
            }
            pk.PID = pid;
            if (pk.IsShiny != set.Shiny)
                continue;

            ivs.Fill(-1);
            for (int i = 0; i < enc.FlawlessIVCount; i++)
            {
                int index;
                do { index = (int)rand.NextInt(6); }
                while (ivs[index] != -1);
                ivs[index] = 31;
            }

            for (int i = 0; i < 6; i++)
            {
                if (ivs[i] == -1)
                    ivs[i] = (int)rand.NextInt(32);
            }
            if (!criteria.IsIVsCompatibleSpeedLast(ivs))
                continue;
            pk.IV_HP = ivs[0];
            pk.IV_ATK = ivs[1];
            pk.IV_DEF = ivs[2];
            pk.IV_SPA = ivs[3];
            pk.IV_SPD = ivs[4];
            pk.IV_SPE = ivs[5];

            int abil = enc.Ability switch
            {
                AbilityPermission.Any12H => (int)rand.NextInt(3) << 1,
                AbilityPermission.Any12 => (int)rand.NextInt(2) << 1,
                _ => (int)enc.Ability,
            };
            pk.RefreshAbility(abil >> 1);

            var gr = pi.Gender;
            Gender gender = gr switch
            {
                PersonalInfo.RatioMagicGenderless => Gender.Genderless,
                PersonalInfo.RatioMagicFemale => Gender.Female,
                PersonalInfo.RatioMagicMale => Gender.Male,
                _ => (Gender)Encounter9RNG.GetGender(gr, rand.NextInt(100)),
            };
            if (criteria.IsSpecifiedGender() && !criteria.IsSatisfiedGender((byte)gender))
                continue;
            pk.Gender = (byte)gender;

            Nature nature = enc.Species == (int)Species.Toxtricity ? ToxtricityUtil.GetRandomNature(ref rand, pk.Form) : (Nature)rand.NextInt(25);
            if (criteria.Nature != Nature.Random && nature != criteria.Nature)
                continue;
            pk.Nature = pk.StatAlignment = nature;

            pk.HeightScalar = (byte)(rand.NextInt(0x81) + rand.NextInt(0x80));
            pk.WeightScalar = (byte)(rand.NextInt(0x81) + rand.NextInt(0x80));
            pk.Scale = enc switch
            {
                EncounterMight9 m => m.ScaleType.GetSizeValue(m.Scale, ref rand),
                EncounterDist9 d => d.ScaleType.GetSizeValue(d.Scale, ref rand),
                _ => SizeType9Extensions.GetSizeValue(0, 0, ref rand),
            };
            finalseed = (uint)seed;
            break;
        } while (++count < MaxTeraPIDIVSearchAttempts);

        var type = Tera9RNG.GetTeraType(finalseed, enc.TeraType, enc.Species, enc.Form);
        pk.TeraTypeOriginal = (MoveType)type;
        if (set.TeraType != MoveType.Any && (MoveType)type != set.TeraType && TeraTypeUtil.CanChangeTeraType(enc.Species))
            pk.SetTeraType(set.TeraType);
    }

    /// <summary>
    /// Wild PID IVs being set through XOROSHIRO128
    /// </summary>
    /// <param name="pk">Pokémon to edit</param>
    /// <param name="shiny">Shinytype requested</param>
    /// <param name="flawless">number of flawless ivs</param>
    /// <param name="fixedseed">Optional fixed RNG seed</param>

    /// <summary>
    /// 使用 XOROSHIRO128 算法为野生（Gen8）遭遇寻找满足要求的 PID/IV（支持固定/随机种子）。
    /// </summary>
    /// <param name="pk">要设置的 PK8 实例。</param>
    /// <param name="shiny">期望的 shiny 类型。</param>
    /// <param name="flawless">需要的完美 IV 数量。</param>
    /// <param name="fixedseed">可选：固定 RNG 种子（用于可重复性）。</param>
    public static void FindWildPIDIV8(PK8 pk, Shiny shiny, int flawless = 0, uint? fixedseed = null)
    {
        // Modified version of the standard XOROSHIRO algorithm (32 bit seed 0, same const seed 1)
        // EC -> PID -> Flawless IV rolls -> Non-flawless IVs -> height -> weight
        uint seed;
        Xoroshiro128Plus rng;

        if (fixedseed != null)
        {
            seed = (uint)fixedseed;
            rng = new Xoroshiro128Plus(seed);

            pk.EncryptionConstant = (uint)rng.NextInt();
            pk.PID = (uint)rng.NextInt();
        }
        else
        {
            while (true)
            {
                CheckSearchBudget();
                seed = Util.Rand32();
                rng = new Xoroshiro128Plus(seed);

                pk.EncryptionConstant = (uint)rng.NextInt();
                pk.PID = (uint)rng.NextInt();

                var xor = pk.ShinyXor;
                switch (shiny)
                {
                    case Shiny.Never when xor < 16:
                    case Shiny.Always when xor >= 16:
                    case Shiny.AlwaysStar when xor is 0 or >= 16:
                    case Shiny.AlwaysSquare when xor != 0:
                        continue;
                }

                // Every other case can be valid and genned, so break out
                break;
            }
        }

        // Square shiny: if not xor0, force xor0
        // Always shiny: if not xor0-15, force xor0
        bool editnecessary = shiny switch
        {
            Shiny.AlwaysSquare when pk.ShinyXor != 0 => true,
            Shiny.Always when !pk.IsShiny => true,
            _ => false,
        };
        if (editnecessary)
            pk.PID = SimpleEdits.GetShinyPID(pk.TID16, pk.SID16, pk.PID, 0);

        // RNG is fixed now, and you have the requested shiny!
        Span<int> ivs = [-1, -1, -1, -1, -1, -1];
        for (int i = ivs.Count(31); i < flawless; i++)
        {
            int index = (int)rng.NextInt(6);
            while (ivs[index] != -1)
            {
                index = (int)rng.NextInt(6);
            }

            ivs[index] = 31;
        }

        for (int i = 0; i < 6; i++)
        {
            if (ivs[i] == -1)
                ivs[i] = (int)rng.NextInt(32);
        }

        pk.IV_HP = ivs[0];
        pk.IV_ATK = ivs[1];
        pk.IV_DEF = ivs[2];
        pk.IV_SPA = ivs[3];
        pk.IV_SPD = ivs[4];
        pk.IV_SPE = ivs[5];

        var height = (int)rng.NextInt(0x81) + (int)rng.NextInt(0x80);
        var weight = (int)rng.NextInt(0x81) + (int)rng.NextInt(0x80);
        pk.HeightScalar = (byte)height;
        pk.WeightScalar = (byte)weight;
    }
    private static bool IsMatchCriteria9(PK9 pk, IBattleTemplate template, EncounterCriteria criteria, bool compromise = false)
    {
        // compromise on nature since they can be minted
        if (criteria.Nature != Nature.Random && criteria.Nature != pk.Nature && !compromise) // match nature
            return false;

        if (template.Gender is (0 or 1) && template.Gender != pk.Gender) // match gender
            return false;

        if (template.Form != pk.Form && !FormInfo.IsFormChangeable(pk.Species, pk.Form, template.Form, EntityContext.Gen9, pk.Context)) // match form -- Toxtricity etc
            return false;
        return template.Shiny == pk.IsShiny;
    }
    private static int GetRequiredAbilityIdx(PKM pkm, IBattleTemplate set)
    {
        if (set.Ability == -1)
            return -1;

        var temp = pkm.Clone();
        temp.Species = set.Species;
        temp.SetAbilityIndex(pkm.AbilityNumber >> 1);
        if (temp.Ability == set.Ability)
            return -1;

        return temp.PersonalInfo.GetIndexOfAbility(set.Ability);
    }

    /// <summary>
    /// Method to get the correct met level for a Pokémon. Move up the met level till all moves are legal
    /// </summary>
    /// <param name="pk">Pokémon</param>
    /// <param name="enc"></param>

    /// <summary>
    /// 计算并设置正确的 MetLevel（来源等级），在需要时降低 MetLevel 以使招式合法。
    /// </summary>
    /// <param name="pk">要修改的 Pokémon。</param>
    /// <param name="enc">原始遭遇模板（用于上下文判断）。</param>
    public static void SetCorrectMetLevel(this PKM pk, IEncounterTemplate enc)
    {
        var current = pk.CurrentLevel;
        var met = pk.MetLevel;
        if (met > current)
            pk.MetLevel = current;

        if (met == current)
            return;

        bool wasMetLost = enc.Context switch
        {
            EntityContext.Gen1 or EntityContext.Gen2 => pk.Context is not (EntityContext.Gen1 or EntityContext.Gen2),
            EntityContext.Gen3 => pk.Context is not EntityContext.Gen3,
            EntityContext.Gen4 => pk.Context is not EntityContext.Gen4,
            _ => enc.Version is GameVersion.GO && pk.MetLocation is Locations.GO8,
        };
        if (!wasMetLost)
            return;

        if (new LegalityAnalysis(pk).Info.Moves.All(z => z.Valid) && pk.Species != (ushort)Species.Shedinja)
            return; // Not an issue with moves

        pk.MetLevel = current;
        var range = Math.Min(3, current - met);
        for (int i = 0; i < range; i++)
        {
            var la = new LegalityAnalysis(pk);
            if (la.Info.Moves.All(z => z.Valid))
                return;
            pk.MetLevel--;
        }

        pk.MetLevel = met; // Set back to normal if nothing legalized
    }

    /// <summary>
    /// Edge case memes for weird properties that I have no interest in setting for other Pokémon.
    /// </summary>
    /// <param name="pk">Pokémon to edit</param>
    /// <param name="enc">Encounter the <see cref="pk"/> originated rom</param>

    /// <summary>
    /// 处理若干边缘情况（如空昵称、特定世代的区域修正、Vivillon 图案等）。
    /// </summary>
    /// <param name="pk">待修复的 Pokémon。</param>
    /// <param name="enc">来源遭遇模板（用于某些世代/事件判断）。</param>
    private static void FixEdgeCases(this PKM pk, IEncounterTemplate enc)
    {
        if (pk.Nickname.Length == 0)
            pk.ClearNickname();

        // Shiny Manaphy Egg
        if (enc is MysteryGift { Species: (int)Species.Manaphy, Generation: 4 } && pk.IsShiny)
        {
            pk.EggLocation = Locations.LinkTrade4;
            if (pk.Format != 4)
                return;

            pk.MetLocation = pk.HGSS ? Locations.HatchLocationHGSS : Locations.HatchLocationDPPt;
        }

        // CXD only has a male trainer
        if (pk is { Version: GameVersion.CXD, OriginalTrainerGender: (int)Gender.Female }) // Colosseum and XD are sexist games.
            pk.OriginalTrainerGender = (int)Gender.Male;

        // VC Games are locked to console region (modify based on language)
        if (pk is PK7 pk7 && enc.Generation <= 2)
            pk7.FixVCRegion();

        // Vivillon pattern fixes if necessary
        if (pk is IGeoTrack && pk.Species is (int)Species.Vivillon or (int)Species.Spewpa or (int)Species.Scatterbug)
            pk.FixVivillonRegion();
    }

    /// <summary>
    /// Fix region locked VCs for PK7s
    /// </summary>
    /// <param name="pk7">PK7 to fix</param>

    /// <summary>
    /// 修复 VC（Virtual Console）平台上因语言/地区导致的 Vivillon 图案地区信息。
    /// </summary>
    /// <param name="pk7">要修复的 PK7 实例。</param>
    public static void FixVCRegion(this PK7 pk7)
    {
        var valid = Locale3DS.IsRegionLockedLanguageValidVC(pk7.ConsoleRegion, pk7.Language)
            && Locale3DS.IsConsoleRegionCountryValid(pk7.ConsoleRegion, pk7.Country);
        if (valid)
            return;
        var result = GetVivillonRegion((LanguageID)pk7.Language);
        if (result == default)
            return;
        pk7.ConsoleRegion = result.ConsoleRegion;
        pk7.Country = result.Country;
        pk7.Region = result.Region;
    }

    /// <summary>
    /// Handle search criteria for very specific encounters.
    /// </summary>

    /// <summary>
    /// 处理特定遭遇的搜索准则（例如强制随机性或 Unown 的形态映射）。
    /// </summary>
    /// <param name="criteria">当前的遭遇搜索准则。</param>
    /// <param name="enc">遭遇模板（用于特定物种/世代判定）。</param>
    /// <param name="set">战斗模板（用于某些物种的特殊判定，如 Pyukumuku）。</param>
    /// <returns>可能调整后的遭遇准则。</returns>
    public static EncounterCriteria SetSpecialCriteria(EncounterCriteria criteria, IEncounterTemplate enc, IBattleTemplate set)
    {
        if (enc is (IEncounterEgg and not EncounterEgg8b))
            return criteria;
        
        if (enc is EncounterStatic8U)
            return criteria with { Nature = Nature.Random };
        criteria = enc.Species switch
        {
            (int)Species.Kartana when criteria is { Nature: Nature.Timid, IV_ATK: <= 21 } => // Beast Boost: Speed
                Revise(criteria, atk: criteria.IV_ATK),
            (int)Species.Stakataka when criteria is { Nature: Nature.Lonely, IV_DEF: <= 17 } => // Beast Boost: Attack
                Revise(criteria, def: criteria.IV_DEF, spe: criteria.IV_SPE),
            (int)Species.Pyukumuku when criteria is { IV_DEF: 0, IV_SPD: 0 } && set.Ability == (int)Ability.InnardsOut =>
                Revise(criteria, def: criteria.IV_DEF, spd: criteria.IV_SPD),
            (int)Species.Unown when enc.Generation is 4 => criteria with { Form = (sbyte)set.Form },
            _ => Revise(criteria, atk: criteria.IV_ATK == 0 ? (sbyte)0 : (sbyte)-1, spe: criteria.IV_SPE == 0 ? (sbyte)0 : (sbyte)-1),
        };
        if (enc.Generation > 7)
            criteria = criteria with { Nature = Nature.Random };
        return criteria;
    }

    private static EncounterCriteria Revise(EncounterCriteria enc,
        sbyte hp = -1, sbyte atk = -1, sbyte def = -1, sbyte spa = -1, sbyte spd = -1, sbyte spe = -1)
        => enc with
        {
            IV_HP = hp,
            IV_ATK = atk,
            IV_DEF = def,
            IV_SPA = spa,
            IV_SPD = spd,
            IV_SPE = spe,
        };

    /// <summary>
    /// Handle edge case Vivillon legality if the Trainer Data region is invalid
    /// </summary>
    /// <param name="pk">pkm to fix</param>

    /// <summary>
    /// 如果 Vivillon 的 Trainer Data 区域无效，则尝试基于形态修正该 Pokémon 的区域/主机信息。
    /// </summary>
    /// <param name="pk">要修复的 PKM。</param>
    public static void FixVivillonRegion(this PKM pk)
    {
        if (pk is not IGeoTrack g)
            return;

        var valid = Vivillon3DS.IsPatternValid(pk.Form, g.ConsoleRegion);
        if (valid)
            return;

        var (consoleRegion, region, country) = GetVivillonRegion(pk.Form);
        g.ConsoleRegion = consoleRegion;
        g.Region = region;
        g.Country = country;
    }

    private static (byte ConsoleRegion, byte Region, byte Country) GetVivillonRegion(int form) => form switch
    {
        // 5: JP
        // 7, 14: USA
        // else: EUR
        5 => (0, 0, 001),
        7 or 14 => (1, 0, 049),
        _ => (2, 0, 105),
    };

    private static (byte ConsoleRegion, byte Region, byte Country) GetVivillonRegion(LanguageID language) => language switch
    {
        LanguageID.German or LanguageID.Italian => (2, 0, 105),
        LanguageID.Japanese => (0, 0, 1),
        LanguageID.Korean => (5, 0, 136),
        _ => (1, 0, 49),
    };

    /// <summary>
    /// Wrapper function for GetLegalFromTemplate but with a Timeout
    /// </summary>

    /// <summary>
    /// 带超时包装的同步调用入口，调用 GetLegalFromTemplate 并在超时后返回超时状态。
    /// </summary>
    /// <param name="dest">目标训练家信息。</param>
    /// <param name="template">PKM 模板。</param>
    /// <param name="set">战斗模板。</param>
    /// <param name="enc">可选原始遭遇以优先匹配。</param>
    /// <returns>异步合法化结果（包含生成的 PKM 与状态）。</returns>
    public static AsyncLegalizationResult GetLegalFromTemplateTimeout(this ITrainerInfo dest, PKM template, IBattleTemplate set, IEncounterable? enc = null) =>
        GetLegalFromTemplateTimeout(dest, template, set, CancellationToken.None, enc);

    /// <summary>Cooperative cancellation and a shared deadline for normal and egg generation.</summary>
    public static AsyncLegalizationResult GetLegalFromTemplateTimeout(this ITrainerInfo dest, PKM template, IBattleTemplate set, CancellationToken cancellationToken, IEncounterable? enc = null) =>
        GetLegalFromTemplateTimeoutCore(dest, template, set, cancellationToken, enc, false);

    internal static AsyncLegalizationResult GetLegalFromTemplateRepairTimeout(this ITrainerInfo dest, PKM template, IBattleTemplate set, CancellationToken cancellationToken, IEncounterable? enc = null) =>
        GetLegalFromTemplateTimeoutCore(dest, template, set, cancellationToken, enc, true);

    private static AsyncLegalizationResult GetLegalFromTemplateTimeoutCore(ITrainerInfo dest, PKM template, IBattleTemplate set, CancellationToken cancellationToken, IEncounterable? enc, bool retainAccepted)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var previousSettings = ActiveSettings.Value;
        ActiveSettings.Value = previousSettings ?? CaptureSettings();
        var timer = Stopwatch.StartNew();
        using var budget = EnterSearchBudget(Timeout, cancellationToken);
        RepairCandidateCheckpoint? checkpoint = retainAccepted ? new(template) : null;
        AsyncLegalizationResult Complete(PKM candidate, LegalizationResult status, string stage, string code, string message) =>
            new(candidate, status)
            {
                Failure = status == LegalizationResult.Regenerated ? null :
                    new LegalizationFailure(stage, code, message, timer.ElapsedMilliseconds)
            };
        try
        {
            if (!EnableDevMode && ALMVersion.GetIsMismatch())
                return Complete(template, LegalizationResult.VersionMismatch, "Compatibility", "CoreVersionMismatch", "PKHeX and plugin versions do not match.");
            if (InvocationExpired())
                return Complete(template, LegalizationResult.Timeout, "Preparation", "DeadlineExceeded", "The invocation budget expired before search.");

            // A ShowdownSet and its normalized RegenTemplate use the same egg dispatch.
            if (set is ShowdownSet showdown)
                set = new RegenTemplate(showdown, dest.Generation);
            bool isEggRequest = set is RegenTemplate rs &&
                (rs.Regen.Extra.Egg || (rs.Regen.Batch?.Instructions?.Any(i => i.PropertyName == "IsEgg" && i.PropertyValue.Equals("True", StringComparison.OrdinalIgnoreCase)) == true));
            PKM res;
            LegalizationResult status;
            if (isEggRequest)
                res = dest.GenerateEgg((RegenTemplate)set, out status);
            else
                res = GetLegalFromTemplateCore(dest, template, set, out status, enc, null, false, checkpoint);

            if (InvocationExpired() || status == LegalizationResult.Timeout)
            {
                // Never infer acceptance from the returned timeout template. Only the
                // generator's explicit success or its validated score checkpoint qualifies.
                if (!isEggRequest && checkpoint is not null)
                {
                    if (status == LegalizationResult.Regenerated)
                        checkpoint.Capture(res);
                    if (checkpoint.TryGet(cancellationToken) is { } accepted)
                        return Complete(accepted, LegalizationResult.Regenerated, "", "", "");
                }
                return Complete(res, LegalizationResult.Timeout, "Search", "DeadlineExceeded", "The invocation budget expired during generation.");
            }
            if (status == LegalizationResult.Regenerated && !FinalLegalityValidator.IsAccepted(res))
                return Complete(res, LegalizationResult.Failed, "FinalValidation", "InvalidCandidate", "The generated candidate failed the final legality check.");
            return Complete(res, status, isEggRequest ? "EggSearch" : "EncounterSearch", "GenerationFailed", "No accepted candidate was generated.");
        }
        catch (LegalizationDeadlineException)
        {
            if (checkpoint?.TryGet(cancellationToken) is { } accepted)
                return Complete(accepted, LegalizationResult.Regenerated, "", "", "");
            cancellationToken.ThrowIfCancellationRequested();
            return Complete(template, LegalizationResult.Timeout, "RngSearch", "DeadlineExceeded", "The invocation budget expired inside an RNG search.");
        }
        catch (MissingMethodException)
        {
            return Complete(template, LegalizationResult.VersionMismatch, "Compatibility", "MissingCoreMethod", "A required Core method is unavailable.");
        }
        finally
        {
            ActiveSettings.Value = previousSettings;
        }
    }

    /// <summary>
    /// 同步包装异步超时调用（直接返回结果），保留兼容性。
    /// </summary>
    public static AsyncLegalizationResult AsyncGetLegalFromTemplateTimeout(this ITrainerInfo dest, PKM template, IBattleTemplate set) =>
        GetLegalFromTemplateTimeoutAsync(dest, template, set).ConfigureAwait(false).GetAwaiter().GetResult();

    /// <summary>
    /// 异步调用版本：在给定超时时间内运行 GetLegalFromTemplate，并在取消时返回 Timeout 状态。
    /// </summary>
    /// <param name="dest">目标训练家信息。</param>
    /// <param name="template">PKM 模板。</param>
    /// <param name="set">战斗模板。</param>
    /// <returns>包含生成结果与状态的异步结果。</returns>
    public static Task<AsyncLegalizationResult> GetLegalFromTemplateTimeoutAsync(this ITrainerInfo dest, PKM template, IBattleTemplate set) =>
        GetLegalFromTemplateTimeoutAsync(dest, template, set, CancellationToken.None);

    public static Task<AsyncLegalizationResult> GetLegalFromTemplateTimeoutAsync(this ITrainerInfo dest, PKM template, IBattleTemplate set, CancellationToken cancellationToken) =>
        RunWithCapturedSettingsAsync(() => dest.GetLegalFromTemplateTimeout(template, set, cancellationToken), cancellationToken);

    /// <summary>
    /// Async Related actions for global timer.
    /// </summary>

    /// <summary>
    /// 异步合法化结果记录，包含生成的 PKM 与最终状态。
    /// </summary>
    public sealed record AsyncLegalizationResult(PKM Created, LegalizationResult Status)
    {
        public LegalizationFailure? Failure { get; init; }
    }

    public sealed record LegalizationFailure(string Stage, string Code, string Message, long ElapsedMilliseconds);

    private static GameVersion[] GetPairedVersions(GameVersion version, IEnumerable<GameVersion> versionlist)
    {
        var group = version switch
        {
            GameVersion.RD or GameVersion.C => version,
            _ => GameUtil.GetMetLocationVersionGroup(version),
        };

        var res = versionlist.Where(v => group.Contains(v)).ToArray();
        return res.Length > 0 ? res : [version];
    }
    /// <summary>
    /// Generates a legal egg Pokémon based on the provided <see cref="ShowdownSet"/> and trainer information.
    /// </summary>
    /// <param name="dest">The destination trainer information to use for the generated egg.</param>
    /// <param name="set">The <see cref="ShowdownSet"/> containing the desired Pokémon details.</param>
    /// <param name="result">
    /// Output parameter that will contain the <see cref="LegalizationResult"/> indicating the outcome of the generation process.
    /// </param>
    /// <returns>
    /// A <see cref="PKM"/> instance representing the generated egg, or a template if generation failed.
    /// </returns>

    /// <summary>
    /// 基于提供的 ShowdownSet 与训练家信息生成一个合法的蛋（RegenTemplate 场景）。
    /// </summary>
    /// <param name="dest">用于生成的目标训练家信息。</param>
    /// <param name="set">RegenTemplate（包含 Extra 指定的蛋信息）。</param>
    /// <param name="result">输出参数，返回生成过程的法律化结果。</param>
    /// <returns>生成的蛋对应的 <see cref="PKM"/>，若失败返回模板或空白实体。</returns>
    public static PKM GenerateEgg(this ITrainerInfo dest, RegenTemplate set, out LegalizationResult result)
    {
        result = LegalizationResult.Failed;
        var requestedSet = set;
        bool optimizeConstrainedIVs = ShouldRelaxConstrainedEggIVs(dest.Context, requestedSet);
        int attempts = optimizeConstrainedIVs ? ConstrainedEggIVOptimizationAttempts : 1;
        set = GetEffectiveEggTemplate(set, dest.Context, dest.Generation);
        PKM? bestLegal = null;
        int bestLegalScore = int.MinValue;
        PKM? last = null;

        for (int attempt = 0; attempt < attempts; attempt++)
        {
            if (InvocationExpired())
            {
                result = LegalizationResult.Timeout;
                return bestLegal ?? last ?? EntityBlank.GetBlank(dest);
            }
            var candidate = GenerateEggSinglePass(dest, set, out var candidateResult);
            if (candidateResult == LegalizationResult.Timeout)
            {
                result = candidateResult;
                return candidate;
            }
            last = candidate;
            if (candidateResult != LegalizationResult.Regenerated)
                continue;

            if (!optimizeConstrainedIVs)
            {
                result = LegalizationResult.Regenerated;
                return FinalizeGeneratedEgg(candidate, dest);
            }

            int score = GetConstrainedIVScore(candidate, requestedSet);
            if (score > bestLegalScore)
            {
                bestLegal = candidate;
                bestLegalScore = score;
            }
        }
        if (bestLegal != null)
        {
            result = LegalizationResult.Regenerated;
            return FinalizeGeneratedEgg(bestLegal, dest);
        }
        return last ?? EntityBlank.GetBlank(dest);
    }

    private static PKM FinalizeGeneratedEgg(PKM egg, ITrainerInfo dest)
    {
        if (!egg.IsEgg || egg.Language != (int)LanguageID.None)
            return egg;

        egg.Language = dest.Language;
        SetEggNicknameTrash(egg);
        return egg;
    }

    private static PKM GenerateEggSinglePass(this ITrainerInfo dest, RegenTemplate set, out LegalizationResult result)
    {
        result = LegalizationResult.Failed;
        var template = EntityBlank.GetBlank(dest);
        template.ApplySetDetails(set);
        if (dest.Generation <= 2)
            template.EXP = 0; // no relearn moves in gen 1/2 so pass level 1 to generator
        var destVer = dest.GetSingleVersion();
        if (destVer <= 0 && dest is SaveFile s)
            destVer = s.Version;
        var gamelist = FilteredGameList(template, destVer, AllowBatchCommands, set);
        if (gamelist is [GameVersion.DP])
            gamelist = [GameVersion.D, GameVersion.P];
        if (gamelist is [GameVersion.RS])
            gamelist = [GameVersion.R, GameVersion.S];

        var regen = set.Regen;
        var encounters = GetAllEncounters(template, dest, template.Moves, includeFatefulVariants: false, gamelist);
        encounters = encounters.Where(IsGenerateEggCandidate);
        if (regen.EncounterFilters.Any())
            encounters = encounters.Where(enc => BatchEditingUtil.IsFilterMatch(regen.EncounterFilters, enc));
        encounters = encounters
            .OrderByDescending(enc => enc.Generation == dest.Generation)
            .ThenByDescending(enc => IsPreferredEggVersion(enc.Version, destVer));

        var peek = new PeekEnumerator<IEncounterable>(encounters);
        if (!peek.PeekIsNext())
            return template;

        var mutations = EncounterMutationUtil.GetSuggested(dest.Context, set.Level);
        var criteria = EncounterCriteria.GetCriteria(set, template.PersonalInfo, mutations);
        while (peek.MoveNext())
        {
            if (InvocationExpired())
            {
                result = LegalizationResult.Timeout;
                return template;
            }
            var enc = peek.Current;
            criteria = SetSpecialCriteria(criteria, enc, set);
            var tr = GetTrainer(regen, enc, set, dest);

            // Create the PKM from the template. Restricted event eggs must
            // solve shiny status by seed, not by rewriting their PID afterward.
            bool nativeFiniteEvent = dest.Generation == 3 && tr.Generation == 3 && !regen.SeedFilters.Any();
            bool tableEvent = nativeFiniteEvent && IsClassicFifthAnniversaryEgg(enc);
            bool restrictedEvent = nativeFiniteEvent && (IsClassicRestrictedEventEgg(enc) || tableEvent);
            var eventCriteria = criteria with { Shiny = set.Shiny
                ? (regen.Extra.ShinyType.IsShiny() ? regen.Extra.ShinyType : Shiny.Always)
                : Shiny.Never };
            var raw = tableEvent
                ? TryGenerateClassicFifthAnniversaryEgg(enc, tr, eventCriteria, out _)
                : restrictedEvent
                    ? TryGenerateClassicRestrictedEventEgg(enc, tr, eventCriteria, out _)
                    : enc.GetPokemonFromEncounter(tr, criteria, set);
            if (raw is null)
                continue;
            raw.IsEgg = true;
            raw.SetEggMoves(set, enc);
            raw.CurrentFriendship = (byte)EggStateLegality.GetMinimumEggHatchCycles(raw);

            // if egg wasn't originally obtained by OT => Link Trade, else => None
            if (raw.Format >= 4)
            {
                var sav = raw is PB8 ? tr : dest;
                bool isTraded = sav.OT != raw.OriginalTrainerName || sav.TID16 != raw.TID16 || sav.SID16 != raw.SID16;
                var loc = isTraded
                    ? Locations.TradedEggLocation(sav.Generation, sav.Version)
                    : LocationEdits.GetNoneLocation(raw);
                raw.MetLocation = loc;
                if (raw is PB8 && raw.MetLocation == Locations.Default8bNone)
                    raw.MetDate = null;
            }
            else if (raw is PK3)
            {
                raw.Language = (int)LanguageID.Japanese; // Gen 3 eggs require Japanese for legality
            }
            else if (raw.Language == (int)LanguageID.None)
            {
                raw.Language = tr.Language != (int)LanguageID.None ? tr.Language : dest.Language;
            }
            raw.IsNicknamed = EggStateLegality.IsNicknameFlagSet(raw);
            SetEggNicknameTrash(raw);

            // Wipe egg memories
            if (raw.Format >= 6)
                raw.ClearMemories();

            if (raw is PK9 pk9) // Eggs in S/V have a Version value of 0 until hatched.
            {
                pk9.Version = 0;
                if (pk9.IsTradedEgg)
                    SetTradedEggHandlerTrash(pk9, dest);
            }

            raw.SetSuggestedBall(enc, SetMatchingBalls, ForceSpecifiedBall, set.Regen.Extra.Ball);
            var pidiv = MethodFinder.Analyze(raw);
            if (!restrictedEvent)
                raw.SetShinyBoolean(set.Shiny, enc, set.Regen.Extra.ShinyType, pidiv.Type, criteria);

            var st = set.Regen.Extra.ShinyType;
            if (!restrictedEvent && raw.IsShiny && st is Shiny.AlwaysSquare or Shiny.AlwaysStar)
            {
                var xor = raw.ShinyXor;
                if (st == Shiny.AlwaysSquare && xor != 0)
                    raw.PID = SimpleEdits.GetShinyPID(raw.TID16, raw.SID16, raw.PID, 0);
                else if (st == Shiny.AlwaysStar && xor == 0)
                    raw.PID = SimpleEdits.GetShinyPID(raw.TID16, raw.SID16, raw.PID, 1);
            }

            if (new LegalityAnalysis(raw).Valid)
            {
                result = LegalizationResult.Regenerated;
                return raw;
            }
        }

        return template;
    }

    private static bool IsGenerateEggCandidate(IEncounterable enc)
    {
        if (!enc.IsEgg)
            return false;

        // Manaphy eggs are Ranger event transfers, not breedable egg targets.
        return enc.Species != (ushort)Species.Manaphy;
    }

    private static bool IsPreferredEggVersion(GameVersion encounterVersion, GameVersion destinationVersion) =>
        destinationVersion > 0 &&
        (encounterVersion == destinationVersion ||
         encounterVersion.Contains(destinationVersion) ||
         destinationVersion.Contains(encounterVersion));

    private static void SetEggNicknameTrash(PKM pk)
    {
        var language = pk.Language == (int)LanguageID.None ? (int)LanguageID.English : pk.Language;
        var eggName = SpeciesName.GetEggName(language, pk.Format);
        if (pk.Context is EntityContext.Gen8b)
        {
            pk.NicknameTrash.Clear();
            pk.Nickname = eggName;
            return;
        }

        if (pk.Format >= 8)
        {
            var speciesName = SpeciesName.GetSpeciesNameGeneration(pk.Species, language, pk.Format);
            pk.SetString(pk.NicknameTrash, speciesName, pk.MaxStringLengthNickname, StringConverterOption.ClearZero);
        }
        pk.Nickname = eggName;
    }

    private static void SetTradedEggHandlerTrash(PK9 pk, ITrainerInfo handler)
    {
        pk.HandlingTrainerName = handler.OT;
        pk.HandlingTrainerGender = handler.Gender;
        pk.HandlingTrainerLanguage = (byte)handler.Language;
    }
}
