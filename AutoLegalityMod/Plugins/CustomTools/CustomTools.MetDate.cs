using System;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

public partial class CustomTools
{
    private void RandomizeMetDateBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        using var prompt = new AutoModPlugins.GUI.RandomMetDateModifier(sav.BoxCount);
        if (prompt.ShowDialog() != DialogResult.OK)
            return;

        var startBox = prompt.ApplyToAllBoxes ? 0 : prompt.StartBox;
        var endBox = prompt.ApplyToAllBoxes ? sav.BoxCount - 1 : prompt.EndBox;
        var dateStart = prompt.StartDate;
        var dateEnd = prompt.EndDate;

        // Ensure dateStart <= dateEnd (handled in dialog, but safe to be sure)
        if (dateStart > dateEnd) (dateStart, dateEnd) = (dateEnd, dateStart);

        int slotsPerBox = sav.BoxSlotCount;
        var count = RunStagedCandidateBatch(sav, "随机遭遇日期", (source, _) =>
        {
            var day = dateStart.AddDays(Util.Rand.Next((dateEnd - dateStart).Days + 1));
            return GetMetDateCandidate(source, DateOnly.FromDateTime(day));
        }, (index, _) => index / slotsPerBox >= startBox && index / slotsPerBox <= endBox, EntityImportSettings.None, BatchMutationPolicy.MetDatesOnly);
        if (count is null)
            return;
        SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"批量随机日期完成！\n修改了 {count} 只宝可梦。");
    }

    internal static PKM? GetMetDateCandidate(PKM source, DateOnly date)
    {
        if (source.Format < 4 || source.MetDate == date)
            return null;
        var candidate = source.Clone();
        candidate.MetDate = date;
        if (candidate.EggLocation != 0 && candidate.EggMetDate > candidate.MetDate)
            candidate.EggMetDate = candidate.MetDate;
        candidate.RefreshChecksum();
        var before = new LegalityAnalysis(source);
        var after = new LegalityAnalysis(candidate);
        // Do not introduce new illegality or change the matched encounter.
        if (!before.Valid || !after.Valid || !Equals(before.EncounterOriginal, after.EncounterOriginal))
            return null;
        return candidate;
    }
}
