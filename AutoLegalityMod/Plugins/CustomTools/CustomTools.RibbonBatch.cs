using System;
using static PKHeX.Core.RibbonIndex;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

public partial class CustomTools
{
    internal readonly record struct RibbonBatchOptions(
        bool MaximizeRibbonPrerequisites,
        bool SetBattleVersionForSWSH,
        bool ResetCurrentMovesForBattleVersion);

    internal readonly record struct FriendshipAffectionState(
        byte OriginalTrainerFriendship,
        byte HandlingTrainerFriendship,
        byte? OriginalTrainerAffection,
        byte? HandlingTrainerAffection);

    internal readonly record struct ContestStatsState(
        bool HasContestStats,
        byte ContestCool,
        byte ContestBeauty,
        byte ContestCute,
        byte ContestSmart,
        byte ContestTough,
        byte ContestSheen);

    internal readonly record struct SuperTrainingState(
        bool HasSuperTraining,
        uint SuperTrainBitFlags,
        bool SecretSuperTrainingUnlocked,
        bool SuperTrainSupremelyTrained,
        ushort DistTrainBitFlags);

    internal static RibbonBatchOptions GetRibbonBatchOptionsFromSettings(PluginSettings settings, SaveFile sav, bool forcePrerequisites)
    {
        var maximizePrerequisites = forcePrerequisites || settings.RibbonBatchMaximizePrerequisitesByDefault;
        var setBattleVersionForSWSH = sav.Version is GameVersion.SW or GameVersion.SH && settings.RibbonBatchSetBattleVersionForSWSHByDefault;
        var resetCurrentMovesForBattleVersion = setBattleVersionForSWSH && settings.RibbonBatchResetMovesForBattleVersionByDefault;
        return new RibbonBatchOptions(maximizePrerequisites, setBattleVersionForSWSH, resetCurrentMovesForBattleVersion);
    }

    internal static bool ShouldUseSavedRibbonBatchDefaults(PluginSettings settings, bool shiftPressed) =>
        settings.RibbonBatchUseSavedDefaults && !shiftPressed;

    internal static string DescribeRibbonBatchOptions(RibbonBatchOptions options)
    {
        var lines = options.MaximizeRibbonPrerequisites
            ? "前置条件：按设置自动补齐"
            : "前置条件：不自动补齐";

        if (!options.SetBattleVersionForSWSH)
            return lines + "\n剑盾 BattleVersion：不处理";

        return lines + "\n剑盾 BattleVersion：按设置自动处理" +
               (options.ResetCurrentMovesForBattleVersion
                   ? "\n技能处理：会同步洗技能"
                   : "\n技能处理：不动当前技能");
    }

    private RibbonBatchOptions? PromptRibbonBatchOptions(SaveFile sav, bool forcePrerequisites)
    {
        bool shiftPressed = (Control.ModifierKeys & Keys.Shift) == Keys.Shift;
        if (ShouldUseSavedRibbonBatchDefaults(AutoModPlugin._settings, shiftPressed))
            return GetRibbonBatchOptionsFromSettings(AutoModPlugin._settings, sav, forcePrerequisites);

        bool maximizePrerequisites = forcePrerequisites;
        if (!forcePrerequisites)
        {
            var prerequisitePrompt = WinFormsUtil.Prompt(
                MessageBoxButtons.YesNoCancel,
                "是否同时补齐缎带前置条件？",
                "推荐选择“是”：会尽量补齐亲密度、友好度、华丽大赛属性，以及第六世代超级锻炼，帮助补出更多本来就合法但当前缺前置条件的缎带。",
                "选择“否”则只在不动这些前置状态的情况下补当前可直接判定的合法缎带。");

            if (prerequisitePrompt == DialogResult.Cancel)
                return null;

            maximizePrerequisites = prerequisitePrompt == DialogResult.Yes;
        }

        bool setBattleVersionForSWSH = false;
        bool resetCurrentMovesForBattleVersion = false;
        if (sav.Version is GameVersion.SW or GameVersion.SH)
        {
            var battleVersionPrompt = WinFormsUtil.Prompt(
                MessageBoxButtons.YesNoCancel,
                "当前存档是《剑 / 盾》。是否为可转入剑盾的前代宝可梦设置对战版本（BattleVersion）？",
                "推荐选择“是”：这样在满足条件时，才有机会补齐需要对战就绪状态的大师级缎带。",
                "选择“否”则完全不处理剑盾对战版本。");

            if (battleVersionPrompt == DialogResult.Cancel)
                return null;

            setBattleVersionForSWSH = battleVersionPrompt == DialogResult.Yes;
            if (setBattleVersionForSWSH)
            {
                var resetMovesPrompt = WinFormsUtil.Prompt(
                    MessageBoxButtons.YesNoCancel,
                    "是否同时清洗当前技能为剑盾对战就绪状态？",
                    "选择“是”：会重置当前技能与重学技能到剑盾对战就绪状态，更利于前代 3DS 宝可梦补齐相关缎带。",
                    "选择“否”：只尝试设置 BattleVersion，不改当前技能；如果现有技能在剑盾下不满足对战就绪，相关缎带可能仍无法补齐。");

                if (resetMovesPrompt == DialogResult.Cancel)
                    return null;

                resetCurrentMovesForBattleVersion = resetMovesPrompt == DialogResult.Yes;
            }
        }

        return new RibbonBatchOptions(maximizePrerequisites, setBattleVersionForSWSH, resetCurrentMovesForBattleVersion);
    }

