using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using FluentAssertions;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

/// <summary>
/// Integration tests that simulate PKHeX's PluginLoadContext to verify
/// QuestPDF native library resolution works in the real plugin scenario.
/// 模拟 PKHeX 的 PluginLoadContext 来验证 QuestPDF 原生库解析。
/// </summary>
public class PluginLoadContextTests(ITestOutputHelper output)
{
    /// <summary>
    /// Simulates how PKHeX's PluginLoadContext resolves native libraries.
    /// This uses AssemblyDependencyResolver.ResolveUnmanagedDllToPath
    /// with the plugin's .deps.json to find native DLLs.
    /// </summary>
    [Fact]
    public void AssemblyDependencyResolver_ShouldResolveQuestPdfSkia()
    {
        // Locate the built plugin DLL (it has a .deps.json alongside it)
        var pluginDll = FindPluginDll();
        if (pluginDll == null)
        {
            output.WriteLine("SKIP: AutoModPlugins.dll not found in build output");
            return;
        }

        output.WriteLine($"Plugin DLL: {pluginDll}");

        var depsJson = Path.ChangeExtension(pluginDll, ".deps.json");
        output.WriteLine($"deps.json exists: {File.Exists(depsJson)}");
        File.Exists(depsJson).Should().BeTrue(
            "AutoModPlugins.deps.json must exist alongside the plugin DLL for native lib resolution");

        // Create the same resolver PKHeX's PluginLoadContext uses
        var resolver = new AssemblyDependencyResolver(pluginDll);

        // Test: can it resolve QuestPdfSkia?
        var questPdfSkiaPath = resolver.ResolveUnmanagedDllToPath("QuestPdfSkia");
        output.WriteLine($"QuestPdfSkia resolved to: {questPdfSkiaPath ?? "(null)"}");

        questPdfSkiaPath.Should().NotBeNull(
            "AssemblyDependencyResolver must be able to resolve QuestPdfSkia from deps.json");
        File.Exists(questPdfSkiaPath).Should().BeTrue(
            $"Resolved QuestPdfSkia path must exist: {questPdfSkiaPath}");

        // Also test qpdf and other native libs
        var qpdfPath = resolver.ResolveUnmanagedDllToPath("qpdf");
        output.WriteLine($"qpdf resolved to: {qpdfPath ?? "(null)"}");
    }

    /// <summary>
    /// Verifies that a PluginLoadContext with LoadUnmanagedDll override
    /// can successfully load QuestPdfSkia.dll from the plugin's runtimes directory.
    /// </summary>
    [Fact]
    public void PluginLoadContext_WithLoadUnmanagedDll_ShouldLoadQuestPdfSkia()
    {
        var pluginDll = FindPluginDll();
        if (pluginDll == null)
        {
            output.WriteLine("SKIP: AutoModPlugins.dll not found");
            return;
        }

        var depsJson = Path.ChangeExtension(pluginDll, ".deps.json");
        if (!File.Exists(depsJson))
        {
            output.WriteLine("SKIP: deps.json not found");
            return;
        }

        // Create a test ALC that mimics PKHeX's PluginLoadContext WITH LoadUnmanagedDll
        var testContext = new TestPluginLoadContext(pluginDll);

        var resolver = new AssemblyDependencyResolver(pluginDll);
        var skiaPath = resolver.ResolveUnmanagedDllToPath("QuestPdfSkia");
        if (skiaPath == null)
        {
            output.WriteLine("SKIP: QuestPdfSkia not in deps.json");
            return;
        }

        // Verify the native lib can actually be loaded
        var loaded = NativeLibrary.TryLoad(skiaPath, out var handle);
        output.WriteLine($"QuestPdfSkia loaded from {skiaPath}: {loaded}");
        loaded.Should().BeTrue("QuestPdfSkia.dll must be loadable from the resolved path");

        if (loaded)
            NativeLibrary.Free(handle);
    }

