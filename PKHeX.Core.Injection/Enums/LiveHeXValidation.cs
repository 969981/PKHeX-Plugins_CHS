namespace PKHeX.Core.Injection;

/// <summary>
/// Represents the validation type during the LiveHeX injection/verification process.
/// Used to indicate specific validation steps required or performed during connection or injection.
/// 表示 LiveHeX 注入/验证过程中的校验类型。
/// 用于指示在连接或注入时需要执行或已执行的特定验证步骤。
/// </summary>
public enum LiveHeXValidation
{
    /// <summary>
    /// No validation is performed.
    /// 不执行任何校验。
    /// </summary>
    None = 0,

    /// <summary>
    /// Validates if the Botbase (communication backend/bridge tool) is available or matching.
    /// 验证 Botbase（通信后端/桥接工具）是否可用或匹配。
    /// </summary>
    Botbase = 1,

    /// <summary>
    /// Validates if the target save is a Blank SAV, typically used to detect if save initialization is required.
    /// 验证目标存档是否为空白存档（Blank SAV），通常用于检测是否需要初始化存档。
    /// </summary>
    BlankSAV = 2,

    /// <summary>
    /// Validates if the game version matches the expected version to avoid issues caused by version incompatibility.
    /// 验证游戏版本是否与预期版本匹配，以避免版本不兼容导致的问题。
    /// </summary>
    GameVersion = 3,

    /// <summary>
    /// Validates or adjusts the RAM shift to ensure the correct offset address is used when reading/writing memory.
    /// 验证或调整 RAM 偏移（RAM shift），确保读取/写入内存时使用正确的偏移地址。
    /// </summary>
    RAMShift = 4,
}