    internal static PKM ApplyRibbonBatchProfile(PKM source, SaveFile sav, RibbonBatchOptions options)
    {
        var pk = source.Clone();

        if (options.MaximizeRibbonPrerequisites)
            ApplyMaxRibbonPrerequisites(pk);

        if (options.SetBattleVersionForSWSH)
            pk = TryApplyBattleVersionForSWSH(pk, sav, options.ResetCurrentMovesForBattleVersion);

        ApplySuggestedLegalRibbons(pk);
        if (pk.Data.SequenceEqual(source.Data))
            return source;

        pk.Heal();
        pk.RefreshChecksum();
        return FinalLegalityValidator.IsAccepted(pk) ? pk : source;
    }

    // Both ribbon menus use the same protected-slot and actual-change policy.
    internal static int ApplyRibbonProfileToBoxes(SaveFile sav, RibbonBatchOptions options)
    {
        int changed = 0;
        for (int box = 0; box < sav.BoxCount; box++)
        {
            var data = sav.GetBoxData(box);
            for (int slot = 0; slot < data.Length; slot++)
            {
                int index = box * sav.BoxSlotCount + slot;
                var source = data[slot];
                if (source.Species == 0 || sav.IsBoxSlotOverwriteProtected(index))
                    continue;
                var candidate = ApplyRibbonBatchProfile(source, sav, options);
                if (ReferenceEquals(candidate, source) || sav.IsBoxSlotOverwriteProtected(index))
                    continue;
                sav.SetBoxSlotAtIndex(candidate, box, slot);
                changed++;
            }
        }
        return changed;
    }

    internal static void ApplyMaxRibbonPrerequisites(PKM pk)
    {
        // With a valid starting point each accepted stage maintains the same
        // invariant; there is no need to re-analyze the input to every stage.
        bool originalValid = new LegalityAnalysis(pk).Valid;
        TryApplyWithRevert(pk, originalValid, CaptureFriendshipAffectionState, ApplyMaxFriendshipAffection, RestoreFriendshipAffection);
        if (pk is IContestStats)
            TryApplyWithRevert(pk, originalValid, CaptureContestStatsState, ApplyMaxContestStats, RestoreContestStats);
        if (pk is ISuperTrain)
            TryApplyWithRevert(pk, originalValid, CaptureSuperTrainingState, ApplyMaxSuperTraining, RestoreSuperTraining);
    }

    internal static void ApplyMaxFriendshipAffection(PKM pk)
    {
        pk.OriginalTrainerFriendship = byte.MaxValue;

        try { pk.HandlingTrainerFriendship = byte.MaxValue; }
        catch
        {
            // Some formats expose the property but do not support writing it.
        }

        if (pk is IAffection affection)
        {
            affection.OriginalTrainerAffection = byte.MaxValue;
            affection.HandlingTrainerAffection = byte.MaxValue;
        }
    }

