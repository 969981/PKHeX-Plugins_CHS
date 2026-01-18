using System;
using System.Linq;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

public partial class CustomTools
{
    /// <summary>
    /// Event handler to set "Completionist" status (Max Ribbons, Friendship, Affection, Contest Stats) for all boxes.
    /// 批量设置所有盒子宝可梦为“完美”状态（缎带、亲密度、友好度、华丽大赛属性均拉满或合规）。
    /// </summary>
    private void SetCompletionistStatusBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        int count = 0;
        for (int i = 0; i < sav.BoxCount; i++)
        {
            var data = sav.GetBoxData(i);
            bool modified = false;
            for (int j = 0; j < data.Length; j++)
            {
                var pk = data[j];
                if (pk.Species == 0) continue;

                ApplyCompletionistStatus(pk);
                count++;
                modified = true;
            }
            if (modified)
                sav.SetBoxData(data, i);
        }

        if (count > 0)
        {
            SaveFileEditor.ReloadSlots();
            WinFormsUtil.Alert($"批量设置完成！已处理 {count} 只宝可梦。");
        }
    }

    /// <summary>
    /// Applies completionist status to a single PKM.
    /// 为单只宝可梦应用完美状态。
    /// </summary>
    private static void ApplyCompletionistStatus(PKM pk)
    {
        // 1. Backup original values for safety
        var origOTFriendship = pk.OriginalTrainerFriendship;
        var origHTFriendship = pk.HandlingTrainerFriendship;

        // Backup Affection (try different possible names)
        string[] affectionProps = { "Affection", "AmieAffection" };
        string chosenAffectionProp = affectionProps.FirstOrDefault(p => pk.GetType().GetProperty(p) != null) ?? "Affection";
        var origAffection = GetPropertyValue(pk, chosenAffectionProp) ?? (byte)0;

        // Backup Contest Stats
        string[] contestProps = { "Cool", "Beauty", "Cute", "Smart", "Tough", "Sheen" };
        string[] contestPropsAlt = { "ContestCool", "ContestBeauty", "ContestCute", "ContestSmart", "ContestTough", "ContestSheen" };

        bool useAltContest = pk.GetType().GetProperty("ContestCool") != null;
        string[] activeContestProps = useAltContest ? contestPropsAlt : contestProps;

        var origContest = new byte[6];
        for (int i = 0; i < 6; i++)
        {
            origContest[i] = (byte)(GetPropertyValue(pk, activeContestProps[i]) ?? (byte)0);
        }

        // 2. Apply max values
        pk.OriginalTrainerFriendship = 255;
        if (pk.Format >= 3) // Handling Trainer Friendship usually only for Gen 3+
        {
            try { pk.HandlingTrainerFriendship = 255; } catch { /* ignore */ }
        }

        if (chosenAffectionProp != null)
            SetPropertyValue(pk, chosenAffectionProp, (byte)255);

        for (int i = 0; i < 6; i++)
        {
            SetPropertyValue(pk, activeContestProps[i], (byte)255);
        }

        // 3. Validate Legality for Friendship/Contest (Try-and-Revert)
        var la = new LegalityAnalysis(pk);
        if (!la.Valid)
        {
            // Check if failure is due to friendship (common for Frustration)
            pk.OriginalTrainerFriendship = origOTFriendship;
            pk.HandlingTrainerFriendship = origHTFriendship;

            // Re-validate. If still invalid, then maybe contest stats caused it?
            la = new LegalityAnalysis(pk);
            if (!la.Valid)
            {
                SetPropertyValue(pk, chosenAffectionProp, origAffection);
                for (int i = 0; i < 6; i++)
                {
                    SetPropertyValue(pk, activeContestProps[i], origContest[i]);
                }
            }
        }

        // 4. Set Suggested Ribbons (using ALM logic)
        var set = new ShowdownSet(pk);
        var enc = la.EncounterMatch;
        if (enc != null)
        {
            pk.SetSuggestedRibbons(set, enc, true);
        }

        // 5. Finalize
        pk.Heal();
    }
}
