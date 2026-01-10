namespace PKHeX.Core.Injection;

/// <summary>
/// Provides auxiliary extension methods related to LiveHeX custom blocks.
/// 提供与 LiveHeX 自定义块相关的辅助扩展方法。
/// </summary>
public static class LiveHeXBlocks
{
    /// <summary>
    /// Checks if the specified block name requires special handling (e.g., requires opening a specific form/UI).
    /// 检查指定的块名称是否为需要特殊处理的块（例如需要打开特定表单/界面）。
    /// </summary>
    /// <param name="block">The block name to check (target string of the extension method). / 要检查的块名称（扩展方法的目标字符串）。</param>
    /// <param name="psb">The current <see cref="PokeSysBotMini"/> instance used for injection/communication, containing injector info. / 当前用于注入/通信的 <see cref="PokeSysBotMini"/> 实例，包含注入器信息。</param>
    /// <param name="value">If returns <c>true</c>, this output parameter contains the string value corresponding to the special block (e.g., form identifier to open); otherwise <c>null</c>. / 如果返回 <c>true</c>，该输出参数包含与该特殊块对应的字符串值（例如要打开的表单标识）；否则为 <c>null</c>。</param>
    /// <returns>
    /// Returns <c>true</c> if the block name exists in the injector's <see cref="InjectionBase.SpecialBlocks"/> mapping, indicating special handling is needed; otherwise <c>false</c>.
    /// 若该块名称存在于注入器的 <see cref="InjectionBase.SpecialBlocks"/> 映射中则返回 <c>true</c>，表示需要特殊处理；否则返回 <c>false</c>。
    /// </returns>
    /// <remarks>
    /// 这是一个针对 <c>string</c> 的扩展方法，便于调用方直接使用块名称进行检查：
    /// <code>
    /// if (blockName.IsSpecialBlock(psb, out var form)) { ... }
    /// </code>
    /// </remarks>
    public static bool IsSpecialBlock(this string block, PokeSysBotMini psb, out string? value)
    {
        return psb.Injector.SpecialBlocks.TryGetValue(block, out value);
    }
}
