using System;
using System.Collections.Generic;

namespace PKHeX.Core.Injection;

/// <summary>
/// Array reusable logic
/// Collection of reusable logic for arrays and slicing.
/// Provides lightweight helper methods (extension methods and static utilities).
/// 数组与分片复用工具方法集合。
/// 提供轻量的数组操作辅助方法（扩展方法与静态工具）。
/// </summary>
public static class ArrayUtil
{
    /// <summary>
    /// Checks if a read-only span contains the specified enum value.
    /// 判断只读切片中是否包含指定的枚举值。
    /// </summary>
    /// <typeparam name="T">Enum type. / 枚举类型。</typeparam>
    /// <param name="arr">The read-only span to check. / 要检查的只读切片。</param>
    /// <param name="value">The enum value to search for. / 要查找的枚举值。</param>
    /// <returns>Returns <c>true</c> if an element equal to <paramref name="value"/> exists in the span; otherwise, <c>false</c>. / 若切片中存在与 <paramref name="value"/> 相等的元素则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
    /// <remarks>
    /// This method only applies to enum types (constrained by <c>where T : Enum</c>).
    /// Uses item-wise comparison (<c>Equals</c>) and is suitable for checking small numbers of elements.
    /// 该方法仅适用于枚举类型（受约束 <c>where T : Enum</c>）。
    /// 使用逐项比较（<c>Equals</c>），适用于小数量的元素检查。
    /// </remarks>
    public static bool Contains<T>(this ReadOnlySpan<T> arr, T value) where T : Enum
    {
        foreach (var v in arr)
        {
            if (v.Equals(value))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Concatenates multiple one-dimensional arrays into a single array.
    /// 将多个一维数组连接成一个数组。
    /// </summary>
    /// <typeparam name="T">Array element type. / 数组元素类型。</typeparam>
    /// <param name="arr">List of arrays to merge (variable parameters). / 要合并的数组列表（可变参数）。</param>
    /// <returns>A new array merged in the order provided. / 按传入顺序合并后的新数组。</returns>
    /// <remarks>
    /// The resulting array length is the sum of the lengths of all input arrays. Returns an empty array if no input provided.
    /// Time complexity is O(n), allocating a new result array.
    /// Visibility is internal, for use within the assembly.
    /// 结果数组长度为所有输入数组长度之和。若无输入数组，则返回空数组。
    /// 时间复杂度为 O(n)，需要额外分配结果数组。
    /// 可见性为 internal，供程序集内部使用。
    /// </remarks>
    internal static T[] ConcatAll<T>(params T[][] arr)
    {
        int len = 0;
        foreach (var a in arr)
            len += a.Length;

        var result = new T[len];

        int ctr = 0;
        foreach (var a in arr)
        {
            a.CopyTo(result, ctr);
            ctr += a.Length;
        }

        return result;
    }

    /// <summary>
    /// Splits an array into fixed-size chunks and enumerates each chunk (each chunk is a new array).
    /// 将数组按固定块大小分割并以枚举方式返回每个块（每块为新数组）。
    /// </summary>
    /// <typeparam name="T">Array element type. / 数组元素类型。</typeparam>
    /// <param name="bin">Source array to split. / 要分割的源数组。</param>
    /// <param name="size">Size of each chunk (must be a positive integer). / 每个块的大小（必须为正整数）。</param>
    /// <param name="start">Index in the source array to start splitting from (default 0). / 从源数组的该索引位置开始分割（默认 0）。</param>
    /// <returns>
    /// Returns an enumerator that yields array chunks of length <paramref name="size"/> sequentially.
    /// 返回一个枚举器，按步长 <paramref name="size"/> 依次返回长度为 <paramref name="size"/> 的数组块。
    /// </returns>
    /// <remarks>
    /// - Uses <c>AsSpan(i, size).ToArray()</c> to create each chunk, resulting array length is always <paramref name="size"/>.
    /// - If remaining elements at the end are fewer than <paramref name="size"/>, that partial chunk is NOT returned.
    /// - May throw exception if <paramref name="size"/> is &lt;= 0, <paramref name="start"/> is negative, or out of range (caller must ensure validity).
    /// - 方法使用 <c>AsSpan(i, size).ToArray()</c> 创建每个块，返回的数组长度恒为 <paramref name="size"/>。  
    /// - 若源数组末尾剩余元素不足 <paramref name="size"/>，则该不足部分不会作为单独块返回。  
    /// - 若 <paramref name="size"/> 小于或等于 0，或 <paramref name="start"/> 为负，或 <paramref name="start"/> 超出数组范围，可能会抛出异常（调用方需保证参数合法）。
    /// </remarks>
    public static IEnumerable<T[]> EnumerateSplit<T>(T[] bin, int size, int start = 0)
    {
        for (int i = start; i < bin.Length; i += size)
            yield return bin.AsSpan(i, size).ToArray();
    }
}
