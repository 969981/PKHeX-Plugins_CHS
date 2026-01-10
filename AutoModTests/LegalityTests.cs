using System.IO;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

public static class LegalityTests
{
    private static readonly string PKMFolder = TestUtil.GetTestFolder("Legality");

    /// <summary>
    /// Tests that all PKM files in the "Legal" folder are valid and remain valid after legalization.
    /// 测试 "Legal" 文件夹中的所有 PKM 文件是否有效，并在合法化后保持有效。
    /// </summary>
    [Fact]
    public static void TestLegal() => VerifyAll(PKMFolder, "Legal", true);

    /// <summary>
    /// Tests that all PKM files in the "Illegal" folder are initially invalid but become valid after legalization.
    /// 测试 "Illegal" 文件夹中的所有 PKM 文件初始是否无效，但在合法化后变得有效。
    /// </summary>
    [Fact]
    public static void TestIllegal() => VerifyAll(PKMFolder, "Illegal", false);

    // ReSharper disable once UnusedParameter.Local
    // ReSharper disable once UnusedParameter.Local
    /// <summary>
    /// Verifies the legality of all PKM files in a specified folder.
    /// 验证指定文件夹中所有 PKM 文件的合法性。
    /// </summary>
    /// <param name="folder">The root directory containing the test files. / 包含测试文件的根目录。</param>
    /// <param name="name">The name of the subdirectory to check. / 要检查的子目录名称。</param>
    /// <param name="isValid">The expected initial validity of the files. / 文件的预期初始有效性。</param>
    private static void VerifyAll(string folder, string name, bool isValid)
    {
        var path = Path.Combine(folder, name);
        Directory.Exists(path).Should().BeTrue($"the specified test directory at '{path}' should exist");

        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;

        var files = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories);
        try
        {
            foreach (var file in files)
            {
                var fi = new FileInfo(file);
                var pk = GetPKM(file, fi);

                // double check initial state
                var la = new LegalityAnalysis(pk);
                var dir = fi.Directory!;
                la.Valid.Should().Be(isValid, $"because the file '{dir.Name}\\{fi.Name}' should be {(isValid ? "Valid" : "Invalid")}");

                // try legalizing, should end up as legal
                var updated = pk.Legalize();
                var la2 = new LegalityAnalysis(updated);
                la2.Valid.Should().Be(true, $"because the file '{dir.Name}\\{fi.Name}' should be legal");
            }
        }
        finally
        {
            APILegality.EnableDevMode = dev;
        }
    }

    /// <summary>
    /// Loads a PKM object from a file path.
    /// 从文件路径加载 PKM 对象。
    /// </summary>
    /// <param name="file">The full path to the file. / 文件的完整路径。</param>
    /// <param name="fi">The FileInfo object for the file. / 文件的 FileInfo 对象。</param>
    /// <returns>The loaded PKM object. / 加载的 PKM 对象。</returns>
    private static PKM GetPKM(string file, FileInfo fi)
    {
        fi.Should().NotBeNull($"the test file '{file}' should be a valid file");
        EntityDetection.IsSizePlausible(fi.Length).Should().BeTrue($"the test file '{file}' should have a valid file length");

        var data = File.ReadAllBytes(file);
        var prefer = EntityFileExtension.GetContextFromExtension(file, EntityContext.None);
        var pkm = EntityFormat.GetFromBytes(data, prefer: prefer);
        pkm.Should().NotBeNull($"the PKM '{new FileInfo(file).Name}' should have been loaded");
        return pkm!;
    }
}
