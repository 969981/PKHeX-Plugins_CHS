using System;
using System.Linq;
using System.Windows.Forms;
using PKHeX.Core;
using static PKHeX.Core.LegalityCheckResultCode;

namespace AutoModPlugins;

public partial class CustomTools
{
    /// <summary>
    /// Event handler: Fixes "Final terminator missing" legality issue for all Pokémon in all boxes.
    /// 事件处理器：修复所有盒子中宝可梦“缺少最终结束符”合法性问题。
    /// </summary>
    private void FixMissingFinalTerminatorBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否修复所有盒子中宝可梦的“缺少最终结束符”问题？\n\n" +
            "此操作将会：\n" +
            "1. 只处理当前合法性报告包含“缺少最终结束符”的个体\n" +
            "2. 按格式修复对应文本垃圾字节的终止符\n" +
            "3. 修复后再次校验，若仍失败则不写回");

        if (confirmResult != DialogResult.Yes)
            return;

        var result = FixMissingFinalTerminators(sav);
        SaveFileEditor.ReloadSlots();

        WinFormsUtil.Alert(
            "箱子缺少最终结束符修复完成！\n\n" +
            $"扫描个体: {result.Scanned}\n" +
            $"命中问题: {result.HasIssue}\n" +
            $"成功修复: {result.FixedPokemon}\n" +
            $"修复字段: {result.FixedFields}\n" +
            $"未处理(不支持格式): {result.Unsupported}\n" +
            $"修复失败(已跳过): {result.Unresolved}");
    }

    private static RepairResult FixMissingFinalTerminators(SaveFile sav)
    {
        var result = new RepairResult();

        for (int box = 0; box < sav.BoxCount; box++)
        {
            for (int slot = 0; slot < sav.BoxSlotCount; slot++)
            {
                var pk = sav.GetBoxSlotAtIndex(box, slot);
                if (pk.Species == 0 || !pk.ChecksumValid)
                    continue;

                result.Scanned++;

                var before = new LegalityAnalysis(pk);
                if (!HasMissingFinalTerminator(before))
                    continue;

                result.HasIssue++;

                var clone = pk.Clone();
                var fixedFields = ApplyFinalTerminatorRepair(clone);
                if (fixedFields == 0)
                {
                    result.Unsupported++;
                    continue;
                }

                clone.RefreshChecksum();
                if (HasMissingFinalTerminator(new LegalityAnalysis(clone)))
                {
                    result.Unresolved++;
                    continue;
                }

                sav.SetBoxSlotAtIndex(clone, box, slot);
                result.FixedPokemon++;
                result.FixedFields += fixedFields;
            }
        }

        return result;
    }

    private static bool HasMissingFinalTerminator(LegalityAnalysis analysis)
        => analysis.Results.Any(z => z.Result == TrashBytesMissingTerminatorFinal);

    private static int ApplyFinalTerminatorRepair(PKM pk)
    {
        var fixedFields = 0;

        if (pk.Format >= 8 || pk.Context == EntityContext.Gen7b)
        {
            fixedFields += EnsureUTF16FinalTerminator(pk.NicknameTrash);
            fixedFields += EnsureUTF16FinalTerminator(pk.OriginalTrainerTrash);
            fixedFields += EnsureUTF16FinalTerminator(pk.HandlingTrainerTrash);
        }
        else if (pk is PK3 pk3)
        {
            // Gen3 legality uses FF-then-zero tail rules for OT trash.
            fixedFields += EnsureGen3FinalTerminator(pk3.OriginalTrainerTrash, pk3.Japanese ? 6 : 7);
        }

        return fixedFields;
    }

    private static int EnsureUTF16FinalTerminator(Span<byte> trash)
    {
        if (trash.Length < 2)
            return 0;

        var i = trash.Length - 2;
        if (trash[i] == 0 && trash[i + 1] == 0)
            return 0;

        trash[i] = 0;
        trash[i + 1] = 0;
        return 1;
    }

    private static int EnsureGen3FinalTerminator(Span<byte> trash, int preFill)
    {
        if (trash.Length == 0)
            return 0;

        var original = trash.ToArray();
        var first = TrashBytes8.GetTerminatorIndex(trash);
        if (first < 0)
            first = Math.Clamp(preFill - 1, 0, trash.Length - 1);
        else
            first = Math.Clamp(first, 0, trash.Length - 1);

        trash[first] = StringConverter3.TerminatorByte;

        var ffEnd = Math.Min(preFill, trash.Length);
        for (int i = first + 1; i < ffEnd; i++)
            trash[i] = StringConverter3.TerminatorByte;

        for (int i = ffEnd; i < trash.Length; i++)
            trash[i] = 0;

        return trash.SequenceEqual(original) ? 0 : 1;
    }

    private sealed class RepairResult
    {
        public int Scanned { get; set; }
        public int HasIssue { get; set; }
        public int FixedPokemon { get; set; }
        public int FixedFields { get; set; }
        public int Unsupported { get; set; }
        public int Unresolved { get; set; }
    }
}
