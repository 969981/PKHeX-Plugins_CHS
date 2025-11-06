namespace PKHeX.Core.AutoMod;

/// <summary>
/// Result codes for legalization and import operations.
/// 表示合法化与导入操作的结果代码（错误码枚举）。
/// 通常用于指示操作是否成功或失败及失败原因的类别。
/// </summary>
public enum AutoModErrorCode
{
    /// <summary>
    /// 无错误，操作成功。
    /// </summary>
    None,
    /// <summary>
    /// 无法执行单项导入（例如所选行/条目不构成单个可导入项）。
    /// </summary>
    NoSingleImport,

    /// <summary>
    /// Don't use this!
    /// 不要使用该成员！静默错误码，占位用，及早返回空消息以避免显示错误文本。
    /// </summary>
    CODE_SILENT,

    /// <summary>
    /// 盒子中没有足够的空间来放置导入的宝可梦。
    /// </summary>
    NotEnoughSpace,
    /// <summary>
    /// 检测到无效的行（例如格式错误或无法解析的输入行）。
    /// </summary>
    InvalidLines,
    /// <summary>
    /// 版本不匹配（例如导入的数据与目标存档/游戏版本不兼容）。
    /// </summary>
    VersionMismatch,
}

/// <summary>
/// 为 <see cref="AutoModErrorCode"/> 提供扩展方法，用于将错误码映射到可显示的消息文本。
/// </summary>
public static class AutoModErrorCodeExtensions
{
    /// <summary>
    /// 获取与指定错误码对应的显示消息文本。
    /// 对于某些应静默处理的错误码（小于或等于 <see cref="AutoModErrorCode.CODE_SILENT"/>）
    /// 将返回空字符串以避免在 UI 中显示消息。
    /// </summary>
    /// <param name="code">要获取消息的错误码。</param>
    /// <returns>返回对应的消息字符串；如果应静默处理或未定义消息则返回空字符串。</returns>
    public static string GetMessage(this AutoModErrorCode code) => code switch
    {
        <= AutoModErrorCode.CODE_SILENT => string.Empty,
        // AutoModErrorCode.NotEnoughSpace => "Not enough space in the box.",
        // AutoModErrorCode.InvalidLines => "Invalid lines detected.",
        AutoModErrorCode.NotEnoughSpace => "盒子中没有足够的空间。",
        AutoModErrorCode.InvalidLines => "检测到无效的行。",
        _ => string.Empty,
    };
}
