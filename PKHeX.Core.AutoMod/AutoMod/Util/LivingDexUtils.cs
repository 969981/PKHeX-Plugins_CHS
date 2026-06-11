namespace PKHeX.Core.AutoMod;

/// <summary>
/// Identifies one requested Living Dex entry.
/// </summary>
public readonly record struct LivingDexTarget(ushort Species, byte Form, uint FormArgument);

/// <summary>
/// Summarizes a streamed Living Dex generation run.
/// </summary>
public sealed record LivingDexGenerationSummary(
    int Generated,
    int ProcessedTargets,
    LivingDexTarget[] FailedTargets,
    bool Cancelled);

/// <summary>
/// 表示用于构建/导出 Living Dex 的配置选项的不可变值类型。
/// 使用位值构造器快速从单字节标志初始化常见选项（包含形态、设置闪光、设置觉醒/阿尔法等）。
/// </summary>
public readonly record struct LivingDexConfig
{
    /// <summary>
    /// 指示是否包含宝可梦的形态（forms）在内。
    /// 值通过位标志初始化或通过对象初始化器设置。
    /// </summary>
    public bool IncludeForms { get; init; }
    
    /// <summary>
    /// 指示是否将宝可梦设置为闪光（Shiny）。
    /// 值通过位标志初始化或通过对象初始化器设置。
    /// </summary>
    public bool SetShiny { get; init; }
    
    /// <summary>
    /// 指示是否将宝可梦设置为觉醒/阿尔法（Alpha）。
    /// 值通过位标志初始化或通过对象初始化器设置。
    /// </summary>
    public bool SetAlpha { get; init; }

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
        return $"TransferVersion: {TransferVersion}\nIncludeForms: {IncludeForms}\nSetShiny: {SetShiny}\nSetAlpha: {SetAlpha}\nUseMultiProcessWorker: {UseMultiProcessWorker}\nWorkerCount: {WorkerCount}\nWorkerExecutablePath: {WorkerExecutablePath}\n";
    }
}
