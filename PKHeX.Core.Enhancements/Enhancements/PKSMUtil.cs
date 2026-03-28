using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static System.Buffers.Binary.BinaryPrimitives;

namespace PKHeX.Core.Enhancements;

public static class PKSMUtil
{
    /// <summary>
    /// Creates PKSM's bank.bin to individual <see cref="PKM"/> files
    /// </summary>
    /// <param name="dir">Folder to export all dumped files to</param>
    
    /// <summary>
    /// PKSM 工具类，提供将 PKSM 的 bank 格式与单个 <see cref="PKM"/> 文件互转的辅助函数。
    /// 包含从目录创建 bank、从 bank 导出 PKM 文件以及若干内部格式解析与尺寸/偏移计算方法。
    /// </summary>
    public static int CreateBank(string dir)
    {
        var files = Directory.GetFiles(dir, "*.p??", SearchOption.TopDirectoryOnly);
        var fileName = Path.Combine(dir, "pksm_1.bnk");
        return CreateBank(fileName, files);
    }

    /// <inheritdoc cref="CreateBank(string)"/>
    
    
    /// <summary>
    /// 将指定文件列表打包为 PKSM 的 bank 文件（覆盖或新建指定的目标文件）。
    /// </summary>
    /// <param name="fileName">目标 bank 文件名（包含路径）。</param>
    /// <param name="files">要打包的文件路径集合（只读切片）。</param>
    /// <returns>返回成功写入 bank 中的实体数量（计数）。</returns>
    public static int CreateBank(string fileName, ReadOnlySpan<string> files)
    {
        var version = Enum.GetValues<PKSMBankVersion>().Max(); // Latest bank version
        var pksmsize = GetBankSize(version);
        var boxcount = (files.Length / 30) + 1;
        var bank = new byte[8 + 4 + 4 + (boxcount * pksmsize * 30)].AsSpan();
        var ctr = 0;
        var magic = "PKSMBANK"u8; // PKSMBANK
        magic.CopyTo(bank);
        WriteInt32LittleEndian(bank[8..], (int)version);
        WriteInt32LittleEndian(bank[12..], boxcount);
        Span<byte> decrypted = stackalloc byte[pksmsize];
        foreach (var f in files)
        {
            var fi = new FileInfo(f);
            if (!EntityDetection.IsSizePlausible(fi.Length))
                continue;

            var prefer = EntityFileExtension.GetContextFromExtension(f, EntityContext.None);
            var file = File.ReadAllBytes(f);
            var pk = EntityFormat.GetFromBytes(file, prefer);
            if (pk == null)
                continue;

            if (pk.Species == 0 && pk.Species >= pk.MaxSpeciesID)
                continue;

            var ofs = 16 + (ctr * pksmsize);
            WriteInt32LittleEndian(bank[ofs..], (int)GetPKSMFormat(pk));
            pk.WriteDecryptedDataStored(decrypted);
            decrypted.CopyTo(bank[(ofs + 4)..]);

            var repeat = pksmsize - decrypted.Length - 8;
            var tail = bank.Slice(ofs + decrypted.Length + 4, repeat);
            tail.Fill(0xFF);
            // remainder stays 00
            ctr++;
        }
        var empty = (boxcount * 30) - files.Length;
        for (int i = 0; i < empty; i++)
        {
            var ofs = 16 + (ctr * pksmsize);
            bank.Slice(ofs, pksmsize).Fill(0xFF);
            ctr++;
        }
        File.WriteAllBytes(fileName, bank);
        return ctr - empty;
    }

    /// <summary>
    /// Exports PKSM's bank.bin to individual <see cref="PKM"/> files (v1)
    /// </summary>
    /// <param name="bank">PKSM format bank storage</param>
    /// <param name="dir">Folder to export all dumped files to</param>
    /// <param name="previews">Preview data</param>
    
