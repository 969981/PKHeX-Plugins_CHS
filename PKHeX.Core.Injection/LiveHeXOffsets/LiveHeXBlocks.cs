namespace PKHeX.Core.Injection;

/// <summary>
/// 提供与 LiveHeX 自定义块相关的辅助扩展方法。
/// </summary>
public static class LiveHeXBlocks
{
    /// <summary>
    /// Check if a special form needs to be open to handle the block
    /// </summary>
    /// <param name="block"></param>
    /// <param name="psb"></param>
    /// <param name="value">string value of the form to open</param>
    /// <returns>Boolean indicating if a special form needs to be opened</returns>
    
    /// <summary>
    /// 检查指定的块名称是否为需要特殊处理的块（例如需要打开特定表单/界面）。
    /// </summary>
    /// <param name="block">要检查的块名称（扩展方法的目标字符串）。</param>
    /// <param name="psb">当前用于注入/通信的 <see cref="PokeSysBotMini"/> 实例，包含注入器信息。</param>
    /// <param name="value">如果返回 <c>true</c>，该输出参数包含与该特殊块对应的字符串值（例如要打开的表单标识）；否则为 <c>null</c>。</param>
    /// <returns>
    /// 若该块名称存在于注入器的 <see cref="InjectionBase.SpecialBlocks"/> 映射中则返回 <c>true</c>，
    /// 表示需要特殊处理；否则返回 <c>false</c>。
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
