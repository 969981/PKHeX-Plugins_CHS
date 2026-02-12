using System;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    private static readonly Random GenderRandom = new();

    /// <summary>
    /// Event handler: Batch set all box Pokémon to Male.
    /// 事件处理器：批量将所有盒子中的宝可梦设为公。
    /// </summary>
    private void SetGenderMaleBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否将所有盒子中的宝可梦批量设为♂（公）？\n\n" +
            "• 无性别 / 仅♀ 的宝可梦将被跳过\n" +
            "• 修改后不合法的宝可梦将保持原性别\n\n" +
            "是否继续？");

        if (confirmResult != DialogResult.Yes)
            return;

        var (changed, skipped, total) = BatchSetGender(sav, 0); // 0 = Male

        SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"批量设为♂完成！\n\n" +
            $"处理总数: {total}\n" +
            $"成功修改: {changed}\n" +
            $"跳过/不变: {skipped}");
    }

    /// <summary>
    /// Event handler: Batch set all box Pokémon to Female.
    /// 事件处理器：批量将所有盒子中的宝可梦设为母。
    /// </summary>
    private void SetGenderFemaleBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否将所有盒子中的宝可梦批量设为♀（母）？\n\n" +
            "• 无性别 / 仅♂ 的宝可梦将被跳过\n" +
            "• 修改后不合法的宝可梦将保持原性别\n\n" +
            "是否继续？");

        if (confirmResult != DialogResult.Yes)
            return;

        var (changed, skipped, total) = BatchSetGender(sav, 1); // 1 = Female

        SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"批量设为♀完成！\n\n" +
            $"处理总数: {total}\n" +
            $"成功修改: {changed}\n" +
            $"跳过/不变: {skipped}");
    }

    /// <summary>
    /// Event handler: Batch flip (toggle) gender for all box Pokémon.
    /// 事件处理器：批量翻转所有盒子中宝可梦的性别。
    /// </summary>
    private void FlipGenderBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否翻转所有盒子中宝可梦的性别？\n\n" +
            "• ♂ → ♀，♀ → ♂\n" +
            "• 无性别 / 仅♂ / 仅♀ 的宝可梦将被跳过\n" +
            "• 修改后不合法的宝可梦将保持原性别\n\n" +
            "是否继续？");

        if (confirmResult != DialogResult.Yes)
            return;

        int changed = 0, skipped = 0, total = 0;

        for (int i = 0; i < sav.BoxCount; i++)
        {
            var data = sav.GetBoxData(i);
            bool modified = false;
            for (int j = 0; j < data.Length; j++)
            {
                var pk = data[j];
                if (pk.Species == 0) continue;

                total++;

                if (!HasDualGender(pk))
                {
                    skipped++;
                    continue;
                }

                // Flip: Male→Female, Female→Male
                byte target = (byte)(pk.Gender == 0 ? 1 : 0);
                if (TrySetGender(pk, target))
                {
                    changed++;
                    modified = true;
                }
                else
                {
                    skipped++;
                }
            }
            if (modified)
                sav.SetBoxData(data, i);
        }

        SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"批量翻转性别完成！\n\n" +
            $"处理总数: {total}\n" +
            $"成功修改: {changed}\n" +
            $"跳过/不变: {skipped}");
    }

    /// <summary>
    /// Event handler: Batch randomize gender for all box Pokémon (true random).
    /// 事件处理器：批量真随机宝可梦性别。
    /// </summary>
    private void RandomizeGenderBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否为所有盒子中的宝可梦真随机变更性别？\n\n" +
            "• 无性别 / 仅♂ / 仅♀ 的宝可梦将被跳过\n" +
            "• 随机分配♂或♀（50/50概率）\n" +
            "• 修改后不合法的宝可梦将保持原性别\n\n" +
            "是否继续？");

        if (confirmResult != DialogResult.Yes)
            return;

        int changed = 0, skipped = 0, total = 0;

        for (int i = 0; i < sav.BoxCount; i++)
        {
            var data = sav.GetBoxData(i);
            bool modified = false;
            for (int j = 0; j < data.Length; j++)
            {
                var pk = data[j];
                if (pk.Species == 0) continue;

                total++;

                if (!HasDualGender(pk))
                {
                    skipped++;
                    continue;
                }

                // True random: 50/50 chance of Male (0) or Female (1)
                byte target = (byte)GenderRandom.Next(2);
                if (TrySetGender(pk, target))
                {
                    changed++;
                    modified = true;
                }
                else
                {
                    skipped++;
                }
            }
            if (modified)
                sav.SetBoxData(data, i);
        }

        SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"批量随机性别完成！\n\n" +
            $"处理总数: {total}\n" +
            $"成功修改: {changed}\n" +
            $"跳过/不变: {skipped}");
    }

    /// <summary>
    /// Batch set gender for all box Pokémon.
    /// 批量设置所有盒子宝可梦的性别。
    /// </summary>
    /// <param name="sav">Save file.</param>
    /// <param name="targetGender">0 = Male, 1 = Female.</param>
    /// <returns>(changed, skipped, total) counts.</returns>
    private static (int changed, int skipped, int total) BatchSetGender(SaveFile sav, byte targetGender)
    {
        int changed = 0, skipped = 0, total = 0;

        for (int i = 0; i < sav.BoxCount; i++)
        {
            var data = sav.GetBoxData(i);
            bool modified = false;
            for (int j = 0; j < data.Length; j++)
            {
                var pk = data[j];
                if (pk.Species == 0) continue;

                total++;

                if (!HasDualGender(pk))
                {
                    skipped++;
                    continue;
                }

                if (TrySetGender(pk, targetGender))
                {
                    changed++;
                    modified = true;
                }
                else
                {
                    skipped++;
                }
            }
            if (modified)
                sav.SetBoxData(data, i);
        }

        return (changed, skipped, total);
    }

    /// <summary>
    /// Checks whether a Pokémon species can have dual genders (both Male and Female).
    /// 判断宝可梦是否可以有多种性别（排除无性别、仅♂、仅♀）。
    /// </summary>
    internal static bool HasDualGender(PKM pk)
    {
        var pi = pk.PersonalInfo;
        return !pi.OnlyMale && !pi.OnlyFemale && !pi.Genderless;
    }

    /// <summary>
    /// Attempts to set the target gender. If the result is illegal, reverts to original.
    /// 尝试设置目标性别。如果结果不合法，恢复为原始性别。
    /// </summary>
    /// <returns>true if gender was successfully changed; false otherwise.</returns>
    internal static bool TrySetGender(PKM pk, byte targetGender)
    {
        byte original = pk.Gender;
        if (original == targetGender)
            return false; // Already target gender

        pk.Gender = targetGender;
        pk.RefreshChecksum();

        if (new LegalityAnalysis(pk).Valid)
            return true;

        // Revert
        pk.Gender = original;
        pk.RefreshChecksum();
        return false;
    }
}
