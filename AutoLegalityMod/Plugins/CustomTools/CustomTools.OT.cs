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
        var sourceInfo = useTrainerFolder ? $"trainers文件夹 ({trainerDataResult.SourceVersion})" : "当前存档";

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
                         "1. 优先保持宝可梦的原始版本（同版本对内）\n" +
                         "2. 对配信/追踪码个体先尝试自ID并做合法性判定\n" +
                         "3. 仅在允许时清除追踪码后再次尝试\n" +
                         "4. 只替换合法的宝可梦";

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo, trainerInfo);

        if (confirmResult != DialogResult.Yes)
            return;

        var (successCount, totalCount, unchangedCount, protectedCount) = ReplaceAllPokemonOT(sav, trainerData);

        if (successCount > 0)
            SaveFileEditor.ReloadSlots();

        WinFormsUtil.Alert($"自ID替换完成！\n成功替换：{successCount}\n已匹配目标ID：{unchangedCount}\n受保护槽位：{protectedCount}\n未能替换：{totalCount - successCount - unchangedCount - protectedCount}\n有效个体：{totalCount}");
    }

    internal static (int successCount, int totalCount, int unchangedCount, int protectedCount) ReplaceAllPokemonOT(SaveFile sav, TrainerData trainerData)
    {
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

                var replaced = TryReplaceOT(pk, trainerData, sav);
                if (replaced != null)
                {
                    sav.SetBoxSlotAtIndex(replaced, box, slot);
                    successCount++;
                }
            }
        }

        return (successCount, totalCount, unchangedCount, protectedCount);
    }

    private static PKM? TryReplaceOT(PKM pk, TrainerData trainerData, SaveFile sav)
    {
        if (pk.Generation != pk.Format)
        {
            System.Diagnostics.Debug.WriteLine($"跳过不同世代的宝可梦: {pk.Species} (Gen {pk.Generation} != Format {pk.Format})");
            return null;
        }

        foreach (var clearTracker in GetTrackerProcessingModes(pk, sav))
        {
            if (IsSameVersionPair(pk, sav) || pk.Version == sav.Version)
            {
                var keepVersionResult = TryReplaceKeepVersion(pk, trainerData, sav, clearTracker);
                if (keepVersionResult != null)
                {
                    var trackerState = clearTracker ? "清除追踪码" : "保留追踪码";
                    System.Diagnostics.Debug.WriteLine($"成功替换（保持版本/{trackerState}）: {pk.Species} - {pk.Version}");
                    return keepVersionResult;
                }
            }

            // The same-version candidate was already evaluated above.
            if (pk.Version == sav.Version)
                continue;
            var withVersionResult = TryReplaceWithVersion(pk, trainerData, sav, clearTracker);
            if (withVersionResult != null)
            {
                var trackerState = clearTracker ? "清除追踪码" : "保留追踪码";
                System.Diagnostics.Debug.WriteLine($"成功替换（改变版本/{trackerState}）: {pk.Species} - {pk.Version} -> {sav.Version}");
                return withVersionResult;
            }
        }

        System.Diagnostics.Debug.WriteLine($"替换失败，保持原样: {pk.Species}");
        return null;
    }

    private static PKM? TryReplaceWithVersion(PKM pk, TrainerData trainerData, SaveFile sav, bool clearTracker)
        => TryReplaceCandidate(pk, trainerData, sav, clearTracker, changeVersion: true);

    private static PKM? TryReplaceKeepVersion(PKM pk, TrainerData trainerData, SaveFile sav, bool clearTracker)
        => TryReplaceCandidate(pk, trainerData, sav, clearTracker, changeVersion: false);

    private static PKM? TryReplaceCandidate(PKM pk, TrainerData trainerData, SaveFile sav, bool clearTracker, bool changeVersion)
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

        clone.CurrentHandler = (byte)(IsMatchingSaveTrainer(clone, sav) ? 0 : 1);
        ClearHandlerInfo(clone);
        ResetHandlerMemories(clone);

        if (pk.IsShiny)
            clone.PID = (uint)((clone.TID16 ^ clone.SID16 ^ (clone.PID & 0xFFFF) ^ pk.ShinyXor) << 16) | (clone.PID & 0xFFFF);

        // Changing an ID must not silently turn a non-shiny into a shiny, or vice versa.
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
    {
        var trainersPath = Path.Combine(Directory.GetCurrentDirectory(), "trainers");
        System.Diagnostics.Debug.WriteLine($"查找trainers文件夹: {trainersPath}");

        if (!Directory.Exists(trainersPath))
        {
            System.Diagnostics.Debug.WriteLine($"trainers文件夹不存在，使用存档数据");
            return new TrainerDataResult
            {
                Data = GetTrainerDataFromSave(sav),
                SourceVersion = sav.Version.ToString()
            };
        }

        var extension = GetFileExtensionForGeneration(sav);
        if (string.IsNullOrEmpty(extension))
        {
            System.Diagnostics.Debug.WriteLine($"无法确定文件扩展名，使用存档数据");
            return new TrainerDataResult
            {
                Data = GetTrainerDataFromSave(sav),
                SourceVersion = sav.Version.ToString()
            };
        }

        System.Diagnostics.Debug.WriteLine($"查找文件扩展名: *.{extension}");
        var files = Directory.GetFiles(trainersPath, $"*.{extension}", SearchOption.AllDirectories);
        System.Diagnostics.Debug.WriteLine($"找到 {files.Length} 个 .{extension} 文件");

        if (files.Length == 0)
        {
            if (IsPreSwitchGeneration(sav))
            {
                var warning = $"⚠️ 重要提示 ⚠️\n\n" +
                            $"当前存档是Switch前世代游戏（{GetVersionPairInfo(sav.Version)}）。\n\n" +
                            $"未在trainers文件夹中找到 .{extension} 文件。\n\n" +
                            $"请提供对应游戏的宝可梦文件（.{extension}格式）到trainers文件夹，\n" +
                            $"以便正确读取训练家信息。\n\n" +
                            $"现在将使用当前存档的训练家信息继续操作。";

                return new TrainerDataResult
                {
                    Data = GetTrainerDataFromSave(sav),
                    SourceVersion = sav.Version.ToString(),
                    Warning = warning
                };
            }

            System.Diagnostics.Debug.WriteLine($"未找到 .{extension} 文件，使用存档数据");
            return new TrainerDataResult
            {
                Data = GetTrainerDataFromSave(sav),
                SourceVersion = sav.Version.ToString()
            };
        }

        var latestFile = files
            .Select(f => new FileInfo(f))
            .OrderByDescending(f => f.LastWriteTime)
            .FirstOrDefault();

        if (latestFile == null)
        {
            System.Diagnostics.Debug.WriteLine($"无法获取最新文件，使用存档数据");
            return new TrainerDataResult
            {
                Data = GetTrainerDataFromSave(sav),
                SourceVersion = sav.Version.ToString()
            };
        }

        System.Diagnostics.Debug.WriteLine($"选择最新文件: {latestFile.Name} ({latestFile.LastWriteTime})");

        try
        {
            var data = File.ReadAllBytes(latestFile.FullName);
            System.Diagnostics.Debug.WriteLine($"读取文件字节数: {data.Length}");

            var pk = EntityFormat.GetFromBytes(data, prefer: EntityContext.None);

            if (pk == null)
            {
                System.Diagnostics.Debug.WriteLine($"无法解析文件: {latestFile.Name}，使用存档数据");
                return new TrainerDataResult
                {
                    Data = GetTrainerDataFromSave(sav),
                    SourceVersion = sav.Version.ToString()
                };
            }

            System.Diagnostics.Debug.WriteLine($"成功解析文件: {latestFile.Name}");
            System.Diagnostics.Debug.WriteLine($"宝可梦信息: Species={pk.Species}, Version={pk.Version}, OT={pk.OriginalTrainerName}, TID={pk.TID16}, SID={pk.SID16}, Language={pk.Language}, Gender={pk.OriginalTrainerGender}");

            string? warning = null;
            if (!IsSameVersionPair(pk, sav))
            {
                warning = $"⚠️ 版本不匹配警告 ⚠️\n\n" +
                         $"当前存档版本: {GetVersionPairInfo(sav.Version)}\n" +
                         $"trainers文件中的宝可梦版本: {GetVersionPairInfo(pk.Version)}\n\n" +
                         $"建议提供与存档相同版本对的宝可梦文件，\n" +
                         $"以确保最佳的替换效果。\n\n" +
                         $"使用不同版本对的训练家信息可能导致：\n" +
                         $"1. 部分宝可梦无法成功替换\n" +
                         $"2. 宝可梦的来源版本会被改变";
            }
            else if (IsPreSwitchGeneration(sav))
            {
                warning = $"ℹ️ 提示 ℹ️\n\n" +
                         $"当前使用的是Switch前世代游戏（{GetVersionPairInfo(sav.Version)}）的训练家信息。\n\n" +
                         $"宝可梦的来源版本将保持为原始版本（同版本对内）。";
            }

            var trainerData = new TrainerData
            {
                OT = pk.OriginalTrainerName,
                TID16 = pk.TID16,
                SID16 = pk.SID16,
                Gender = pk.OriginalTrainerGender,
                Language = pk.Language
            };

            System.Diagnostics.Debug.WriteLine($"从文件读取训练家数据成功: OT={trainerData.OT}, TID={trainerData.TID16}, SID={trainerData.SID16}");

            return new TrainerDataResult
            {
                Data = trainerData,
                SourceVersion = pk.Version.ToString(),
                Warning = warning
            };
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"读取文件失败: {ex.Message}");
            System.Diagnostics.Debug.WriteLine($"异常堆栈: {ex.StackTrace}");
            return new TrainerDataResult
            {
                Data = GetTrainerDataFromSave(sav),
                SourceVersion = sav.Version.ToString()
            };
        }
    }
}

