namespace PKHeX.Core.AutoMod;

/// <summary>
/// Controls how requested natures should be matched during generation.
/// 控制生成时如何匹配请求性格。
/// </summary>
public enum RequestedNatureMatchPolicy
{
    /// <summary>
    /// Ignore requested nature entirely.
    /// 完全忽略请求性格。
    /// </summary>
    Ignore = 0,

    /// <summary>
    /// Only keep native nature matches. No mint-adjusted fallback.
    /// 仅保留原生性格匹配，不使用薄荷性格兜底。
    /// </summary>
    NativeOnly = 1,

    /// <summary>
    /// Allow mint-adjusted stat nature when the target format supports it.
    /// 当目标格式支持时，允许使用薄荷后的能力性格。
    /// </summary>
    AllowMintAdjusted = 2,
}
