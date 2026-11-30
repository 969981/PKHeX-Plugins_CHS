using System;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    private void SetRecommendedMovesBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(
            MessageBoxButtons.YesNo,
            "是否为所有盒子中的宝可梦一键设置推荐技能？\n\n将依据每只宝可梦的合法遭遇和当前等级生成推荐的当前技能。\n此操作会覆盖当前技能，但不会修改重学技能。\n无法生成合法推荐技能的宝可梦将跳过。\n\n注意：这不是只处理当前盒子，而是处理所有盒子。");
        if (confirmResult != DialogResult.Yes)
            return;

        int changed = SetRecommendedMovesForBoxes(sav);
        if (changed > 0)
        {
            SaveFileEditor.ReloadSlots();
            WinFormsUtil.Alert($"推荐技能设置完成！\n成功调整 {changed} 只宝可梦。\n无法安全调整的宝可梦已跳过。");
        }
        else
        {
            WinFormsUtil.Alert("没有宝可梦被调整（可能是当前技能已经是推荐技能，或无法生成合法推荐技能）。");
        }
    }

    internal static int SetRecommendedMovesForBoxes(SaveFile sav)
    {
        int changed = 0;
        Span<ushort> moves = stackalloc ushort[4];
        for (int box = 0; box < sav.BoxCount; box++)
        {
            var data = sav.GetBoxData(box);
            for (int slot = 0; slot < data.Length; slot++)
            {
                int index = box * sav.BoxSlotCount + slot;
                var source = data[slot];
                if (source.Species == 0 || sav.IsBoxSlotOverwriteProtected(index))
                    continue;

                var candidate = source.Clone();
                moves.Clear();
                candidate.GetMoveSet(moves);

                bool hasMove = false;
                foreach (var move in moves)
                {
                    if (move != 0)
                    {
                        hasMove = true;
                        break;
                    }
                }

                if (!hasMove)
                    continue;

                if (moves.SequenceEqual(source.Moves))
                    continue;
                candidate.SetMoves(moves);
                candidate.RefreshChecksum();
                if (!new LegalityAnalysis(candidate).Valid || sav.IsBoxSlotOverwriteProtected(index))
                    continue;

                sav.SetBoxSlotAtIndex(candidate, box, slot);
                changed++;
            }
        }

        return changed;
    }
}
