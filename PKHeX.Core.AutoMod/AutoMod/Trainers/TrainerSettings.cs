using System;
using System.IO;
using System.Linq;
using System.Threading;
using static PKHeX.Core.EntityContext;
namespace PKHeX.Core.AutoMod;

/// <summary>
/// Logic to load <see cref="ITrainerInfo"/> from a saved text file.
/// </summary>

/// <summary>
/// 提供从磁盘文本/PKM 数据加载并检索训练家信息（ITrainerInfo）的静态工具类。
/// 该类负责扫描 `trainers` 目录、注册可用的训练家样本，并根据请求的世代/版本/语言返回最合适的训练家数据或回退默认值。
/// </summary>
public static class TrainerSettings
{
    /// <summary>
    /// 当前进程可执行文件路径（若不可用则为空字符串）。
    /// </summary>
    private static readonly string ProcessPath = Environment.ProcessPath ?? string.Empty;

    /// <summary>
    /// 内部训练家数据库，用于存储从磁盘加载或程序注册的训练家信息样本。
    /// </summary>
    private static readonly TrainerDatabase Database = new();
    private static readonly object DatabaseLock = new();
    private sealed record TrainerSnapshot(TrainerDatabase Database, string OT, ushort TID, ushort SID);
    private static readonly AsyncLocal<TrainerSnapshot?> ActiveSnapshot = new();

    // Capture only trainer information (not mutable live save references).
    // The owning editor must exclude concurrent mutations of registered saves.
    internal static IDisposable EnterReadSnapshot() => new SnapshotScope();

    private sealed class SnapshotScope : IDisposable
    {
        private readonly TrainerSnapshot? previous = ActiveSnapshot.Value;
        private bool disposed;

        internal SnapshotScope()
        {
            if (previous is not null) return;
            var copy = new TrainerDatabase();
            lock (DatabaseLock)
            {
                foreach (var version in Enum.GetValues<GameVersion>().Distinct())
                    foreach (var info in Database.GetTrainers(version))
                        copy.RegisterCopy(info);
                ActiveSnapshot.Value = new(copy, DefaultOT, DefaultTID16, DefaultSID16);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ActiveSnapshot.Value = previous;
        }
    }

    private static ITrainerInfo? Lookup(Func<TrainerDatabase, ITrainerInfo?> lookup)
    {
        if (ActiveSnapshot.Value is { } snapshot)
        {
            var info = lookup(snapshot.Database);
            // Never hand the invocation's stored reference to mutable generator code.
            return info is null ? null : new SimpleTrainerInfo(info);
        }
        lock (DatabaseLock) return lookup(Database);
    }

    /// <summary>
    /// 默认查找训练家数据的子目录路径（基于可执行文件目录下的 `trainers` 文件夹）。
    /// </summary>
    private static readonly string TrainerPath = Path.Combine(Path.GetDirectoryName(ProcessPath) ?? string.Empty , "trainers");

    /// <summary>
    /// 用作世代 9 的默认回退训练家信息示例（使用 GameVersion.VL）。
    /// </summary>
    private static readonly SimpleTrainerInfo DefaultFallback9 = new(GameVersion.VL) { Generation = 9 };

    /// <summary>
    /// 用作世代 8 的默认回退训练家信息示例（使用 GameVersion.SW）。
    /// </summary>
    private static readonly SimpleTrainerInfo DefaultFallback8 = new(GameVersion.SW) { Generation = 8 };

    /// <summary>
    /// 用作世代 7 的默认回退训练家信息示例（使用 GameVersion.UM）。
    /// </summary>
    private static readonly SimpleTrainerInfo DefaultFallback7 = new(GameVersion.UM) { Generation = 7 };

    /// <summary>
    /// 被视为“特殊/边缘”版本的版本集合（例如分支或复刻版），用于决定回退策略。
    /// </summary>
    private static ReadOnlySpan<GameVersion> FringeVersions =>
    [
        GameVersion.GG,
        GameVersion.BDSP,
        GameVersion.PLA,
    ];