    internal static void ApplyMaxContestStats(PKM pk)
    {
        if (pk is not IContestStats contest)
            return;

        contest.ContestCool = byte.MaxValue;
        contest.ContestBeauty = byte.MaxValue;
        contest.ContestCute = byte.MaxValue;
        contest.ContestSmart = byte.MaxValue;
        contest.ContestTough = byte.MaxValue;
        contest.ContestSheen = byte.MaxValue;
    }

    internal static void ApplyMaxSuperTraining(PKM pk)
    {
        if (pk is not ISuperTrain train)
            return;

        train.SuperTrainBitFlags = RibbonRules.SetSuperTrainSupremelyTrained(train.SuperTrainBitFlags);
        train.SecretSuperTrainingUnlocked = true;
        train.SuperTrainSupremelyTrained = true;

        if (pk is not ISuperTrainRegimen regimen)
            return;

        regimen.SuperTrain1_HP = true;
        regimen.SuperTrain1_ATK = true;
        regimen.SuperTrain1_DEF = true;
        regimen.SuperTrain1_SPA = true;
        regimen.SuperTrain1_SPD = true;
        regimen.SuperTrain1_SPE = true;
        regimen.SuperTrain2_HP = true;
        regimen.SuperTrain2_ATK = true;
        regimen.SuperTrain2_DEF = true;
        regimen.SuperTrain2_SPA = true;
        regimen.SuperTrain2_SPD = true;
        regimen.SuperTrain2_SPE = true;
        regimen.SuperTrain3_HP = true;
        regimen.SuperTrain3_ATK = true;
        regimen.SuperTrain3_DEF = true;
        regimen.SuperTrain3_SPA = true;
        regimen.SuperTrain3_SPD = true;
        regimen.SuperTrain3_SPE = true;
        regimen.SuperTrain4_1 = true;
        regimen.SuperTrain5_1 = true;
        regimen.SuperTrain5_2 = true;
        regimen.SuperTrain5_3 = true;
        regimen.SuperTrain5_4 = true;
        regimen.SuperTrain6_1 = true;
        regimen.SuperTrain6_2 = true;
        regimen.SuperTrain6_3 = true;
        regimen.SuperTrain7_1 = true;
        regimen.SuperTrain7_2 = true;
        regimen.SuperTrain7_3 = true;
        regimen.SuperTrain8_1 = true;
    }

    internal static GameVersion GetTargetBattleVersion(GameVersion saveVersion) =>
        saveVersion == GameVersion.SH ? GameVersion.SH : GameVersion.SW;

    private static PKM TryApplyBattleVersionForSWSH(PKM source, SaveFile sav, bool resetCurrentMoves)
    {
        if (sav.Version is not (GameVersion.SW or GameVersion.SH))
            return source;

        if (source is not PK8 { SWSH: false } pk8)
            return source;

        var legalityBefore = new LegalityAnalysis(source);
        if (!legalityBefore.Valid)
            return source;

        var snapshot = source.Clone();
        var targetBattleVersion = GetTargetBattleVersion(sav.Version);

        if (resetCurrentMoves)
        {
            ((IBattleVersion)pk8).AdaptToBattleVersion(pk8, targetBattleVersion);
        }
        else
        {
            pk8.ClearRelearnMoves();
            pk8.BattleVersion = targetBattleVersion;
        }

        return new LegalityAnalysis(source).Valid ? source : snapshot;
    }

    private static void ApplySuggestedLegalRibbons(PKM pk)
    {
        var la = new LegalityAnalysis(pk);
        if (!la.Parsed || la.EncounterMatch is EncounterInvalid)
            return;

        // Core exposes an overload that reuses the parsed encounter and history.
        RibbonApplicator.SetAllValidRibbons(la);
        TryApplyRandomLegalMark(pk, la.EncounterMatch);
    }

    private static void TryApplyRandomLegalMark(PKM pk, IEncounterTemplate enc)
    {
        if (pk is not (PK8 or PK9) || pk.Species == (int)Species.Shedinja || pk.IsEgg ||
            GetAppliedEncounterMarkCount(pk) != 0)
            return;

        var set = new ShowdownSet(pk);
        if (pk is PK8 { Species: not (int)Species.Shedinja } pk8 && pk8.TryGetRandomValidMark(set, enc, out var mark8))
        {
            TryApplyMarkWithLegalityRecheck(pk8, mark8);
            return;
        }

        if (pk is PK9 { Species: not (int)Species.Shedinja } pk9 && pk9.TryGetRandomValidMark(set, enc, out var mark9))
            TryApplyMarkWithLegalityRecheck(pk9, mark9);
    }

