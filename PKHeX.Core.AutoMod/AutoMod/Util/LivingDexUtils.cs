namespace PKHeX.Core.AutoMod;

/// <summary>
/// Identifies one requested Living Dex entry.
/// </summary>
public readonly record struct LivingDexTarget(ushort Species, byte Form, uint FormArgument);

public enum LivingDexFailureReason
{
    None,
    NoEncounter,
    LegalizationFailed,
    ShinyRequirementFailed,
    FormMismatch,
    LegalityAnalysisInvalid,
    RequestedBuildRejected,
    GlobalLegalitySettingsRejected,
    TransferSourceNotUsed,
    FallbackRejected,
}

public sealed record LivingDexGenerationAttempt(
    GameVersion SourceVersion,
    string EncounterType,
    string Stage,
    bool Succeeded,
    LivingDexFailureReason FailureReason,
    string LegalityReport);

public sealed record LivingDexTargetResult(
    LivingDexTarget Target,
    bool Succeeded,
    LivingDexFailureReason FailureReason,
    LivingDexGenerationAttempt[] Attempts,
    string FinalLegalityReport)
{
    public double ElapsedMilliseconds { get; init; }
    public bool? ActualShiny { get; init; }
    public bool ShinyLockPolicyApplied { get; init; }
    public LivingDexUnownSearch UnownSearch { get; init; }
    public LivingDexEggSearch EggSearch { get; init; }
}

/// <summary>Per-target RNG search counters; no shared mutable state.</summary>
public readonly record struct LivingDexUnownSearch(int ReverseSlots, int CandidatePids, int RandomFallbackCalls, bool AcceptedReverse);

/// <summary>Raw classic shiny egg candidate calls for a single target; not final output provenance.</summary>
public readonly record struct LivingDexEggSearch(int Attempts, int Hits, int CandidatePids, int FallbackCalls);

public sealed record LivingDexConfigurationDiagnostic
{
    public required GameVersion SaveVersion { get; init; }
    public required EntityContext Context { get; init; }
    public required byte Generation { get; init; }
    public required LivingDexConfig LivingDex { get; init; }
    public required GameVersionPriorityType GameVersionPriority { get; init; }
    public required GameVersion[] PriorityOrder { get; init; }
    public required bool UseTrainerData { get; init; }
    public required bool SetAllLegalRibbons { get; init; }
    public required bool SetBattleVersion { get; init; }
    public required bool SetMatchingBalls { get; init; }
    public required bool ForceSpecifiedBall { get; init; }
    public required EncounterTypeGroup[] EncounterPriority { get; init; }
    public required string TrainerOT { get; init; }
    public required ushort TrainerTID16 { get; init; }
    public required ushort TrainerSID16 { get; init; }
    /// <summary>
    /// Language written to generated Living Dex entries.
    /// 生成的活图鉴个体实际写入的语言。
    /// </summary>
    public int TrainerLanguage { get; init; }
    /// <summary>
    /// Configured fallback trainer values, kept separate from the actual selected
    /// trainer so diagnostics can expose database-sample precedence.
    /// 配置中的默认训练家数据，与实际选中的训练家分开记录，便于诊断训练家样本优先级。
    /// </summary>
    public string ConfiguredTrainerOT { get; init; } = string.Empty;
    public ushort ConfiguredTrainerTID16 { get; init; }
    public ushort ConfiguredTrainerSID16 { get; init; }
}

/// <summary>
/// Summarizes a streamed Living Dex generation run.
/// </summary>
public sealed record LivingDexGenerationSummary(
    int Generated,
    int ProcessedTargets,
    LivingDexTarget[] FailedTargets,
    bool Cancelled)
{
    public LivingDexConfigurationDiagnostic? Configuration { get; init; }
    public LivingDexTargetResult[] TargetResults { get; init; } = [];
}

