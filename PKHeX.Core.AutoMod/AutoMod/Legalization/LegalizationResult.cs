namespace PKHeX.Core.AutoMod;

/// <summary>
/// Indication for how a <see cref="PKM"/> is/was legalized.
/// 指示一个 <see cref="PKM"/> 如何或以何种结果被合法化（legalized）。
/// 用于在合法化流程中传递结果状态以便上层逻辑处理。
/// </summary>
public enum LegalizationResult
{
    /// <summary>
    /// Successfully regenerated from <see cref="IEncounterTemplate"/> data.
    /// 基于 <see cref="IEncounterTemplate"/> 数据成功重新生成（Regenerated）。
    /// 表示该 PKM 已被成功合法化并重建为合法状态。 
    /// </summary>
    Regenerated,

    /// <summary>
    /// Failed to generate.
    /// 生成失败（Failed）。
    /// 表示合法化过程未能生成合法的 PKM。
    /// </summary>
    Failed,

    /// <summary>
    /// Timed out while generating
    /// 生成过程中超时（Timeout）。
    /// 表示合法化操作由于超时而未完成。
    /// </summary>
    Timeout,

    /// <summary>
    /// Version mismatch with base PKHeX
    /// 与基础 PKHeX 版本不匹配（VersionMismatch）。
    /// 表示当前环境或工具版本与合法化所需的版本不兼容，导致无法合法化。
    /// </summary>
    VersionMismatch,
}