    /// <summary>
    /// 默认的训练家名字（OT），当没有找到合适训练家样本时使用。
    /// </summary>
    public static string DefaultOT { get; set; } = "ALM";
    
    /// <summary>
    /// 默认的训练家 TID（低 16 位）。
    /// </summary>
    public static ushort DefaultTID16 { get; set; } = 54321; // reverse of PKHeX defaults
    
    /// <summary>
    /// 默认的训练家 SID（高 16 位）。
    /// </summary>
    public static ushort DefaultSID16 { get; set; } = 12345; // reverse of PKHeX defaults

    /// <summary>
    /// 根据指定世代（gen）与可选语言构建或返回默认的回退训练家信息。
    /// </summary>
    /// <param name="gen">请求的宝可梦所属世代（byte）。</param>
    /// <param name="lang">可选的语言标识（LanguageID）。若提供则返回语言匹配的实例。</param>
    /// <returns>返回一个实现了 <see cref="ITrainerInfo"/> 的回退训练家实例。</returns>
    public static ITrainerInfo DefaultFallback(EntityContext gen = Gen8, LanguageID? lang = null)
    {
        var fallback = gen > Gen8 ? DefaultFallback9 : gen > Gen7 ? DefaultFallback8 : DefaultFallback7;
        return lang == null
            ? ActiveSnapshot.Value is null ? fallback : new SimpleTrainerInfo(fallback)
            : new SimpleTrainerInfo(fallback.Version) { Language = (int)lang };
    }

    /// <summary>
    /// 根据指定的游戏版本（<see cref="GameVersion"/>）与可选语言构造默认回退训练家信息。
    /// 若提供的版本不是有效的已保存版本，则会从可用版本列表中选择包含该版本的首个版本。
    /// </summary>
    /// <param name="ver">请求的目标游戏版本。</param>
    /// <param name="lang">可选的语言标识（LanguageID）。</param>
    /// <returns>返回一个实现了 <see cref="ITrainerInfo"/> 的回退训练家实例，包含默认 OT、TID 与 SID。</returns>
    public static ITrainerInfo DefaultFallback(GameVersion ver, LanguageID? lang = null)
    {
        if (!ver.IsValidSavedVersion())
            ver = GameUtil.GameVersions.First(z => ver.Contains(z));

        var ctx = ver.Context;
        var snapshot = ActiveSnapshot.Value;
        string ot = snapshot?.OT ?? DefaultOT;
        ushort tid = snapshot?.TID ?? DefaultTID16;
        ushort sid = snapshot?.SID ?? DefaultSID16;
        var fallback = lang == null ? new SimpleTrainerInfo(ver) { Context = ctx, OT = ot, TID16 = tid, SID16 = sid } : new SimpleTrainerInfo(ver) { Language = (int)lang, Context = ctx, OT = ot, TID16 = tid, SID16 = sid };
        return fallback;
    }

    /// <summary>
    /// 静态构造器：在类型首次被访问时尝试从默认 `TrainerPath` 加载训练家数据库。
    /// </summary>
    static TrainerSettings() => LoadTrainerDatabaseFromPath(TrainerPath);

    /// <summary>
    /// Loads possible <see cref="PKM"/> data from the path, and registers them to the <see cref="Database"/>.
    /// </summary>
    
    /// <summary>
    /// 从指定路径加载可能的训练家（PKM）文件并将其注册到内部数据库中。
    /// 支持递归枚举子目录中的文件。
    /// </summary>
    /// <param name="path">要扫描的目录路径。</param>
    public static void LoadTrainerDatabaseFromPath(string path)
    {
        if (!Directory.Exists(path))
            return;

        var files = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories);
        var pk = BoxUtil.GetPKMsFromPaths(files, EntityContext.None);
        foreach (var f in pk)
            lock (DatabaseLock) Database.RegisterCopy(f);
    }