    /// <summary>
    /// 将 PKSM bank 数据导出为单个 <see cref="PKM"/> 文件并保存到指定目录（v1/v2/v3 均支持，依据 bank header）。
    /// </summary>
    /// <param name="bank">包含 PKSM bank 内容的字节切片。</param>
    /// <param name="dir">导出目标目录，会在必要时创建该目录。</param>
    /// <param name="previews">输出：导出过程中为每个有效 PKM 创建的 <see cref="PKMPreview"/> 列表。</param>
    /// <returns>返回成功导出的实体数量。</returns>
    public static int ExportBank(ReadOnlySpan<byte> bank, string dir, out List<PKMPreview> previews)
    {
        Directory.CreateDirectory(dir);
        var ctr = 0;
        var version = ReadUInt32LittleEndian(bank[8..]);
        var ver = (PKSMBankVersion)(version & 0xFF);
        var pkmsize = GetBankSize(ver);
        var start = GetBankStartIndex(ver);
        previews = [];
        Span<byte> decrypted = stackalloc byte[pkmsize];
        for (int i = start; i < bank.Length; i += pkmsize)
        {
            var pk = GetPKSMStoredPKM(bank[i..]);
            if (pk == null)
                continue;

            if (pk.Species == 0 || pk.Species > pk.MaxSpeciesID)
                continue;

            var strings = GameInfo.Strings;
            previews.Add(new PKMPreview(pk, strings));
            var fileName = Path.Combine(dir, PathUtil.CleanFileName(pk.FileName));
            pk.WriteDecryptedDataStored(decrypted);
            File.WriteAllBytes(fileName, decrypted);
            ctr++;
        }
        return ctr;
    }

    
    /// <summary>
    /// 从 PKSM 存储条目解析出对应的 <see cref="PKM"/> 实例（根据存储的 format metadata）。
    /// </summary>
    /// <param name="data">单个存储条目的字节切片（以 metadata 开头）。</param>
    /// <returns>若解析成功返回 <see cref="PKM"/> 实例；否则返回 null。</returns>
    private static PKM? GetPKSMStoredPKM(ReadOnlySpan<byte> data)
    {
        // get format
        var metadata = ReadUInt32LittleEndian(data);
        var format = (PKSMStorageFormat)(metadata & 0xFF);
        if (format >= PKSMStorageFormat.MAX_COUNT)
            return null;

        data = data[4..];
        // gen4+ presence check; won't work for prior gens
        if (!EntityDetection.IsPresent(data))
            return null;
        int length = GetLength(format);
        if (length == 0)
            return null;

        var raw = data[..length].ToArray();
        return GetFromFormat(raw, format);
    }

    /// <summary>
    /// 根据指定的存储格式构造对应代数的 <see cref="PKM"/> 实例。
    /// </summary>
    /// <param name="data">实体原始字节数组（已按格式截断）。</param>
    /// <param name="format">存储格式枚举。</param>
    /// <returns>返回对应代数的 <see cref="PKM"/> 对象。</returns>
    private static PKM GetFromFormat(byte[] data, PKSMStorageFormat format) => format switch
    {
        PKSMStorageFormat.ONE => new PK1(data),
        PKSMStorageFormat.TWO => new PK2(data),
        PKSMStorageFormat.THREE => new PK3(data),
        PKSMStorageFormat.FOUR => new PK4(data),
        PKSMStorageFormat.FIVE => new PK5(data),
        PKSMStorageFormat.SIX => new PK6(data),
        PKSMStorageFormat.SEVEN => new PK7(data),
        PKSMStorageFormat.LGPE => new PB7(data),
        PKSMStorageFormat.EIGHT => new PK8(data),
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };

    /// <summary>
    /// 根据 PKSMStorageFormat 返回该格式在 bank 中实际存储的字节长度。
    /// </summary>
    /// <param name="format">要查询的存储格式。</param>
    /// <returns>返回该格式对应的长度（字节）。</returns>
    private static int GetLength(PKSMStorageFormat format) => format switch
    {
        PKSMStorageFormat.ONE => 33,
        PKSMStorageFormat.TWO => 32,
        PKSMStorageFormat.THREE => 80,
        PKSMStorageFormat.FOUR => 136,
        PKSMStorageFormat.FIVE => 136,
        PKSMStorageFormat.SIX => 232,
        PKSMStorageFormat.SEVEN => 232,
        PKSMStorageFormat.LGPE => 232,
        PKSMStorageFormat.EIGHT => 328,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };

