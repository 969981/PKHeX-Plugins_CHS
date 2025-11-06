namespace PKHeX.Core.AutoMod;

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
    /// 返回当前配置的可读字符串表示，便于调试与日志记录。
    /// 包含 TransferVersion、IncludeForms、SetShiny 与 SetAlpha 的值。
    /// </summary>
    /// <returns>描述当前配置各字段的换行分隔字符串。</returns>
    public override string ToString()
    {
        return $"TransferVersion: {TransferVersion}\nIncludeForms: {IncludeForms}\nSetShiny: {SetShiny}\nSetAlpha: {SetAlpha}\n";
    }
}