    /// <summary>
    /// Gets a possible Trainer Data for the requested <see cref="generation"/>.
    /// </summary>
    /// <param name="generation">Generation of origin requested.</param>
    /// <param name="ver"></param>
    /// <param name="fallback">Fallback trainer data if no new parent is found.</param>
    /// <param name="lang">Language to request for</param>
    /// <returns>Parent trainer data that originates from the <see cref="PKM.Version"/>. If none found, will return the <see cref="fallback"/>.</returns>
    /// <summary>
    /// 获取指定 <paramref name="generation"/> 的可用训练家数据（优先返回数据库中匹配的条目）。
    /// 若未找到匹配项，则返回指定的 <paramref name="fallback"/>（若提供）或默认回退值。
    /// </summary>
    /// <param name="generation">请求的训练家来源世代。</param>
    /// <param name="ver">可选的游戏版本提示（默认为 <see cref="GameVersion.Any"/>）。</param>
    /// <param name="fallback">可选的回退训练家实例；若为 null 则使用内部默认回退策略。</param>
    /// <param name="lang">可选的语言首选项；若提供则尝试匹配语言。</param>
    /// <returns>
    /// 返回一个实现了 <see cref="ITrainerInfo"/> 的训练家数据，来源于匹配的 <see cref="PKM.Version"/>。
    /// 若未找到匹配项，则按照回退策略返回合适的默认训练家数据。
    /// </returns>
    public static ITrainerInfo GetSavedTrainerData(EntityContext ctx, GameVersion ver = GameVersion.Any, ITrainerInfo? fallback = null, LanguageID? lang = null)
    {
        bool isSpecialVersion = IsSpecialVersion(ver);
        var trainer = Lookup(db => db.GetTrainerFromContext(ctx, lang));
        if (trainer is not null)
            return trainer;

        if (fallback == null)
            return isSpecialVersion ? DefaultFallback(ver, lang) : DefaultFallback(ctx, lang);

        if (lang == null)
            return fallback;

        return lang == (LanguageID)fallback.Language ? fallback : isSpecialVersion ? DefaultFallback(ver, lang) : DefaultFallback(ctx, lang);
    }

    
    /// <summary>
    /// 判断指定的游戏版本是否属于“特殊/边缘”版本集合（用于回退决策）。
    /// </summary>
    /// <param name="ver">要检查的游戏版本。</param>
    /// <returns>若为特殊版本则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
    private static bool IsSpecialVersion(GameVersion ver)
    {
        foreach (var fringe in FringeVersions)
        {
            if (fringe.Contains(ver))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Gets a possible Trainer Data for the requested <see cref="version"/>.
    /// </summary>
    /// <param name="version">Version of origin requested.</param>
    /// <param name="lang">Language to request for</param>
    /// <returns>Parent trainer data that originates from the <see cref="PKM.Version"/>. If none found, will return the <see cref="DefaultFallback(GameVersion, LanguageID?)"/>.</returns>
    public static ITrainerInfo GetSavedTrainerData(GameVersion version, LanguageID? lang = null)
    {
        var byVer = Lookup(db => db.GetTrainer(version, lang));
        return byVer ?? DefaultFallback(version, lang);
    }

    /// <summary>
    /// Gets a possible Trainer Data for the provided <see cref="pk"/>.
    /// </summary>
    /// <param name="pk">Pokémon that will receive the trainer details.</param>
    /// <param name="lang">Language to request for</param>
    /// <returns>Parent trainer data that originates from the <see cref="PKM.Version"/>. If none found, will return the <see cref="DefaultFallback(GameVersion, LanguageID?)"/>.</returns>
    public static ITrainerInfo GetSavedTrainerData(PKM pk, LanguageID? lang = null)
    {
        return GetSavedTrainerData(pk.Version, lang);
    }

    /// <summary>
    /// Registers the Trainer Data to the <see cref="Database"/>.
    /// </summary>
    /// <param name="tr">Trainer Data</param>
    public static void Register(ITrainerInfo tr) { lock (DatabaseLock) Database.Register(tr); }

    /// <summary>
    /// Clears the Trainer Data in the <see cref="Database"/>.
    /// </summary>
    public static void Clear() { lock (DatabaseLock) Database.Clear(); }
}
