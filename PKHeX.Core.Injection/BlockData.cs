namespace PKHeX.Core.Injection;

/// <summary>
/// Represents metadata for an SCBlock, used to describe the injection/save block identification and memory mapping information.
/// Contains internal name, display name, SCBlock key for identification, optional pointer, memory offset, and data type code.
/// 表示一个 SCBlock 的元数据，用于描述注入/保存块的标识与内存映射信息。
/// 包含内部名称、显示名称、用于识别的 SCBlock key、可选指针、内存偏移与数据类型代码等信息。
/// </summary>
public record BlockData
{
    /// <summary>
    /// Internal name (usually for code/key lookup), defaults to empty string.
    /// 内部名称（通常用于代码/键值查找），默认为空字符串。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Display name (for UI or readable label to distinguish blocks), defaults to empty string.
    /// 显示名称（用于 UI 或区分不同块的可读标签），默认为空字符串。
    /// </summary>
    public string Display { get; set; } = string.Empty;

    /// <summary>
    /// The SCBlock key value (used for matching blocks in save/memory), typically from the reversed key value.
    /// SCBlock 的键值（用于与保存/内存中的块进行匹配），通常来自逆向出的 key 值。
    /// </summary>
    public uint SCBKey { get; set; }

    /// <summary>
    /// Optional pointer or path description (e.g., field name in save structure or pointer info), typically as a string, defaults to empty string.
    /// 可选的指针或路径描述（例如保存结构中的字段名或指向信息），一般为字符串形式，默认为空字符串。
    /// </summary>
    public string Pointer { get; set; } = string.Empty;

    /// <summary>
    /// Absolute offset address in memory (in bytes), used to locate the block data during injection/read/write.
    /// Uses <see cref="ulong"/> for compatibility with different platforms/address widths.
    /// 内存中的绝对偏移地址（以字节为单位），用于在注入/读写时定位该块的数据。
    /// 使用 <see cref="ulong"/> 以兼容不同平台/地址宽度。
    /// </summary>
    public ulong Offset { get; set; }

    public RWMethod Method { get; set; } = RWMethod.Heap;

    /// <summary>
    /// SCBlock type code (enum value), indicating the data classification or handling method of the block (e.g., None, Array, Struct).
    /// SCBlock 的类型代码（枚举值），用于指示该块的数据分类或处理方式（例如 None、Array、Struct 等）。
    /// </summary>
    public SCTypeCode Type { get; set; } = SCTypeCode.None;
    public bool IsSecured { get; set; } = false;
}