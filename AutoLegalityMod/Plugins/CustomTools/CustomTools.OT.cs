using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

public partial class CustomTools
{
    private void ReplaceAllOT(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var result = WinFormsUtil.Prompt(MessageBoxButtons.YesNoCancel,
            "是否使用trainers文件夹中的训练家信息？\n\n" +
            "是：从trainers文件夹读取同版本对最新的宝可梦文件\n" +
            "否：使用当前存档的训练家信息\n" +
            "取消：取消操作");

        if (result == DialogResult.Cancel)
            return;

        bool useTrainerFolder = (result == DialogResult.Yes);

        var trainerDataResult = GetTrainerData(sav, useTrainerFolder);

        if (trainerDataResult.Data == null)
        {
            WinFormsUtil.Alert("无法获取训练家数据！");
            return;
        }

        if (!string.IsNullOrEmpty(trainerDataResult.Warning))
        {
            var warningResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
                trainerDataResult.Warning + "\n\n是否继续？");

            if (warningResult != DialogResult.Yes)
                return;
        }

        var trainerData = trainerDataResult.Data;
        var versionInfo = GetVersionPairInfo(sav.Version);
        var sourceInfo = trainerDataResult.SourceFile is { } file
            ? $"{file} ({trainerDataResult.SourceVersion})"
            : "当前存档";

