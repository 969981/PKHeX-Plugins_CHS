using System;
using System.Diagnostics;
using System.Reflection;

namespace PKHeX.Core.AutoMod;


/// <summary>
/// 提供与插件/核心程序集版本相关的实用功能与检查。
/// 用于获取当前已加载程序集的版本、查询最新核心版本，并判断插件与核心之间是否存在版本不匹配情况。
/// </summary>
public static class ALMVersion
{
    /// <summary>
    /// 当前应用域中已加载的程序集集合，用于在运行时查找特定程序集以获取其版本信息。
    /// </summary>
    private static readonly Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
    
    /// <summary>
    /// 聚合的程序集版本信息实例，包含插件（AutoMod）与核心（PKHeX）的当前及最新版本信息。
    /// </summary>
    public static readonly AssemblyVersions Versions = new();
    
    /// <summary>
    /// 封装有关相关程序集版本的只读视图。
    /// </summary>
    public record AssemblyVersions
    {
        /// <summary>
        /// 当前已加载的 AutoMod 程序集（`PKHeX.Core.AutoMod`）的版本；找不到程序集时为 <c>null</c>。
        /// </summary>
        public readonly Version? AlmVersionCurrent = GetCurrentVersion("PKHeX.Core.AutoMod");

        /// <summary>
        /// 当前已加载的核心程序集（`PKHeX.Core`）的版本；找不到程序集时为 <c>null</c>。
        /// </summary>
        public readonly Version? CoreVersionCurrent = GetCurrentVersion("PKHeX.Core");
        
        /// <summary>
        /// 从更新工具获取到的最新核心版本（可能为 <c>null</c>，例如在网络或查询失败时）。
        /// </summary>
        public readonly Version? CoreVersionLatest = GetLatestCoreVersion();
    }

    /// <summary>
    /// Checks for plugin mismatch. If "EnableDevMode" is enabled it will allow a user to skip update warnings until the next release. Will otherwise check plugin mismatch for current versions.
    /// </summary>
    /// <returns>True if a plugin mismatch is found. False if any of the versions are null or no mismatch found.</returns>
    
    /// <summary>
    /// 检查插件与核心之间是否存在版本不匹配。
    /// 若启用了开发模式（APILegality.EnableDevMode），则会允许在次要更新前跳过警告；否则检查当前已加载核心版本是否高于插件版本以判定不匹配。
    /// </summary>
    /// <returns>如果检测到不匹配则返回 <c>true</c>；若任一版本信息不可用或未检测到不匹配则返回 <c>false</c>。</returns>
    public static bool GetIsMismatch() => GetIsMismatch(currentCore: Versions.CoreVersionCurrent, currentALM: Versions.AlmVersionCurrent, latestCore: Versions.CoreVersionLatest);

    /// <summary>
    /// 基于提供的版本信息判断是否存在插件/核心不匹配的情况。
    /// 判断逻辑：
    /// - 若任一传入版本为 <c>null</c> 则视为无法判断并返回 <c>false</c>。
    /// - 当启用开发模式且最新核心版本高于允许的最新版本并且最新核心版本也高于当前核心版本时，视为不匹配（允许跳过直到下一个发布）。
    /// - 当未启用开发模式且当前核心版本高于插件版本时，视为不匹配。
    /// </summary>
    /// <param name="currentCore">当前已加载的核心程序集版本（可能为 <c>null</c>）。</param>
    /// <param name="currentALM">当前已加载的 AutoMod（插件）程序集版本（可能为 <c>null</c>）。</param>
    /// <param name="latestCore">从远端或更新工具获取到的最新核心版本（可能为 <c>null</c>）。</param>
    /// <returns>若判断为不匹配则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
    public static bool GetIsMismatch(Version? currentCore, Version? currentALM, Version? latestCore)
    {
        if (currentCore is null || currentALM is null || latestCore is null)
            return false;

        var latestAllowed = new Version(APILegality.LatestAllowedVersion);
        return (APILegality.EnableDevMode && (latestCore > latestAllowed) && (latestCore > currentCore)) || (!APILegality.EnableDevMode && (currentCore > currentALM));
    }

    /// <summary>
    /// Gets the current version of the specified assembly.
    /// </summary>
    /// <returns>A version representing the current version of the specified assembly, or null if the assembly cannot be found or has no version available.</returns>
    
    /// <summary>
    /// 获取指定程序集名称在当前应用域中已加载程序集的版本信息。
    /// </summary>
    /// <param name="assemblyName">要查找的程序集名称（不含文件扩展名）。</param>
    /// <returns>找到则返回该程序集的 <see cref="Version"/>；找不到则返回 <c>null</c>。</returns>
    private static Version? GetCurrentVersion(string assemblyName)
    {
        var assembly = Array.Find(assemblies, x => x.GetName().Name == assemblyName);
        return assembly?.GetName().Version;
    }

    /// <summary>
    /// 通过更新工具尝试获取最新的 PKHeX 核心版本。
    /// 在发生异常（例如网络或解析错误）时写入调试输出并返回 <c>null</c>。
    /// </summary>
    /// <returns>返回最新核心版本的 <see cref="Version"/>，或在失败时返回 <c>null</c>。</returns>
    private static Version? GetLatestCoreVersion()
    {
        try
        {
            return UpdateUtil.GetLatestPKHeXVersion();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex.Message);
            return null;
        }
    }
}
