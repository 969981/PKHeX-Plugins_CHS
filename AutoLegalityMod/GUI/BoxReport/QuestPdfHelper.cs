using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;

namespace AutoModPlugins.GUI;

/// <summary>
/// Helper to safely probe QuestPDF availability at runtime.
/// QuestPDF is excluded from Costura embedding so that PKHeX's PluginLoadContext
/// can load it directly. PluginLoadContext.LoadUnmanagedDll() + deps.json then
/// handles native library resolution (questpdf_skia.dll etc.) automatically.
/// This helper probes whether QuestPDF initialized successfully and caches the result.
/// 安全探测 QuestPDF 运行时可用性的辅助类。
/// </summary>
internal static class QuestPdfHelper
{
    private static readonly Lazy<(bool Available, string? Reason)> Availability = new(Probe);

    internal static bool IsAvailable => Availability.Value.Available;

    internal static string? UnavailableReason => Availability.IsValueCreated ? Availability.Value.Reason : null;

    private static readonly Lazy<HashSet<string>> AvailableFontFamilies = new(() =>
        QuestPDF.Drawing.FontManager.GetRegisteredFonts()
            .Concat(QuestPDF.Drawing.FontManager.GetSystemFonts())
            .Select(font => font.FamilyName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase));

    // Prefer the report language's typography, but allow other scripts in OT,
    // nicknames, legality diagnostics, and special symbols.
    internal static string[] GetFontFamilies(int languageId)
    {
        if (!IsAvailable)
            throw new InvalidOperationException(UnavailableReason);

        string[] preferred = languageId switch
        {
            1 => ["Yu Gothic", "Meiryo", "MS Gothic", "Noto Sans CJK JP"],
            8 => ["Malgun Gothic", "Gulim", "Noto Sans CJK KR"],
            9 => ["Microsoft YaHei", "SimHei", "SimSun", "Noto Sans CJK SC"],
            10 => ["Microsoft JhengHei", "MingLiU", "PMingLiU", "Noto Sans CJK TC"],
            _ => ["Lato", "Segoe UI", "Arial"],
        };
        string[] fallbacks =
        [
            "Lato", "Segoe UI", "Arial",
            "Microsoft YaHei", "SimHei", "SimSun", "Microsoft JhengHei", "MingLiU",
            "Yu Gothic", "Meiryo", "MS Gothic", "Malgun Gothic", "Gulim",
            "Noto Sans CJK SC", "Noto Sans CJK TC", "Noto Sans CJK JP", "Noto Sans CJK KR",
            "Segoe UI Symbol", "Segoe UI Emoji", "Noto Sans Symbols 2", "Noto Emoji",
        ];
        var available = AvailableFontFamilies.Value;
        return preferred.Concat(fallbacks)
            .Where(available.Contains)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (bool Available, string? Reason) Probe()
    {
        bool available;
        string? reason;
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

            available = true;
            reason = null;
            log.AppendLine("[OK] QuestPDF initialized successfully!");
        }
        catch (TypeInitializationException ex)
        {
            available = false;
            reason = $"QuestPDF native library initialization failed: {ex.InnerException?.Message ?? ex.Message}";
            log.AppendLine($"[ERROR] TypeInitializationException: {ex.InnerException?.Message ?? ex.Message}");
            if (ex.InnerException?.InnerException != null)
                log.AppendLine($"[ERROR] Inner.Inner: {ex.InnerException.InnerException.Message}");
            LogCosturaWarning(log);
        }
        catch (DllNotFoundException ex)
        {
            available = false;
            reason = $"QuestPDF native library not found: {ex.Message}";
            log.AppendLine($"[ERROR] DllNotFoundException: {ex.Message}");
            LogCosturaWarning(log);
        }
        catch (Exception ex)
        {
            available = false;
            reason = $"QuestPDF unavailable: {ex.GetType().Name}: {ex.Message}";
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
        return (available, reason);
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
        // QuestPDF 2026.9 disables system fonts by default.
        QuestPDF.Settings.UseSystemFonts = true;
        QuestPDF.Settings.ThrowOnMissingFontFamilies = true;
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = true;
    }
}
