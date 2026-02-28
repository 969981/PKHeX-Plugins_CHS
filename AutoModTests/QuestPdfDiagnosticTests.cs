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

        // 6. Try to manually load QuestPdfSkia
        string[] searchPaths = Directory.Exists(nativeDir)
            ? [nativeDir, pluginDir!]
            : [pluginDir!];

        output.WriteLine("=== Attempting manual native library loading ===");
        string[] libs = ["libwinpthread-1", "libgcc_s_seh-1", "libstdc++-6", "zlib1", "qpdf", "QuestPdfSkia"];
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
}
