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

        int cleared = 0, skipped = 0, noTracker = 0, total = 0;

        for (int i = 0; i < sav.BoxCount; i++)
        {
            var data = sav.GetBoxData(i);
            bool modified = false;
            for (int j = 0; j < data.Length; j++)
            {
                var pk = data[j];
                if (pk.Species == 0) continue;

                total++;

                if (pk is not IHomeTrack ht || !ht.HasTracker)
                {
                    noTracker++;
                    continue;
                }

                if (!CanClearHomeTracker(pk, sav))
                {
                    skipped++;
                    continue;
                }

                // Try to clear tracker with legality check
                ulong originalTracker = ht.Tracker;
                ht.Tracker = 0;
                pk.RefreshChecksum();

                if (new LegalityAnalysis(pk).Valid)
                {
                    cleared++;
                    modified = true;
                }
                else
                {
                    // Revert
                    ht.Tracker = originalTracker;
                    pk.RefreshChecksum();
                    skipped++;
                }
            }
            if (modified)
                sav.SetBoxData(data, i);
        }

        SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"清除当前世代追踪码完成！\n\n" +
            $"处理总数: {total}\n" +
            $"成功清除: {cleared}\n" +
            $"无追踪码: {noTracker}\n" +
            $"跳过/还原: {skipped}");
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

        int cleared = 0, noTracker = 0, total = 0;

        for (int i = 0; i < sav.BoxCount; i++)
        {
            var data = sav.GetBoxData(i);
            bool modified = false;
            for (int j = 0; j < data.Length; j++)
            {
                var pk = data[j];
                if (pk.Species == 0) continue;

                total++;

                if (pk is not IHomeTrack ht || !ht.HasTracker)
                {
                    noTracker++;
                    continue;
                }

                ht.Tracker = 0;
                pk.RefreshChecksum();
                cleared++;
                modified = true;
            }
            if (modified)
                sav.SetBoxData(data, i);
        }

        SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"清除所有追踪码完成！\n\n" +
            $"处理总数: {total}\n" +
            $"成功清除: {cleared}\n" +
            $"无追踪码: {noTracker}");
    }
}
