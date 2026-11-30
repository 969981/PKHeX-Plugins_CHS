using System;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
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

        RunGenderBatch(sav, "批量设为♂", _ => 0);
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

        RunGenderBatch(sav, "批量设为♀", _ => 1);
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

        RunGenderBatch(sav, "批量翻转性别", source => (byte)(source.Gender == 0 ? 1 : 0));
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

        RunGenderBatch(sav, "批量随机性别", _ => (byte)Random.Shared.Next(2));
    }

    private void RunGenderBatch(SaveFile sav, string operation, Func<PKM, byte> target)
    {
        var mode = SelectHistoricalAttributeMode(true);
        if (mode is null)
            return;
        int? changed = RunStagedCandidateBatch(sav, operation, (source, _) =>
            GetGenderCandidate(source, target(source), mode.Value));
        if (changed is null)
            return;
        if (changed > 0)
            SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"{operation}完成！实际修改：{changed} 只。");
    }

    internal static PKM? GetGenderCandidate(PKM source, byte target, HistoricalAttributeMode mode)
    {
        if (target > 1 || source.Gender == target || !HasDualGender(source) || source.IsEgg)
            return null;
        return source is PK3 or PK4 or PK5
            ? GetHistoricalAttributeCandidate(source, source.IsShiny, source.Nature, target, mode)
            : GetGenderCandidate(source, target);
    }

    internal static PKM? GetGenderCandidate(PKM source, byte target)
    {
        if (target > 1 || source.Gender == target || !HasDualGender(source) || source.IsEgg)
            return null;
        var candidate = source.Clone();
        candidate.Gender = target;
        // Several historical formats derive gender from PID, and the
        // setter does not alter it. A no-op must never count as success.
        if (candidate.Gender != target)
            return null;
        candidate.RefreshChecksum();
        if (candidate.PID != source.PID || candidate.EncryptionConstant != source.EncryptionConstant ||
            candidate.IsShiny != source.IsShiny || candidate.Form != source.Form ||
            !new LegalityAnalysis(candidate).Valid)
            return null;
        return candidate;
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
        if (GetGenderCandidate(pk, targetGender) is null)
            return false;
        pk.Gender = targetGender;
        pk.RefreshChecksum();
        return pk.Gender == targetGender;
    }
}
