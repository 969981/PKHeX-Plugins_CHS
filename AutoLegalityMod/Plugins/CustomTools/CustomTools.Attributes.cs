using System;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

public partial class CustomTools
{
    private void RunAttributeBatch(string operation, Func<PKM, PKM?> compute,
        BatchMutationPolicy mutationPolicy = BatchMutationPolicy.Unrestricted)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }
        if (MessageBox.Show($"是否执行{operation}？\n仅修改能保留来源及身份并通过完整合法性检查的个体；无解时跳过。",
            operation, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        int? count = RunStagedCandidateBatch(sav, operation, (source, _) => compute(source),
            importSettings: mutationPolicy == BatchMutationPolicy.Unrestricted ? null : EntityImportSettings.None,
            mutationPolicy: mutationPolicy);
        if (count is null)
            return;
        if (count > 0)
            SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"{operation}完成！实际修改：{count} 只。");
    }

    private void RunRegisteredAttributeBatch(string id, BatchOperationParameters parameters, string operation)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }
        if (MessageBox.Show($"是否执行{operation}？\n仅修改能保留来源及身份并通过完整合法性检查的个体；无解时跳过。",
            operation, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        int? count = RunRegisteredBatch(sav, id, parameters, displayName: operation);
        if (count is null)
            return;
        if (count > 0)
            SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"{operation}完成！实际修改：{count} 只。");
    }

    internal enum HistoricalAttributeMode
    {
        Exact,
        NearestSingleIV,
        FullShinyDomain,
    }

    private static HistoricalAttributeMode? SelectHistoricalAttributeMode(bool allowFullShiny)
    {
        var choice = MessageBox.Show(
            "历史世代 RNG 求解：是否允许调整原始 IV？\n\n" +
            "否（默认）：严格保留六项 IV。\n" +
            "是：允许调整，原有 0 IV 保持不变。\n取消：停止操作。",
            "历史世代 IV 模式", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (choice == DialogResult.Cancel)
            return null;
        if (choice == DialogResult.No)
            return HistoricalAttributeMode.Exact;
        if (!allowFullShiny)
            return HistoricalAttributeMode.NearestSingleIV;
        var full = MessageBox.Show(
            "是否允许完整闪光 PID 域搜索？\n\n" +
            "否（默认）：三、四代支持的遭遇最多调整一项 IV，变化不超过 3。\n" +
            "是：支持的三、四代目标闪光个体可调整多项 IV，最小化总变化。\n" +
            "非闪光目标仍只尝试最近单项调整。取消：停止操作。",
            "历史世代 IV 调整范围", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        return full == DialogResult.Cancel ? null : full == DialogResult.Yes
            ? HistoricalAttributeMode.FullShinyDomain : HistoricalAttributeMode.NearestSingleIV;
    }

    private void RunShinyAttributeBatch(bool shiny)
    {
        var mode = SelectHistoricalAttributeMode(shiny);
        if (mode is null)
            return;
        RunRegisteredAttributeBatch(BatchOperationRegistry.Shiny,
            new(Shiny: shiny, SearchMode: (AttributeSearchMode)mode.Value), shiny ? "批量闪光" : "批量取消闪光");
    }

    // Compatibility wrappers for existing callers and regression tests.
    internal static PKM? GetNativeGen5AttributeCandidate(PKM source, bool shiny, Nature nature, int gender, int? targetAbility = null)
        => AttributeEditCore.GetNativeGen5AttributeCandidate(source, shiny, nature, gender, targetAbility);

    internal static PKM? GetHistoricalAttributeCandidate(PKM source, bool shiny, Nature nature,
        int gender, HistoricalAttributeMode mode = HistoricalAttributeMode.Exact)
        => AttributeEditCore.GetHistoricalAttributeCandidate(source, shiny, nature, gender, (AttributeSearchMode)mode);

    internal static PKM? GetShinyCandidate(PKM source, bool shiny)
        => AttributeEditCore.GetShinyCandidate(source, shiny);

    internal static PKM? GetShinyCandidate(PKM source, bool shiny, HistoricalAttributeMode mode)
        => AttributeEditCore.GetShinyCandidate(source, shiny, (AttributeSearchMode)mode);

    internal static PKM? GetHyperTrainingCandidate(PKM source, bool preserveLowAttackSpeed = true)
        => AttributeEditCore.GetHyperTrainingCandidate(source, preserveLowAttackSpeed);

    private void RunHyperTrainingBatch()
    {
        var choice = MessageBox.Show(
            "极限训练只添加合法标记，不修改原始 IV 或等级。\n\n" +
            "是（默认）：保留攻击、速度的 0~2 IV，其他不足31的项目尝试训练。\n" +
            "否：尝试训练全部不足31的项目（包括低攻击和低速度）。\n取消：停止操作。",
            "一键合法极限训练", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
        if (choice == DialogResult.Cancel)
            return;
        RunRegisteredAttributeBatch(BatchOperationRegistry.HyperTraining,
            new(PreserveLowAttackSpeed: choice == DialogResult.Yes), "一键合法极限训练");
    }

    internal static PKM? GetAbilityCandidate(PKM source, int index)
        => AttributeEditCore.GetAbilityCandidate(source, index);
}
