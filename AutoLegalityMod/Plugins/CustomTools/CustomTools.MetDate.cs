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

        int range = (dateEnd - dateStart).Days;
        int count = 0;

        for (int i = startBox; i <= endBox; i++)
        {
            var data = sav.GetBoxData(i);
            bool modified = false;
            for (int j = 0; j < data.Length; j++)
            {
                var pk = data[j];
                if (pk.Species == 0 || !pk.ChecksumValid)
                    continue;

                // Gen 3 and below do not have Met Date
                if (pk.Format < 4)
                    continue;

                // Randomize date
                var randDays = Util.Rand.Next(range + 1);
                var newDate = dateStart.AddDays(randDays);
                var newDateOnly = DateOnly.FromDateTime(newDate);

                pk.MetDate = newDateOnly;
                // Also update Egg Met Date if present
                if (pk.EggLocation != 0 && pk.EggMetDate > pk.MetDate)
                    pk.EggMetDate = pk.MetDate;

                pk.Heal(); // Refresh checksum
                count++;
                modified = true;
            }
            if (modified)
                sav.SetBoxData(data, i);
        }

        if (count > 0)
        {
            SaveFileEditor.ReloadSlots();
            WinFormsUtil.Alert($"批量随机日期完成！\n处理了 {count} 只宝可梦。");
        }
        else
        {
            WinFormsUtil.Alert("没有宝可梦被处理。");
        }
    }
}
