using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

/// <summary>
/// Diagnostic test to understand QuestPDF native library loading failures.
/// </summary>
public class QuestPdfDiagnosticTests(ITestOutputHelper output)
{
    [Fact]
    public void DiagnoseNativeLibraryLoading()
    {
        // 1. Find the plugin assembly
        var pluginAsm = typeof(AutoModPlugins.GUI.QuestPdfHelper).Assembly;
        var pluginLocation = pluginAsm.Location;
        output.WriteLine($"Plugin assembly: {pluginAsm.FullName}");
        output.WriteLine($"Plugin location: {pluginLocation}");
        output.WriteLine($"Plugin ALC: {AssemblyLoadContext.GetLoadContext(pluginAsm)?.Name ?? "(default)"}");

        var pluginDir = Path.GetDirectoryName(pluginLocation);
        output.WriteLine($"Plugin directory: {pluginDir}");

        // 2. Check architecture
        output.WriteLine($"Process Architecture: {RuntimeInformation.ProcessArchitecture}");
        output.WriteLine($"Runtime Identifier: {RuntimeInformation.RuntimeIdentifier}");

        // 3. Determine native directory
        var rid = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "win-x64",
            Architecture.X86 => "win-x86",
            Architecture.Arm64 => "win-arm64",
            _ => "win-x64",
        };
        var nativeDir = Path.Combine(pluginDir!, "runtimes", rid, "native");
        output.WriteLine($"Expected native dir: {nativeDir}");
        output.WriteLine($"Native dir exists: {Directory.Exists(nativeDir)}");

        // 4. List native files
        if (Directory.Exists(nativeDir))
        {
            output.WriteLine("=== Native directory files ===");
            foreach (var f in Directory.GetFiles(nativeDir))
                output.WriteLine($"  {Path.GetFileName(f)} ({new FileInfo(f).Length} bytes)");
        }

        // 5. Also check plugin root for native files
        output.WriteLine("=== Plugin root DLL files ===");
        foreach (var f in Directory.GetFiles(pluginDir!, "*.dll"))
            output.WriteLine($"  {Path.GetFileName(f)} ({new FileInfo(f).Length} bytes)");

        // 6. Try to manually load questpdf_skia
        string[] searchPaths = Directory.Exists(nativeDir)
            ? [nativeDir, pluginDir!]
            : [pluginDir!];

        output.WriteLine("=== Attempting manual native library loading ===");
        string[] libs = ["questpdf_qpdf", "questpdf_skia"];
        foreach (var lib in libs)
        {
            bool loaded = false;
            foreach (var dir in searchPaths)
            {
                var path = Path.Combine(dir, lib + ".dll");
                output.WriteLine($"  Trying: {path} (exists: {File.Exists(path)})");
                if (File.Exists(path))
                {
                    loaded = NativeLibrary.TryLoad(path, out var handle);
                    output.WriteLine($"  → NativeLibrary.TryLoad result: {loaded} (handle: 0x{handle:X})");
                    if (loaded)
                        NativeLibrary.Free(handle);
                    break;
                }
            }
            if (!loaded)
                output.WriteLine($"  → FAILED to load {lib}");
        }

        // 7. Now try QuestPdfHelper.IsAvailable
        output.WriteLine("=== Testing QuestPdfHelper ===");
        var isAvailable = AutoModPlugins.GUI.QuestPdfHelper.IsAvailable;
        output.WriteLine($"QuestPdfHelper.IsAvailable: {isAvailable}");
        output.WriteLine($"QuestPdfHelper.UnavailableReason: {AutoModPlugins.GUI.QuestPdfHelper.UnavailableReason ?? "(null)"}");

        // 8. If still not available, try direct QuestPDF initialization
        if (!isAvailable)
        {
            output.WriteLine("=== Attempting direct QuestPDF initialization ===");
            try
            {
                QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
                output.WriteLine("Direct QuestPDF init: SUCCESS");
            }
            catch (Exception ex)
            {
                output.WriteLine($"Direct QuestPDF init FAILED: {ex.GetType().Name}: {ex.Message}");
                if (ex.InnerException != null)
                    output.WriteLine($"  Inner: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
                if (ex.InnerException?.InnerException != null)
                    output.WriteLine($"  Inner.Inner: {ex.InnerException.InnerException.GetType().Name}: {ex.InnerException.InnerException.Message}");
            }
        }
    }

    /// <summary>
    /// Tests QuestPDF loading through a custom PluginLoadContext (similar to PKHeX).
    /// This mimics the actual PKHeX plugin loading scenario.
    /// </summary>
    [Fact]
    public void Test_QuestPDF_InPluginLoadContext()
    {
        // Find the plugin assembly path
        var pluginAsm = typeof(AutoModPlugins.GUI.QuestPdfHelper).Assembly;
        var pluginPath = pluginAsm.Location;
        output.WriteLine($"Plugin path: {pluginPath}");

        // Check if QuestPDF.dll exists alongside
        var pluginDir = Path.GetDirectoryName(pluginPath)!;
        var questPdfPath = Path.Combine(pluginDir, "QuestPDF.dll");
        output.WriteLine($"QuestPDF.dll exists: {File.Exists(questPdfPath)}");

        // Create a custom PluginLoadContext (mimics PKHeX's behavior)
        var plc = new TestPluginLoadContext(pluginPath);

        try
        {
            // Load the plugin through the custom context
            var loadedAsm = plc.LoadFromAssemblyPath(pluginPath);
            output.WriteLine($"Plugin loaded in PLC: {loadedAsm.FullName}");
            output.WriteLine($"ALC: {AssemblyLoadContext.GetLoadContext(loadedAsm)?.Name}");

            // Get the QuestPdfHelper type from the loaded assembly
            var helperType = loadedAsm.GetType("AutoModPlugins.GUI.QuestPdfHelper");
            Assert.NotNull(helperType);

            // Check IsAvailable property
            var isAvailableProp = helperType.GetProperty("IsAvailable", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(isAvailableProp);

            var isAvailable = (bool)isAvailableProp.GetValue(null)!;
            output.WriteLine($"IsAvailable (via PLC): {isAvailable}");

            if (!isAvailable)
            {
                var reasonProp = helperType.GetProperty("UnavailableReason", BindingFlags.Static | BindingFlags.NonPublic);
                var reason = (string?)reasonProp?.GetValue(null);
                output.WriteLine($"UnavailableReason: {reason}");

                // Check the diagnostic log
                var logPath = Path.Combine(pluginDir, "QuestPdfHelper_diagnostic.log");
                if (File.Exists(logPath))
                {
                    output.WriteLine("=== Diagnostic Log ===");
                    output.WriteLine(File.ReadAllText(logPath));
                }
            }

            Assert.True(isAvailable, "QuestPDF should be available when loaded through PluginLoadContext");
        }
        finally
        {
            plc.Unload();
        }
    }

    /// <summary>
    /// Test PluginLoadContext that mimics PKHeX's PluginLoadContext behavior.
    /// </summary>
    private sealed class TestPluginLoadContext(string pluginPath) : AssemblyLoadContext(name: "TestPluginContext", isCollectible: true)
    {
        private readonly AssemblyDependencyResolver _resolver = new(pluginPath);

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            // Try to resolve plugin-local dependencies
            var assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
            if (assemblyPath != null)
                return LoadFromAssemblyPath(assemblyPath);

            // Fallback: try to resolve from the default context
            try
            {
                return Default.LoadFromAssemblyName(assemblyName);
            }
            catch
            {
                return null;
            }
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