    private static void TryApplyMarkWithLegalityRecheck(PKM pk, RibbonIndex mark)
    {
        if (pk is not IRibbonIndex ribbons)
            return;

        var clone = pk.Clone();
        if (clone is not IRibbonIndex cloneRibbons)
            return;

        cloneRibbons.SetRibbonIndex(mark, true);
        if (!new LegalityAnalysis(clone).Valid)
            return;

        ribbons.SetRibbonIndex(mark, true);
    }

    private static int GetAppliedEncounterMarkCount(PKM pk)
    {
        if (pk is not IRibbonIndex ribbons)
            return 0;

        int count = 0;
        for (var mark = MarkLunchtime; mark <= MarkSlump; mark++)
        {
            if (ribbons.GetRibbon((int)mark))
                count++;
        }

        return count;
    }

    private static void TryApplyWithRevert<TState>(PKM pk, bool originalValid, Func<PKM, TState> capture, Action<PKM> apply, Action<PKM, TState> restore)
        where TState : struct, IEquatable<TState>
    {
        var state = capture(pk);
        apply(pk);
        if (state.Equals(capture(pk)))
            return;

        if (originalValid && !new LegalityAnalysis(pk).Valid)
            restore(pk, state);
    }

    private static FriendshipAffectionState CaptureFriendshipAffectionState(PKM pk)
    {
        byte? otAffection = null;
        byte? htAffection = null;
        if (pk is IAffection affection)
        {
            otAffection = affection.OriginalTrainerAffection;
            htAffection = affection.HandlingTrainerAffection;
        }

        return new FriendshipAffectionState(
            pk.OriginalTrainerFriendship,
            pk.HandlingTrainerFriendship,
            otAffection,
            htAffection);
    }

    private static void RestoreFriendshipAffection(PKM pk, FriendshipAffectionState state)
    {
        pk.OriginalTrainerFriendship = state.OriginalTrainerFriendship;

        try { pk.HandlingTrainerFriendship = state.HandlingTrainerFriendship; }
        catch
        {
            // Ignore unsupported formats.
        }

        if (pk is IAffection affection)
        {
            affection.OriginalTrainerAffection = state.OriginalTrainerAffection ?? 0;
            affection.HandlingTrainerAffection = state.HandlingTrainerAffection ?? 0;
        }
    }

    private static ContestStatsState CaptureContestStatsState(PKM pk)
    {
        if (pk is not IContestStats contest)
            return default;

        return new ContestStatsState(
            true,
            contest.ContestCool,
            contest.ContestBeauty,
            contest.ContestCute,
            contest.ContestSmart,
            contest.ContestTough,
            contest.ContestSheen);
    }

    private static void RestoreContestStats(PKM pk, ContestStatsState state)
    {
        if (!state.HasContestStats || pk is not IContestStats contest)
            return;

        contest.ContestCool = state.ContestCool;
        contest.ContestBeauty = state.ContestBeauty;
        contest.ContestCute = state.ContestCute;
        contest.ContestSmart = state.ContestSmart;
        contest.ContestTough = state.ContestTough;
        contest.ContestSheen = state.ContestSheen;
    }

    private static SuperTrainingState CaptureSuperTrainingState(PKM pk)
    {
        if (pk is not ISuperTrain train)
            return default;

        return new SuperTrainingState(
            true,
            train.SuperTrainBitFlags,
            train.SecretSuperTrainingUnlocked,
            train.SuperTrainSupremelyTrained,
            train.DistTrainBitFlags);
    }

    private static void RestoreSuperTraining(PKM pk, SuperTrainingState state)
    {
        if (!state.HasSuperTraining || pk is not ISuperTrain train)
            return;

        train.SuperTrainBitFlags = state.SuperTrainBitFlags;
        train.SecretSuperTrainingUnlocked = state.SecretSuperTrainingUnlocked;
        train.SuperTrainSupremelyTrained = state.SuperTrainSupremelyTrained;
        train.DistTrainBitFlags = state.DistTrainBitFlags;
    }
}
