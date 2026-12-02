using System;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    /// <summary>
    /// Event handler: Batch clear HOME Tracker for native (current-gen, non-HOME-distribution) Pokémon in all boxes.
    /// 事件处理器：批量清除当前世代且非Home派送宝可梦的追踪码。
    /// </summary>
    private void ClearNativeTrackerBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        if (IsPreSwitchGeneration(sav))
        {
            WinFormsUtil.Alert("当前存档不支持HOME追踪码。\n\n仅Switch世代的存档（剑盾、朱紫等）拥有追踪码。");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否清除所有盒子中 [当前世代可获得] 的宝可梦的追踪码？\n\n" +
            "• 仅清除与当前存档同版本对的宝可梦\n" +
            "• HOME特殊配信的宝可梦将被跳过\n" +
            "• 没有追踪码的宝可梦将被跳过\n" +
            "• 清除后进行合法性校验，不合法则还原\n\n" +
            "是否继续？");

        if (confirmResult != DialogResult.Yes)
            return;

        int? cleared = RunStagedCandidateBatch(sav, "清除原生追踪码",
            (source, context) => GetTrackerCandidate(source, context, true),
            importSettings: EntityImportSettings.None, mutationPolicy: BatchMutationPolicy.TrackerOnly);
        if (cleared is null)
            return;
        SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"清除当前世代追踪码完成！\n成功清除：{cleared} 只。");
    }

    /// <summary>
    /// Event handler: Batch clear ALL HOME Trackers for all Pokémon in all boxes (unconditional).
    /// 事件处理器：批量清除所有盒子中所有宝可梦的追踪码（无条件）。
    /// </summary>
    private void ClearAllTrackerBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        if (IsPreSwitchGeneration(sav))
        {
            WinFormsUtil.Alert("当前存档不支持HOME追踪码。\n\n仅Switch世代的存档（剑盾、朱紫等）拥有追踪码。");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "⚠️ 是否清除所有盒子中所有宝可梦的追踪码？\n\n" +
            "• 无条件清除所有追踪码，不检查版本对\n" +
            "• 包括HOME派送、跨世代传送的宝可梦\n" +
            "• 清除后可能导致部分宝可梦变得不合法\n\n" +
            "此操作不可撤销，是否继续？");

        if (confirmResult != DialogResult.Yes)
            return;

        int? cleared = RunStagedCandidateBatch(sav, "清除所有追踪码",
            (source, context) => GetTrackerCandidate(source, context, false),
            importSettings: EntityImportSettings.None, mutationPolicy: BatchMutationPolicy.TrackerOnly);
        if (cleared is null)
            return;
        SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"清除所有追踪码完成！\n成功清除：{cleared} 只。");
    }

    internal static PKM? GetTrackerCandidate(PKM source, SaveFile sav, bool nativeOnly)
    {
        if (source is not IHomeTrack original || !original.HasTracker)
            return null;
        if (nativeOnly && !CanClearHomeTracker(source, sav))
            return null;
        var candidate = source.Clone();
        if (candidate is not IHomeTrack tracker)
            return null;
        tracker.Tracker = 0;
        candidate.RefreshChecksum();
        return !nativeOnly || new LegalityAnalysis(candidate).Valid ? candidate : null;
    }
}