        var trainerInfo = $"训练家信息：\n\n" +
                         $"OT: {trainerData.OT}\n" +
                         $"TID: {trainerData.TID16:D5}\n" +
                         $"SID: {trainerData.SID16:D5}\n" +
                         $"性别: {(trainerData.Gender == 0 ? "男" : "女")}\n" +
                         $"语言: {GetLanguageName(trainerData.Language)}\n" +
                         $"存档版本: {versionInfo}\n" +
                         $"数据来源: {sourceInfo}\n\n" +
                         "是否继续进行自ID替换？\n\n" +
                         "此操作将会：\n" +
                         "1. 优先保持原始版本，跨世代个体仅尝试保留来源的直接替换\n" +
                         "2. 对配信/追踪码个体先尝试自ID并做合法性判定\n" +
                         "3. 仅在允许时清除追踪码后再次尝试\n" +
                         "4. 只替换合法的宝可梦";

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo, trainerInfo);

        if (confirmResult != DialogResult.Yes)
            return;

        // A separate opt-in is required before changing historical IVs.
        // Default button is No; the legacy operation remains strict.
        bool allowClosestIV = false;
        if (sav.Generation is 3 or 4)
        {
            var mode = MessageBox.Show(
                "严格模式无法保留全部 IV 时，是否允许原生三、四代闪光 Method 1 定点宝可梦调整个体值？\n\n" +
                "是：尝试最接近原始 IV 的合法解，保留0项、闪光、性格、特性、性别与原始遭遇。\n" +
                "否：严格模式，不修改个体值（默认）。\n取消：不执行批量操作。",
                "自ID模式选择", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (mode == DialogResult.Cancel)
                return;
            allowClosestIV = mode == DialogResult.Yes;
        }

        var plan = ShowOTBatchProgress(sav, trainerData, allowClosestIV);
        if (plan is null)
            return;
        if (!ReferenceEquals(SaveFileEditor.SAV, sav) || !TryCommitOTBatch(sav, plan))
        {
            WinFormsUtil.Alert("存档或待修改槽位已变化，未提交本次自ID结果，请重新执行。");
            return;
        }

        int successCount = plan.Changes.Count;
        int totalCount = plan.TotalCount;
        int unchangedCount = plan.UnchangedCount;
        int protectedCount = plan.ProtectedCount;
        int ivAdjustedCount = plan.IVAdjustedCount;

        if (successCount > 0)
            SaveFileEditor.ReloadSlots();

        WinFormsUtil.Alert($"自ID替换完成！\n成功替换：{successCount}\n其中调整IV：{ivAdjustedCount}\n已匹配目标ID：{unchangedCount}\n受保护槽位：{protectedCount}\n未能替换：{totalCount - successCount - unchangedCount - protectedCount}\n有效个体：{totalCount}");
    }

    internal static (int successCount, int totalCount, int unchangedCount, int protectedCount) ReplaceAllPokemonOT(SaveFile sav, TrainerData trainerData)
        => ReplaceAllPokemonOT(sav, trainerData, false, out _);

    internal static (int successCount, int totalCount, int unchangedCount, int protectedCount) ReplaceAllPokemonOT(
        SaveFile sav, TrainerData trainerData, bool allowClosestIV, out int ivAdjustedCount)
    {
        ivAdjustedCount = 0;
        int successCount = 0;
        int totalCount = 0;
        int unchangedCount = 0;
        int protectedCount = 0;

        System.Diagnostics.Debug.WriteLine($"使用训练家数据: OT={trainerData.OT}, TID={trainerData.TID16}, SID={trainerData.SID16}, Language={trainerData.Language}, Gender={trainerData.Gender}");

        for (int box = 0; box < sav.BoxCount; box++)
        {
            for (int slot = 0; slot < sav.BoxSlotCount; slot++)
            {
                var pk = sav.GetBoxSlotAtIndex(box, slot);
                if (pk.Species == 0 || !pk.ChecksumValid)
                    continue;

                totalCount++;
                if (sav.IsBoxSlotOverwriteProtected(box * sav.BoxSlotCount + slot))
                {
                    protectedCount++;
                    continue;
                }

                if (pk.OriginalTrainerName == trainerData.OT && pk.TID16 == trainerData.TID16 &&
                    pk.SID16 == trainerData.SID16 && pk.OriginalTrainerGender == trainerData.Gender &&
                    pk.Language == trainerData.Language)
                {
                    unchangedCount++;
                    continue;
                }

                var replaced = TryReplaceOT(pk, trainerData, sav, allowClosestIV);
                if (replaced != null && !sav.IsBoxSlotOverwriteProtected(box * sav.BoxSlotCount + slot))
                {
                    sav.SetBoxSlotAtIndex(replaced, box, slot);
                    successCount++;
                    if (!HasSameIVs(pk, replaced))
                        ivAdjustedCount++;
                }
            }
        }

        return (successCount, totalCount, unchangedCount, protectedCount);
    }

    private static bool HasSameIVs(PKM a, PKM b) =>
        a.IV_HP == b.IV_HP && a.IV_ATK == b.IV_ATK && a.IV_DEF == b.IV_DEF &&
        a.IV_SPA == b.IV_SPA && a.IV_SPD == b.IV_SPD && a.IV_SPE == b.IV_SPE;

    internal static PKM? TryReplaceOT(PKM pk, TrainerData trainerData, SaveFile sav, bool allowClosestIV = false)
    {
        // A transferred entity must retain its original game, tracker, PID and EC.
        // The final Core check, rather than a blanket generation exclusion, decides
        // whether a direct identity edit is possible.
        if (pk.Generation != pk.Format)
            return TryReplaceCandidate(pk, trainerData, sav, clearTracker: false, changeVersion: false);

        foreach (var clearTracker in GetTrackerProcessingModes(pk, sav))
        {
            // Preserve origin first even when the current save is another version pair.
            var keep = TryReplaceCandidate(pk, trainerData, sav, clearTracker, changeVersion: false, allowClosestIV: allowClosestIV);
            if (keep is not null)
                return keep;
            if (pk.Version == sav.Version)
                continue;
            var changed = TryReplaceWithVersion(pk, trainerData, sav, clearTracker);
            if (changed is not null)
                return changed;
        }
        return null;
    }

    private static PKM? TryReplaceWithVersion(PKM pk, TrainerData trainerData, SaveFile sav, bool clearTracker)
        => TryReplaceCandidate(pk, trainerData, sav, clearTracker, changeVersion: true);

    private static PKM? TryReplaceCandidate(PKM pk, TrainerData trainerData, SaveFile sav, bool clearTracker, bool changeVersion, bool allowClosestIV = false)
    {
        var clone = pk.Clone();
        if (clearTracker && clone is IHomeTrack ht)
            ht.Tracker = 0;

        if (!clone.FatefulEncounter)
            clone.Language = trainerData.Language;
        if (changeVersion)
            clone.Version = sav.Version;

        ApplyTrainerInfo(clone, trainerData);
        if (!pk.IsNicknamed)
            clone.ClearNickname();

        if (clone is IHandlerUpdate handler)
            handler.UpdateHandler(sav);

        // Do not count an encoding-truncated identity as success.
        if (clone.OriginalTrainerName != trainerData.OT ||
            clone.TID16 != trainerData.TID16 || clone.SID16 != trainerData.SID16)
            return null;

        // Fast path: retain the original PID when it still satisfies legality.
        if (clone.IsShiny == pk.IsShiny)
        {
            clone.RefreshChecksum();
            if (FinalLegalityValidator.IsAccepted(clone))
                return clone;
        }

        // Native Gen3/4 use the shared bounded RNG solver before any generic
        // PID adjustment. Do not rewrite the origin or relax exact IV requests.
        if (pk is PK3 or PK4)
        {
            if (changeVersion || pk.Generation != pk.Format)
                return null;
            var trainer = new SimpleTrainerInfo(pk.Version)
            {
                OT = trainerData.OT, TID16 = trainerData.TID16, SID16 = trainerData.SID16,
                Gender = (byte)trainerData.Gender, Language = trainerData.Language
            };
            var exact = APILegality.TryRepairNativeHistoricalOT(pk, clone, trainer, out _);
            if (exact is not null || !allowClosestIV)
                return exact;
            return APILegality.TryRepairNativeHistoricalOTClosestIV(pk, clone, trainer, out _, out _);
        }

        // Transferred entities may have PID/EC and historical RNG correlations;
        // never rewrite those correlations in this direct-edit path.
        if (pk.Generation != pk.Format || !pk.IsShiny)
            return null;

        uint adjusted = (uint)((clone.TID16 ^ clone.SID16 ^ (clone.PID & 0xFFFF) ^ pk.ShinyXor) << 16) | (clone.PID & 0xFFFF);
        if (adjusted == clone.PID)
            return null;
        clone.PID = adjusted;
        if (clone.IsShiny != pk.IsShiny)
            return null;
        clone.RefreshChecksum();
        return FinalLegalityValidator.IsAccepted(clone) ? clone : null;
    }

    private static TrainerDataResult GetTrainerData(SaveFile sav, bool useTrainerFolder)
    {
        if (useTrainerFolder)
        {
            return GetTrainerDataFromFolder(sav);
        }
        else
        {
            return new TrainerDataResult
            {
                Data = GetTrainerDataFromSave(sav),
                SourceVersion = sav.Version.ToString()
            };
        }
    }

    private static TrainerData GetTrainerDataFromSave(SaveFile sav)
    {
        return new TrainerData
        {
            OT = sav.OT,
            TID16 = sav.TID16,
            SID16 = sav.SID16,
            Gender = sav.Gender,
            Language = sav.Language
        };
    }

    private static TrainerDataResult GetTrainerDataFromFolder(SaveFile sav)
        => GetTrainerDataFromFolder(sav, Path.Combine(AppContext.BaseDirectory, "trainers"));

    internal static TrainerDataResult GetTrainerDataFromFolder(SaveFile sav, string trainersPath)
    {
        TrainerDataResult Fallback(string reason) => new()
        {
            Data = GetTrainerDataFromSave(sav),
            SourceVersion = sav.Version.ToString(),
            Warning = reason + "；将使用当前存档的训练家信息。"
        };

        if (!Directory.Exists(trainersPath))
            return Fallback("trainers 文件夹不存在");
        var extension = GetFileExtensionForGeneration(sav);
        if (string.IsNullOrEmpty(extension))
            return Fallback("无法确定训练家文件格式");

        TrainerDataResult? pair = null;
        try
        {
            var files = Directory.EnumerateFiles(trainersPath, $"*.{extension}", SearchOption.AllDirectories)
                .Select(path => new FileInfo(path))
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .ThenBy(file => file.FullName, StringComparer.Ordinal);
            foreach (var file in files)
            {
                try
                {
                    // PKM files are small; avoid loading unrelated oversized files.
                    if (file.Length <= 0 || file.Length > 4096)
                        continue;
                    var pk = EntityFormat.GetFromBytes(File.ReadAllBytes(file.FullName), prefer: sav.Context);
                    if (pk is null || pk.Species == 0 || !pk.ChecksumValid ||
                        pk.Context != sav.Context || pk.Generation != pk.Format ||
                        string.IsNullOrWhiteSpace(pk.OriginalTrainerName) ||
                        !IsSameVersionPair(pk, sav))
                        continue;

                    var result = new TrainerDataResult
                    {
                        Data = new TrainerData
                        {
                            OT = pk.OriginalTrainerName,
                            TID16 = pk.TID16,
                            SID16 = pk.SID16,
                            Gender = pk.OriginalTrainerGender,
                            Language = pk.Language
                        },
                        SourceVersion = pk.Version.ToString(),
                        SourceFile = file.FullName
                    };
                    if (pk.Version == sav.Version)
                        return result;
                    pair ??= result;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    System.Diagnostics.Debug.WriteLine($"忽略不可读取的训练家文件: {file.Name}: {ex.Message}");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fallback("无法读取 trainers 文件夹");
        }
        return pair ?? Fallback($"未找到匹配当前版本对的有效 .{extension} 文件");
    }
}
