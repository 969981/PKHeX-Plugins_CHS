using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;

namespace AutoModPlugins.GUI;

/// <summary>
/// Helper to safely probe QuestPDF availability at runtime.
/// QuestPDF is excluded from Costura embedding so that PKHeX's PluginLoadContext
/// can load it directly. PluginLoadContext.LoadUnmanagedDll() + deps.json then
/// handles native library resolution (QuestPdfSkia.dll etc.) automatically.
/// This helper probes whether QuestPDF initialized successfully and caches the result.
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
        var log = new StringBuilder();
        log.AppendLine($"=== QuestPdfHelper Diagnostic Log ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ===");
        log.AppendLine($"Runtime: {Environment.Version}");
        log.AppendLine($"Architecture: {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");

        try
        {
            // Log assembly location for debugging
            var asm = typeof(QuestPdfHelper).Assembly;
            log.AppendLine($"Plugin assembly: {asm.GetName().Name}");
            log.AppendLine($"Plugin location: {asm.Location}");

            // Check if QuestPDF.dll is physically present alongside the plugin
            var pluginDir = Path.GetDirectoryName(asm.Location);
            if (!string.IsNullOrEmpty(pluginDir))
            {
                var questPdfDll = Path.Combine(pluginDir, "QuestPDF.dll");
                log.AppendLine($"QuestPDF.dll path: {questPdfDll}");
                log.AppendLine($"QuestPDF.dll exists: {File.Exists(questPdfDll)}");

                var depsJson = Path.Combine(pluginDir, $"{asm.GetName().Name}.deps.json");
                log.AppendLine($"deps.json exists: {File.Exists(depsJson)}");

                // Check native library directory
                var rid = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture switch
                {
                    System.Runtime.InteropServices.Architecture.X64 => "win-x64",
                    System.Runtime.InteropServices.Architecture.X86 => "win-x86",
                    System.Runtime.InteropServices.Architecture.Arm64 => "win-arm64",
                    _ => "win-x64",
                };
                var nativeDir = Path.Combine(pluginDir, "runtimes", rid, "native");
                log.AppendLine($"Native dir: {nativeDir}");
                log.AppendLine($"Native dir exists: {Directory.Exists(nativeDir)}");
                if (Directory.Exists(nativeDir))
                {
                    foreach (var f in Directory.GetFiles(nativeDir, "*.dll"))
                        log.AppendLine($"  {Path.GetFileName(f)} ({new FileInfo(f).Length} bytes)");
                }
            }

            // Try to initialize QuestPDF
            log.AppendLine("--- Attempting QuestPDF initialization ---");
            InitializeQuestPdf();

            _available = true;
            _unavailableReason = null;
            log.AppendLine("[OK] QuestPDF initialized successfully!");
        }
        catch (TypeInitializationException ex)
        {
            _available = false;
            _unavailableReason = $"QuestPDF native library initialization failed: {ex.InnerException?.Message ?? ex.Message}";
            log.AppendLine($"[ERROR] TypeInitializationException: {ex.InnerException?.Message ?? ex.Message}");
            if (ex.InnerException?.InnerException != null)
                log.AppendLine($"[ERROR] Inner.Inner: {ex.InnerException.InnerException.Message}");
            LogCosturaWarning(log);
        }
        catch (DllNotFoundException ex)
        {
            _available = false;
            _unavailableReason = $"QuestPDF native library not found: {ex.Message}";
            log.AppendLine($"[ERROR] DllNotFoundException: {ex.Message}");
            LogCosturaWarning(log);
        }
        catch (Exception ex)
        {
            _available = false;
            _unavailableReason = $"QuestPDF unavailable: {ex.GetType().Name}: {ex.Message}";
            log.AppendLine($"[ERROR] {ex.GetType().Name}: {ex.Message}");
        }

        // Write diagnostic log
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

    private static void LogCosturaWarning(StringBuilder log)
    {
        // Check if QuestPDF was loaded by Costura (embedded) instead of PluginLoadContext
        try
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm.GetName().Name != "QuestPDF") continue;
                var location = asm.Location;
                var isDynamic = asm.IsDynamic;
                log.AppendLine($"[DIAG] QuestPDF assembly found:");
                log.AppendLine($"  Location: '{(string.IsNullOrEmpty(location) ? "(empty - likely Costura embedded!)" : location)}'");
                log.AppendLine($"  IsDynamic: {isDynamic}");
                log.AppendLine($"  CodeBase: {asm.FullName}");

                if (string.IsNullOrEmpty(location))
                {
                    log.AppendLine("[WARN] QuestPDF.dll appears to be embedded by Costura.Fody.");
                    log.AppendLine("  Costura loads it via Assembly.Load(byte[]) into the Default ALC,");
                    log.AppendLine("  bypassing PluginLoadContext.LoadUnmanagedDll() for native resolution.");
                    log.AppendLine("  FIX: Exclude QuestPDF from Costura in FodyWeavers.xml:");
                    log.AppendLine("    <Costura><ExcludeAssemblies>QuestPDF</ExcludeAssemblies></Costura>");
                    log.AppendLine("  And copy QuestPDF.dll alongside AutoModPlugins.dll in the plugin dir.");
                }
                break;
            }
        }
        catch { /* ignore diagnostic failures */ }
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
