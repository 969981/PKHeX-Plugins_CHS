using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace AutoModPlugins.GUI;

/// <summary>
/// Helper to safely probe QuestPDF availability at runtime.
/// QuestPDF depends on native libraries (QuestPdfSkia, qpdf, etc.) that must
/// be pre-loaded before QuestPDF's static constructor runs.
/// When Costura.Fody embeds QuestPDF.dll, it gets loaded outside the
/// PluginLoadContext, so the PluginLoadContext.LoadUnmanagedDll callback
/// is never triggered. This helper manually pre-loads the native DLLs
/// from the plugin's runtimes directory before initializing QuestPDF.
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

    /// <summary>
    /// Performs the one-time probe. Isolated in its own method so that
    /// <see cref="TypeInitializationException"/> from <c>QuestPDF.Settings</c>
    /// does not poison the caller's type.
    /// 执行一次性探测。隔离在独立方法中，避免 TypeInitializationException 污染调用方类型。
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Probe()
    {
        try
        {
            PreloadNativeLibraries();
            InitializeQuestPdf();
            _available = true;
            _unavailableReason = null;
        }
        catch (TypeInitializationException ex)
        {
            _available = false;
            _unavailableReason = $"QuestPDF native library initialization failed: {ex.InnerException?.Message ?? ex.Message}";
        }
        catch (DllNotFoundException ex)
        {
            _available = false;
            _unavailableReason = $"QuestPDF native library not found: {ex.Message}";
        }
        catch (Exception ex)
        {
            _available = false;
            _unavailableReason = $"QuestPDF unavailable: {ex.GetType().Name}: {ex.Message}";
        }
    }

    /// <summary>
    /// Pre-loads QuestPDF's native dependencies (QuestPdfSkia, qpdf, etc.)
    /// into the process before QuestPDF's static constructor runs.
    /// <para>
    /// Why this is necessary:
    /// Costura.Fody embeds QuestPDF.dll as a resource inside AutoModPlugins.dll.
    /// When Costura restores QuestPDF.dll at runtime, it loads it outside of
    /// PKHeX's PluginLoadContext, into the default AssemblyLoadContext.
    /// This means PluginLoadContext.LoadUnmanagedDll is never called when
    /// QuestPDF tries to load native libraries via NativeLibrary.Load.
    /// By pre-loading the native DLLs by their full path, the OS DLL loader
    /// caches them by filename. When QuestPDF later requests them by name,
    /// the OS finds the already-loaded modules.
    /// </para>
    /// 在 QuestPDF 的静态构造函数运行之前，预加载其原生依赖库。
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void PreloadNativeLibraries()
    {
        var asmLocation = typeof(QuestPdfHelper).Assembly.Location;
        if (string.IsNullOrEmpty(asmLocation))
            return;

        var pluginDir = Path.GetDirectoryName(asmLocation);
        if (string.IsNullOrEmpty(pluginDir))
            return;

        // Determine platform-specific runtime directory
        var rid = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "win-x64",
            Architecture.X86 => "win-x86",
            Architecture.Arm64 => "win-arm64",
            _ => "win-x64",
        };

        var nativeDir = Path.Combine(pluginDir, "runtimes", rid, "native");

        // Search directories: prefer runtimes/rid/native, fallback to plugin root
        string[] searchDirs = Directory.Exists(nativeDir)
            ? [nativeDir, pluginDir]
            : [pluginDir];

        // Pre-load native dependencies in dependency order:
        // libwinpthread-1, libgcc_s_seh-1/libgcc_s_dw2-1, libstdc++-6 → zlib1 → qpdf → QuestPdfSkia
        // (QuestPdfSkia depends on the others, so they must be loaded first)
        string[] nativeLibs = RuntimeInformation.ProcessArchitecture == Architecture.X86
            ? ["libwinpthread-1", "libgcc_s_dw2-1", "libstdc++-6", "zlib1", "qpdf", "QuestPdfSkia"]
            : ["libwinpthread-1", "libgcc_s_seh-1", "libstdc++-6", "zlib1", "qpdf", "QuestPdfSkia"];

        foreach (var lib in nativeLibs)
        {
            foreach (var dir in searchDirs)
            {
                var path = Path.Combine(dir, lib + ".dll");
                if (File.Exists(path) && NativeLibrary.TryLoad(path, out _))
                {
                    System.Diagnostics.Debug.WriteLine($"[QuestPdfHelper] Pre-loaded: {path}");
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Isolated call that touches <c>QuestPDF.Settings</c> to trigger its
    /// static constructor. Must be <see cref="MethodImplOptions.NoInlining"/>
    /// so the JIT does not inline QuestPDF types into the caller.
    /// 隔离调用，触发 QuestPDF.Settings 的静态构造函数。
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void InitializeQuestPdf()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
    }
}