/// <summary>
/// Controls how Living Dex minimum-level generation resolves conflicts with requested moves.
/// 控制 Living Dex 最低等级生成遇到请求招式冲突时的优先级。
/// </summary>
public enum LivingDexMinimumLevelPriority
{
    /// <summary>
    /// Try to preserve requested/recommended moves first, raising the level only as needed.
    /// 优先保留请求/推荐招式，必要时提高等级。
    /// </summary>
    PreferMoves,

    /// <summary>
    /// Try lower levels first, allowing move fallback before raising the level.
    /// 优先更低等级，必要时先放宽招式再提高等级。
    /// </summary>
    PreferMinimumLevel,
}

/// <summary>
/// 表示用于构建/导出 Living Dex 的配置选项的不可变值类型。
/// 使用位值构造器快速从单字节标志初始化常见选项（包含形态、设置闪光、设置觉醒/阿尔法等）。
/// </summary>
public readonly record struct LivingDexConfig
{
    public LivingDexConfig()
    {
        UseRecommendedBattleNature = true;
        UseRecommendedBattleIVs = true;
        UseRecommendedBattleEVs = true;
        UseRecommendedBattleMoves = true;
        LivingDexMinimumLevelPriority = LivingDexMinimumLevelPriority.PreferMoves;
    }

    /// <summary>
    /// 指示是否包含宝可梦的形态（forms）在内。
    /// 值通过位标志初始化或通过对象初始化器设置。
    /// </summary>
    public bool IncludeForms { get; init; }
    
    /// <summary>
    /// 指示是否将宝可梦设置为闪光（Shiny）。
    /// 值通过位标志初始化或通过对象初始化器设置。
    /// </summary>
    public bool? SetShiny { get; init; }
    
    /// <summary>
    /// 指示是否将宝可梦设置为觉醒/阿尔法（Alpha）。
    /// 值通过位标志初始化或通过对象初始化器设置。
    /// </summary>
    public bool SetAlpha { get; init; }

    /// <summary>
    /// Indicates whether Living Dex generation should request a recommended battle build.
    /// 指示 Living Dex 生成时是否请求推荐对战构筑。
    /// </summary>
    public bool UseRecommendedBattleBuild { get; init; }

    /// <summary>
    /// Indicates whether recommended Living Dex battle builds should request a nature.
    /// 指示推荐构筑是否请求性格。
    /// </summary>
    public bool UseRecommendedBattleNature { get; init; } = true;

    /// <summary>
    /// Indicates whether recommended Living Dex battle builds should request IVs.
    /// 指示推荐构筑是否请求个体值。
    /// </summary>
    public bool UseRecommendedBattleIVs { get; init; } = true;

    /// <summary>
    /// Indicates whether recommended Living Dex battle builds should request EVs.
    /// 指示推荐构筑是否请求努力值。
    /// </summary>
    public bool UseRecommendedBattleEVs { get; init; } = true;

    /// <summary>
    /// Indicates whether recommended Living Dex battle builds should request moves.
    /// 指示推荐构筑是否请求招式。
    /// </summary>
    public bool UseRecommendedBattleMoves { get; init; } = true;

    /// <summary>
    /// Indicates whether regular Living Dex generation should search for the lowest legal level.
    /// 指示普通 Living Dex 生成是否搜索最低合法等级。
    /// </summary>
    public bool UseLivingDexMinimumLevel { get; init; }

    /// <summary>
    /// Controls whether move preservation or lower level wins when both cannot be satisfied.
    /// 控制请求招式与更低等级不能同时满足时的优先级。
    /// </summary>
    public LivingDexMinimumLevelPriority LivingDexMinimumLevelPriority { get; init; } = LivingDexMinimumLevelPriority.PreferMoves;

    /// <summary>
    /// Optional custom Showdown sets used to override recommended Living Dex builds by species/form.
    /// 可选自定义 Showdown 构筑，按物种/形态覆盖 Living Dex 推荐构筑。
    /// </summary>
    public string? CustomShowdownSets { get; init; }

    /// <summary>
    /// Optional target game version for regular Living Dex generation.
    /// 普通 Living Dex 生成的可选目标游戏版本；Any 表示沿用存档版本和全局优先级。
    /// </summary>
    public GameVersion LivingDexTargetVersion { get; init; } = GameVersion.Any;

    /// <summary>
    /// Optional origin generation preference for regular Living Dex generation.
    /// 普通 Living Dex 生成的可选来源世代偏好；0 表示自动。
    /// </summary>
    public byte LivingDexTargetGeneration { get; init; }

    /// <summary>
    /// 使用单字节位掩码构造一个 <see cref="LivingDexConfig"/> 实例。
    /// </summary>
    /// <param name="bitValue">
    /// 用于表示配置的位值：
    /// - bit 0 (0x1)：IncludeForms
    /// - bit 1 (0x2)：SetShiny
    /// - bit 2 (0x4)：SetAlpha
    /// 通过对各位掩码进行位与运算来初始化相应的布尔属性。
    /// </param>
    public LivingDexConfig(byte bitValue)
    {
        IncludeForms = (bitValue & 1) != 0;
        SetShiny = (bitValue & 2) != 0;
        SetAlpha = (bitValue & 4) != 0;
        UseRecommendedBattleNature = true;
        UseRecommendedBattleIVs = true;
        UseRecommendedBattleEVs = true;
        UseRecommendedBattleMoves = true;
        LivingDexMinimumLevelPriority = LivingDexMinimumLevelPriority.PreferMoves;
    }

    /// <summary>
    /// 指定用于传输/目标的游戏版本。
    /// 可通过对象初始化器设置以指示目标版本上下文。
    /// </summary>
    public GameVersion TransferVersion { get; init; }

    /// <summary>
    /// 指示是否启用多进程 Worker 化的 Living Dex 生成路径。
    /// 启用后将按物种范围分片并调用外部 worker 进程；失败会自动回退到单进程。
    /// </summary>
    public bool UseMultiProcessWorker { get; init; }

    /// <summary>
    /// Worker 进程数量。小于等于 0 时将使用环境默认（CPU 核心数与物种数量共同约束）。
    /// </summary>
    public int WorkerCount { get; init; }

    /// <summary>
    /// Worker 可执行文件路径。
    /// 为空时将尝试自动探测（与当前进程同目录 / ALM 根目录下常见输出目录）。
    /// </summary>
    public string? WorkerExecutablePath { get; init; }

    /// <summary>
    /// 返回当前配置的可读字符串表示，便于调试与日志记录。
    /// 包含 TransferVersion、IncludeForms、SetShiny 与 SetAlpha 的值。
    /// </summary>
    /// <returns>描述当前配置各字段的换行分隔字符串。</returns>
    public override string ToString()
    {
        return $"TransferVersion: {TransferVersion}\nLivingDexTargetVersion: {LivingDexTargetVersion}\nLivingDexTargetGeneration: {LivingDexTargetGeneration}\nIncludeForms: {IncludeForms}\nSetShiny: {SetShiny}\nSetAlpha: {SetAlpha}\nUseRecommendedBattleBuild: {UseRecommendedBattleBuild}\nUseRecommendedBattleNature: {UseRecommendedBattleNature}\nUseRecommendedBattleIVs: {UseRecommendedBattleIVs}\nUseRecommendedBattleEVs: {UseRecommendedBattleEVs}\nUseRecommendedBattleMoves: {UseRecommendedBattleMoves}\nUseLivingDexMinimumLevel: {UseLivingDexMinimumLevel}\nLivingDexMinimumLevelPriority: {LivingDexMinimumLevelPriority}\nCustomShowdownSets: {(string.IsNullOrWhiteSpace(CustomShowdownSets) ? 0 : CustomShowdownSets.Length)} chars\nUseMultiProcessWorker: {UseMultiProcessWorker}\nWorkerCount: {WorkerCount}\nWorkerExecutablePath: {WorkerExecutablePath}\n";
    }
}