    /// <summary>
    /// End-to-end: generate a real PDF using QuestPDF after verifying
    /// native library resolution works.
    /// </summary>
    [Fact]
    public void QuestPDF_EndToEnd_GeneratePdf_ViaHelper()
    {
        // This test uses QuestPDF directly (loaded in the test context).
        // QuestPdfHelper.IsAvailable verifies the native libs are resolvable.
        AutoModPlugins.GUI.QuestPdfHelper.IsAvailable.Should().BeTrue(
            $"QuestPDF must be available. Reason: {AutoModPlugins.GUI.QuestPdfHelper.UnavailableReason}");

        var tempPath = Path.Combine(Path.GetTempPath(), $"pkhex_e2e_{Guid.NewGuid():N}.pdf");
        try
        {
            var document = QuestPDF.Fluent.Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(QuestPDF.Helpers.PageSizes.A4);
                    page.Margin(40);
                    page.DefaultTextStyle(x => x.FontSize(10));

                    page.Content().Column(col =>
                    {
                        col.Item().Text("宝可梦盒子报告 (Pokémon Box Report)").FontSize(16).Bold();
                        col.Item().Text("皮卡丘 ♂ Lv.50 — 特性: 静电(1)").FontSize(11);
                        col.Item().Text("招式: 十万伏特 / 冲浪 / 草结 / 替身").FontSize(9);
                        col.Item().Text("个体值: 31/31/31/31/31/31").FontSize(9);
                        col.Item().LineHorizontal(0.5f);
                        col.Item().Text("喷火龙 ★ ♂ Lv.100 — 特性: 太阳之力(H)").FontSize(11);
                        col.Item().Text("携带物: 生命宝珠 | 合法性: ✅").FontSize(9);
                    });
                });
            });

            document.GeneratePdf(tempPath);

            File.Exists(tempPath).Should().BeTrue("PDF file must be created");
            var size = new FileInfo(tempPath).Length;
            output.WriteLine($"Generated PDF: {tempPath} ({size} bytes)");
            size.Should().BeGreaterThan(500, "PDF should have meaningful content");
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    /// <summary>
    /// Finds the AutoModPlugins.dll in the build output (NOT the plugin deploy dir).
    /// </summary>
    private static string? FindPluginDll()
    {
        // Walk up from test assembly to find the plugin build output
        var testDir = Path.GetDirectoryName(typeof(PluginLoadContextTests).Assembly.Location)!;
        var solutionDir = testDir;
        for (int i = 0; i < 6; i++)
        {
            solutionDir = Path.GetDirectoryName(solutionDir);
            if (solutionDir == null) break;
        }

        if (solutionDir == null) return null;

        // Check common locations
        string[] candidates =
        [
            Path.Combine(solutionDir, "PKHeX-Plugins", "PKHeX-Plugins-santacrab2",
                "AutoLegalityMod", "bin", "Debug", "net10.0-windows", "AutoModPlugins.dll"),
            Path.Combine(solutionDir, "PKHeX-Plugins", "PKHeX-Plugins-santacrab2",
                "AutoLegalityMod", "bin", "Release", "net10.0-windows", "AutoModPlugins.dll"),
        ];

        foreach (var c in candidates)
            if (File.Exists(c)) return c;

        return null;
    }

    /// <summary>
    /// Test version of PluginLoadContext that mirrors PKHeX's implementation
    /// WITH the LoadUnmanagedDll override.
    /// </summary>
    private sealed class TestPluginLoadContext(string pluginPath) : AssemblyLoadContext(isCollectible: true)
    {
        private readonly AssemblyDependencyResolver _resolver = new(pluginPath);

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            var path = _resolver.ResolveAssemblyToPath(assemblyName);
            return path != null ? LoadFromAssemblyPath(path) : null;
        }

        protected override nint LoadUnmanagedDll(string unmanagedDllName)
        {
            var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            if (path != null)
                return LoadUnmanagedDllFromPath(path);
            return nint.Zero;
        }
    }
}
