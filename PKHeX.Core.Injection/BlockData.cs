namespace PKHeX.Core.Injection;

/// <summary>
/// 表示一个 SCBlock 的元数据，用于描述注入/保存块的标识与内存映射信息。
/// 包含内部名称、显示名称、用于识别的 SCBlock key、可选指针、内存偏移与数据类型代码等信息。
/// </summary>
public record BlockData
{
    /// <summary>
    /// 内部名称（通常用于代码/键值查找），默认为空字符串。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 显示名称（用于 UI 或区分不同块的可读标签），默认为空字符串。
    /// </summary>
    public string Display { get; set; } = string.Empty;

    /// <summary>
    /// SCBlock 的键值（用于与保存/内存中的块进行匹配），通常来自逆向出的 key 值。
    /// </summary>
    public uint SCBKey { get; set; }

    /// <summary>
    /// 可选的指针或路径描述（例如保存结构中的字段名或指向信息），一般为字符串形式，默认为空字符串。
    /// </summary>
    public string Pointer { get; set; } = string.Empty;

    /// <summary>
    /// 内存中的绝对偏移地址（以字节为单位），用于在注入/读写时定位该块的数据。
    /// 使用 <see cref="ulong"/> 以兼容不同平台/地址宽度。
    /// </summary>
    public ulong Offset { get; set; }

    public RWMethod Method { get; set; } = RWMethod.Heap;
    
    /// <summary>
    /// SCBlock 的类型代码（枚举值），用于指示该块的数据分类或处理方式（例如 None、Array、Struct 等）。
    /// </summary>
    public SCTypeCode Type { get; set; } = SCTypeCode.None;
}