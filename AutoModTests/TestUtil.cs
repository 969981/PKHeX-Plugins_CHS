using System;
using System.IO;
using System.Linq;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using System.Threading;

namespace AutoModTests;

public static class TestUtil
{
    static TestUtil() => InitializePKHeXEnvironment();

    private static bool Initialized;

    private static readonly Lock _lock = new();
    private static readonly EncounterTypeGroup[] DefaultEncounterPriority = EncounterMovesetGenerator.PriorityList.ToArray();

    /// <summary>
    /// Initializes the PKHeX environment for testing purposes.
    /// 初始化用于测试的 PKHeX 环境。
    /// </summary>
    public static void InitializePKHeXEnvironment()
    {
        lock (_lock)
        {
            if (Initialized)
                return;

            EncounterEvent.RefreshMGDB();
            Legalizer.EnableEasterEggs = false;
            APILegality.SetAllLegalRibbons = false;
            APILegality.MatchRequestedBuild = true;
            APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.AllowMintAdjusted;
            APILegality.MatchRequestedEVs = true;
            APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.StrictRequestedIVs;
            APILegality.Timeout = 99999;
            APILegality.GameVersionPriority = GameVersionPriorityType.NewestFirst;
            ParseSettings.Settings.Handler.CheckActiveHandler = false;
            ParseSettings.Settings.HOMETransfer.HOMETransferTrackerNotPresent = Severity.Fishy;
            ParseSettings.Settings.Nickname.SetAllTo(new NicknameRestriction { NicknamedTrade = Severity.Fishy, NicknamedMysteryGift = Severity.Fishy });
            Initialized = true;
        }
    }

    /// <summary>
    /// Restores the shared AutoMod settings used by tests that depend on a clean process-wide baseline.
    /// 恢复依赖干净进程级基线的测试所使用的共享 AutoMod 配置。
    /// </summary>
    public static void ResetMutableSettings()
    {
        InitializePKHeXEnvironment();
        APILegality.UseTrainerData = true;
        APILegality.SetMatchingBalls = true;
        APILegality.ForceSpecifiedBall = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.MatchRequestedBuild = true;
        APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.AllowMintAdjusted;
        APILegality.MatchRequestedEVs = true;
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.StrictRequestedIVs;
        APILegality.UseCompetitiveMarkings = false;
        APILegality.UseMarkings = true;
        APILegality.EnableDevMode = false;
        APILegality.LatestAllowedVersion = "0.0.0.0";
        APILegality.GameVersionPriority = GameVersionPriorityType.NewestFirst;
        APILegality.PriorityOrder = [];
        APILegality.SetBattleVersion = false;
        APILegality.AllowTrainerOverride = false;
        APILegality.AllowBatchCommands = true;
        APILegality.ForceLevel100for50 = true;
        APILegality.ExportFormat = BattleTemplateDisplayStyle.Showdown;
        APILegality.RandTypes = [];
        APILegality.Timeout = 99999;
        EncounterMovesetGenerator.PriorityList = [.. DefaultEncounterPriority];
        TrainerSettings.DefaultOT = "ALM";
        TrainerSettings.DefaultTID16 = 54321;
        TrainerSettings.DefaultSID16 = 12345;
        Legalizer.EnableEasterEggs = false;
        LegalEdits.ReplaceBallPrefixLA = false;
    }

    /// <summary>
    /// Gets the full path to a specific test folder within the AutoModTests directory.
    /// 获取 AutoModTests 目录下特定测试文件夹的完整路径。
    /// </summary>
    /// <param name="name">The name of the folder to retrieve. / 要获取的文件夹名称。</param>
    /// <returns>The full path to the requested test folder. / 请求的测试文件夹的完整路径。</returns>
    public static string GetTestFolder(string name)
    {
        // Check if the folder exists in the current execution directory (e.g. TempBuild)
        var local = Path.Combine(AppContext.BaseDirectory, name);
        if (Directory.Exists(local))
            return local;

        var folder = Directory.GetCurrentDirectory();
        while (!folder.EndsWith(nameof(AutoModTests)))
        {
            var dir = Directory.GetParent(folder) ?? throw new DirectoryNotFoundException($"Unable to find a directory named {nameof(AutoModTests)}.");
            folder = dir.FullName;
        }
        return Path.Combine(folder, name);
    }
}
