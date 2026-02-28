using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace AutoModPlugins.GUI;

/// <summary>
/// Helper to safely probe QuestPDF availability at runtime.
/// QuestPDF depends on native libraries (QuestPdfSkia, qpdf, etc.) that must
/// be pre-loaded before QuestPDF's static constructor runs.
/// When Costura.Fody embeds QuestPDF.dll, it gets loaded outside of
/// PKHeX's PluginLoadContext, so LoadUnmanagedDll is never called.
/// This helper manually pre-loads the native DLLs before initialization.
/// 安全探测 QuestPDF 运行时可用性的辅助类。
/// </summary>
internal static class QuestPdfHelper
{
    private static bool? _available;
    private static string? _unavailableReason;

    /// <summary>
    /// Returns <c>true</c> if QuestPDF can be used in the current runtime environment.
    /// 返回 QuestPDF 在当前运行时环境中是否可用。
    /// </summary>
    internal static bool IsAvailable
    {
        get
        {
            if (_available.HasValue)
                return _available.Value;
            Probe();
            return _available!.Value;
        }
    }

    /// <summary>
    /// Human-readable reason why QuestPDF is unavailable, or <c>null</c> if available.
    /// QuestPDF 不可用的可读原因，可用时为 <c>null</c>。
    /// </summary>
    internal static string? UnavailableReason => _available.HasValue ? _unavailableReason : null;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Probe()
    {
        var log = new System.Text.StringBuilder();
        try
        {
            PreloadNativeLibraries(log);
            InitializeQuestPdf();
            _available = true;
            _unavailableReason = null;
        }
        catch (TypeInitializationException ex)
        {
            _available = false;
            _unavailableReason = $"QuestPDF native library initialization failed: {ex.InnerException?.Message ?? ex.Message}";
            log.AppendLine($"[ERROR] TypeInitializationException: {ex.InnerException?.Message ?? ex.Message}");
            if (ex.InnerException?.InnerException != null)
                log.AppendLine($"[ERROR] Inner.Inner: {ex.InnerException.InnerException.Message}");
        }
        catch (DllNotFoundException ex)
        {
            _available = false;
            _unavailableReason = $"QuestPDF native library not found: {ex.Message}";
            log.AppendLine($"[ERROR] DllNotFoundException: {ex.Message}");
        }
        catch (Exception ex)
        {
            _available = false;
            _unavailableReason = $"QuestPDF unavailable: {ex.GetType().Name}: {ex.Message}";
            log.AppendLine($"[ERROR] {ex.GetType().Name}: {ex.Message}");
        }

        // Write diagnostic log to file for troubleshooting
        try
        {
            var logDir = Path.GetDirectoryName(typeof(QuestPdfHelper).Assembly.Location);
            if (!string.IsNullOrEmpty(logDir))
            {
                var logPath = Path.Combine(logDir, "QuestPdfHelper_diagnostic.log");
                File.WriteAllText(logPath, log.ToString());
            }
        }
        catch { /* ignore logging failures */ }
    }

    /// <summary>
    /// Pre-loads QuestPDF's native dependencies into the process before
    /// QuestPDF's static constructor tries to load them.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void PreloadNativeLibraries(System.Text.StringBuilder log)
    {
        // === Step 1: Find plugin directory using multiple strategies ===
        string? pluginDir = null;

        // Strategy 1: Assembly.Location (works when assembly is on disk)
        var asmLocation = typeof(QuestPdfHelper).Assembly.Location;
        log.AppendLine($"Assembly.Location: '{asmLocation}'");
        if (!string.IsNullOrEmpty(asmLocation) && File.Exists(asmLocation))
        {
            pluginDir = Path.GetDirectoryName(asmLocation);
            log.AppendLine($"Using Assembly.Location directory: '{pluginDir}'");
        }

        // Strategy 2: AppContext.BaseDirectory (fallback, may point to PKHeX main dir)
        if (string.IsNullOrEmpty(pluginDir))
        {
            pluginDir = AppContext.BaseDirectory;
            log.AppendLine($"Fallback to AppContext.BaseDirectory: '{pluginDir}'");
        }

        if (string.IsNullOrEmpty(pluginDir))
        {
            log.AppendLine("[WARN] Could not determine plugin directory, skipping pre-load");
            return;
        }

        // === Step 2: Determine platform-specific runtime directory ===
        var arch = RuntimeInformation.ProcessArchitecture;
        log.AppendLine($"ProcessArchitecture: {arch}");

        var rid = arch switch
        {
            Architecture.X64 => "win-x64",
            Architecture.X86 => "win-x86",
            Architecture.Arm64 => "win-arm64",
            _ => "win-x64",
        };

        // === Step 3: Build search paths ===
        // Check multiple possible locations for native libraries
        var searchDirs = new System.Collections.Generic.List<string>();

        // a) runtimes/rid/native/ under the plugin directory
        var nativeDir = Path.Combine(pluginDir, "runtimes", rid, "native");
        if (Directory.Exists(nativeDir))
        {
            searchDirs.Add(nativeDir);
            log.AppendLine($"Search path added: '{nativeDir}' (exists)");
        }
        else
        {
            log.AppendLine($"Search path skipped: '{nativeDir}' (not found)");
        }

        // b) Plugin directory root
        searchDirs.Add(pluginDir);
        log.AppendLine($"Search path added: '{pluginDir}' (root)");

        // c) If Assembly.Location points to a plugins subdirectory, also check
        //    parent directories (for cases where native DLLs are at the PKHeX root)
        if (!string.IsNullOrEmpty(asmLocation))
        {
            var pkhexDir = Path.GetDirectoryName(Path.GetDirectoryName(asmLocation));
            if (!string.IsNullOrEmpty(pkhexDir) && Directory.Exists(pkhexDir))
            {
                var pkhexNative = Path.Combine(pkhexDir, "runtimes", rid, "native");
                if (Directory.Exists(pkhexNative))
                {
                    searchDirs.Add(pkhexNative);
                    log.AppendLine($"Search path added: '{pkhexNative}' (parent runtimes)");
                }
                searchDirs.Add(pkhexDir);
                log.AppendLine($"Search path added: '{pkhexDir}' (parent dir)");
            }
        }

        // === Step 4: Pre-load native libraries in dependency order ===
        string[] nativeLibs = arch == Architecture.X86
            ? ["libwinpthread-1", "libgcc_s_dw2-1", "libstdc++-6", "zlib1", "qpdf", "QuestPdfSkia"]
            : ["libwinpthread-1", "libgcc_s_seh-1", "libstdc++-6", "zlib1", "qpdf", "QuestPdfSkia"];

        foreach (var lib in nativeLibs)
        {
            bool loaded = false;
            foreach (var dir in searchDirs)
            {
                var path = Path.Combine(dir, lib + ".dll");
                if (File.Exists(path))
                {
                    loaded = NativeLibrary.TryLoad(path, out var handle);
                    log.AppendLine($"[{(loaded ? "OK" : "FAIL")}] {lib}.dll from '{path}' (handle: 0x{handle:X})");
                    if (loaded) break;
                }
            }
            if (!loaded)
            {
                log.AppendLine($"[MISS] {lib}.dll — not found in any search path");
            }
        }
    }

    /// <summary>
    /// Isolated call that triggers QuestPDF's static constructor.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void InitializeQuestPdf()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
    }
}
