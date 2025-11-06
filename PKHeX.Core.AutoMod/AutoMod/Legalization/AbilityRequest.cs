namespace PKHeX.Core.AutoMod;

public enum AbilityRequest
{
    /// <summary>
    /// Any ability is fine.
    /// 接受任意能力（不做限制）。
    /// </summary>
    Any,

    /// <summary>
    /// Ability that matches ability number 1.
    /// 要求能力为编号 1 的能力（通常表示第一个可用的常规能力）。
    /// </summary>
    First,

    /// <summary>
    /// Ability that matches ability number 2.
    /// 要求能力为编号 2 的能力（通常表示第二个可用的常规能力）。
    /// </summary>
    Second,

    /// <summary>
    /// Any ability that is not a hidden ability.
    /// 要求任意非隐藏能力（排除隐藏能力）。
    /// </summary>
    NotHidden,

    /// <summary>
    /// Requested ability may be possibly hidden (Hidden ability matches one of the requested ability).
    /// 允许可能为隐藏能力的请求（请求的能力可能是隐藏能力之一，但不一定）。
    /// </summary>
    PossiblyHidden,

    /// <summary>
    /// Requested ability is hidden.
    /// 要求能力为隐藏能力（必须为隐藏能力）。
    /// </summary>
    Hidden,
}
