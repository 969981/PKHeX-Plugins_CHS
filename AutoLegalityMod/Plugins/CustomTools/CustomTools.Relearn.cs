using System;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

public partial class CustomTools
{
    /// <summary>
    /// Event handler to set four legal relearn moves to all boxes.
    /// 为所有盒子中的宝可梦批量设置四个合规重学技能的事件处理程序。
    /// </summary>
    private void SetAllRelearnMovesBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否为所有盒子中的宝可梦批量设置四个合规的重学技能（遗传招式）？\n\n" +
            "此操作将会：\n" +
            "1. 自动寻找匹配该宝可梦的合法遭遇\n" +
            "2. 基于合法性建议填充四个重学技能位\n" +
            "3. 如果找不到匹配的遭遇，则跳过该宝可梦");

        if (confirmResult != DialogResult.Yes)
            return;

        int count = 0;
        Span<ushort> moves = stackalloc ushort[4];
        for (int i = 0; i < sav.BoxCount; i++)
        {
            var data = sav.GetBoxData(i);
            bool modified = false;
            for (int j = 0; j < data.Length; j++)
            {
                var pk = data[j];
                if (pk.Species == 0) continue;

                var la = new LegalityAnalysis(pk);
                var enc = la.EncounterMatch;
                if (enc == null) continue;

                moves.Clear();
                la.GetSuggestedRelearnMoves(moves, enc);
                pk.ClearRelearnMoves();
                pk.SetRelearnMoves(moves);

                pk.Heal();
                count++;
                modified = true;
            }
            if (modified)
                sav.SetBoxData(data, i);
        }

        if (count > 0)
        {
            SaveFileEditor.ReloadSlots();
            WinFormsUtil.Alert($"批量重学技能设置完成！\n处理了 {count} 只宝可梦。");
        }
        else
        {
            WinFormsUtil.Alert("没有宝可梦被处理（可能是因为无法匹配到合法遭遇）。");
        }
    }
}
