namespace PKHeX.Core.Injection;

/// <summary>
/// 表示 LiveHeX 注入/验证过程中的校验类型。
/// 用于指示在连接或注入时需要执行或已执行的特定验证步骤。
/// </summary>
public enum LiveHeXValidation
{
    /// <summary>
    /// 不执行任何校验。
    /// </summary>
    None = 0,

    /// <summary>
    /// 验证 Botbase（通信后端/桥接工具）是否可用或匹配。
    /// </summary>
    Botbase = 1,

    /// <summary>
    /// 验证目标存档是否为空白存档（Blank SAV），通常用于检测是否需要初始化存档。
    /// </summary>
    BlankSAV = 2,

    /// <summary>
    /// 验证游戏版本是否与预期版本匹配，以避免版本不兼容导致的问题。
    /// </summary>
    GameVersion = 3,

    /// <summary>
    /// 验证或调整 RAM 偏移（RAM shift），确保读取/写入内存时使用正确的偏移地址。
    /// </summary>
    RAMShift = 4,
}
