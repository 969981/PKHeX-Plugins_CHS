using System;

namespace PKHeX.Core.Injection;

/// <summary>
/// Represents a custom memory block interface that can be handled by the LiveHeX injection system.
/// Types implementing this interface are responsible for writing raw byte data to the target backend (e.g., PokeSysBotMini).
/// 表示可由 LiveHeX 注入系统处理的自定义内存块接口。
/// 实现此接口的类型负责将原始字节数据写入到目标后端（例如 PokeSysBotMini）。
/// </summary>
/// <remarks>
/// 注：接口中曾包含可选的静态 Getter 方法（已以注释形式保留）以从后端读取数据，
/// 但当前仅定义实例 Setter 用于写入操作。
/// </remarks>
public interface ICustomBlock
{
    /// <summary>
    /// (Optional) Reads the byte content of this custom block from the backend and returns it.
    /// （可选）从后端读取该自定义块的字节内容并返回。
    /// </summary>
    /// <param name="psb">Target backend instance (e.g., PokeSysBotMini). / 目标后端实例（例如 PokeSysBotMini）。</param>
    /// <returns>Returns the byte array of the block or null if unavailable. / 返回块的字节数组或 null（如果不可用）。</returns>
    // static byte[]? Getter(PokeSysBotMini psb);

    /// <summary>
    /// Writes the given byte data to the specified backend instance, performing the injection/setting operation.
    /// 将给定的字节数据写入到指定的后端实例中，执行注入/设置操作。
    /// </summary>
    /// <param name="psb">Target backend instance used to perform the write operation. / 目标后端实例，用于执行写入操作。</param>
    /// <param name="data">ReadOnly byte span representing the data to write. / 表示要写入的数据的只读字节切片。</param>
    void Setter(PokeSysBotMini psb, ReadOnlySpan<byte> data);
}