    /// <summary>
    /// 根据指定的 bank 版本返回单个条目的大小（bytes）。
    /// </summary>
    /// <param name="v">PKSM bank 版本枚举。</param>
    /// <returns>每个条目的大小（bytes）。</returns>
    private static int GetBankSize(PKSMBankVersion v) => v switch
    {
        PKSMBankVersion.VERSION1 => 264,
        PKSMBankVersion.VERSION2 => 264,
        PKSMBankVersion.VERSION3 => 336,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, null),
    };

    
    /// <summary>
    /// 根据 bank 版本返回数据区（第一个条目）在文件中的起始偏移索引。
    /// </summary>
    /// <param name="v">PKSM bank 版本枚举。</param>
    /// <returns>返回起始索引（字节偏移）。</returns>
    private static int GetBankStartIndex(PKSMBankVersion v) => v switch
    {
        PKSMBankVersion.VERSION1 => 12,
        PKSMBankVersion.VERSION2 => 16,
        PKSMBankVersion.VERSION3 => 16,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, null),
    };

    /// <summary>
    /// 将 <see cref="PKM"/> 类型映射到 PKSM 存储格式值（用于写入 bank metadata）。
    /// </summary>
    /// <param name="pk">要写入的 <see cref="PKM"/> 实例。</param>
    /// <returns>返回对应的 <see cref="PKSMStorageFormat"/> 枚举值，若不匹配则返回 UNUSED。</returns>
    private static PKSMStorageFormat GetPKSMFormat(PKM pk) => pk switch
    {
        PK1 => PKSMStorageFormat.ONE,
        PK2 => PKSMStorageFormat.TWO,
        PK3 => PKSMStorageFormat.THREE,
        PK4 => PKSMStorageFormat.FOUR,
        PK5 => PKSMStorageFormat.FIVE,
        PK6 => PKSMStorageFormat.SIX,
        PK7 => PKSMStorageFormat.SEVEN,
        PB7 => PKSMStorageFormat.LGPE,
        PK8 => PKSMStorageFormat.EIGHT,
        _ => PKSMStorageFormat.UNUSED,
    };

    /// <summary>
    /// 表示 PKSM bank 的版本枚举（用于文件头 metadata）。
    /// </summary>
    private enum PKSMBankVersion
    {
        /// <summary>版本 1</summary>
        VERSION1 = 1,
        /// <summary>版本 2</summary>
        VERSION2 = 2,
        /// <summary>版本 3（包含更大条目尺寸）</summary>
        VERSION3 = 3,
    }

    /// <summary>
    /// PKSM 内部用于表示不同存储格式的枚举（映射到不同世代的 PKM 格式）。
    /// 注意：枚举成员顺序与 GetLength/ GetFromFormat 的 switch 对应关系有关。
    /// </summary>
    private enum PKSMStorageFormat
    {
        /// <summary>第四世代格式（PK4）</summary>
        FOUR,
        /// <summary>第五世代格式（PK5）</summary>
        FIVE,
        /// <summary>第六世代格式（PK6）</summary>
        SIX,
        /// <summary>第七世代格式（PK7）</summary>
        SEVEN,
        /// <summary>第七世代（Let\'s Go / PB7）</summary>
        LGPE,
        /// <summary>第八世代格式（PK8）</summary>
        EIGHT,
        /// <summary>第一世代格式（PK1）</summary>
        ONE,
        /// <summary>第二世代格式（PK2）</summary>
        TWO,
        /// <summary>第三世代格式（PK3）</summary>
        THREE,
        /// <summary>枚举上限标记（不可作为有效格式）</summary>
        MAX_COUNT,
        /// <summary>未使用 / 无效格式标记（值 0xFF）</summary>
        UNUSED = 0xFF,
    }
}
