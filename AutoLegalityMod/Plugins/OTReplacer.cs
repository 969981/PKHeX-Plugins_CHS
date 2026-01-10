using AutoModPlugins.Properties;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AutoModPlugins;

/// <summary>
/// Plugin to replace OT details of Pokémon in boxes.
/// 替换盒子中宝可梦OT信息的插件。
/// </summary>
public class OTReplacer : AutoModPlugin
{
    public override string Name => "箱子精灵自ID替换";
    public override int Priority => 1;

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        // ⚠️ 如果要禁用此插件，请注释掉下面这4行代码 ⚠️
        //var ctrl = new ToolStripMenuItem(Name) { Image = Resources.settings };
        //ctrl.Click += ReplaceAllOT;
        //ctrl.Name = "Menu_OTReplacer";
        //modmenu.DropDownItems.Add(ctrl);
    }

    /// <summary>
    /// Event handler to replace all OT details.
    /// 替换所有OT信息的事件处理程序。
    /// </summary>
    /// <param name="sender">Event sender. / 事件发送者。</param>
    /// <param name="e">Event arguments. / 事件参数。</param>
    private void ReplaceAllOT(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        // 询问用户是否使用trainers文件夹
        var result = WinFormsUtil.Prompt(MessageBoxButtons.YesNoCancel,
            "是否使用trainers文件夹中的训练家信息？\n\n" +
            "是：从trainers文件夹读取同世代最新的宝可梦文件\n" +
            "否：使用当前存档的训练家信息\n" +
            "取消：取消操作");

        if (result == DialogResult.Cancel)
            return;

        bool useTrainerFolder = (result == DialogResult.Yes);

        // 获取训练家数据
        var trainerData = GetTrainerData(sav, useTrainerFolder);

        if (trainerData == null)
        {
            WinFormsUtil.Alert("无法获取训练家数据！");
            return;
        }

        // 显示训练家信息确认对话框
        var trainerInfo = $"训练家信息：\n\n" +
                         $"OT: {trainerData.OT}\n" +
                         $"TID: {trainerData.TID16:D5}\n" +
                         $"SID: {trainerData.SID16:D5}\n" +
                         $"性别: {(trainerData.Gender == 0 ? "男" : "女")}\n" +
                         $"语言: {GetLanguageName(trainerData.Language)}\n" +
                         $"数据来源: {(useTrainerFolder ? "trainers文件夹" : "当前存档")}\n\n" +
                         "是否继续进行自ID替换？\n\n" +
                         "此操作将会：\n" +
                         "1. 跳过有HOME追踪码的宝可梦\n" +
                         "2. 跳过不同世代的宝可梦\n" +
                         "3. 只替换合法的宝可梦";

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo, trainerInfo);

        if (confirmResult != DialogResult.Yes)
            return;

        // 执行替换
        var (successCount, totalCount) = ReplaceAllPokemonOT(sav, trainerData);

        // 刷新显示
        SaveFileEditor.ReloadSlots();

        WinFormsUtil.Alert($"自ID替换完成！\n成功替换了 {successCount}/{totalCount} 只宝可梦。");
    }

    /// <summary>
    /// Gets the language name from the ID.
    /// 获取语言ID对应的名称。
    /// </summary>
    /// <param name="language">Language ID. / 语言ID。</param>
    /// <returns>Language name. / 语言名称。</returns>
    private static string GetLanguageName(int language)
    {
        return language switch
        {
            1 => "日文",
            2 => "英文",
            3 => "法文",
            4 => "意大利文",
            5 => "德文",
            7 => "西班牙文",
            8 => "韩文",
            9 => "简体中文",
            10 => "繁体中文",
            _ => "未知"
        };
    }

    /// <summary>
    /// Replaces OT for all Pokémon in the save file.
    /// 对存档中所有盒子的宝可梦进行自ID替换。
    /// </summary>
    /// <param name="sav">Save file. / 存档文件。</param>
    /// <param name="trainerData">Trainer data to use. / 要使用的训练家数据。</param>
    /// <returns>Tuple of success count and total count. / 成功数量和总数的元组。</returns>
    private static (int successCount, int totalCount) ReplaceAllPokemonOT(SaveFile sav, TrainerData trainerData)
    {
        int successCount = 0;
        int totalCount = 0;

        System.Diagnostics.Debug.WriteLine($"使用训练家数据: OT={trainerData.OT}, TID={trainerData.TID16}, SID={trainerData.SID16}, Language={trainerData.Language}");

        // 遍历所有盒子
        for (int box = 0; box < sav.BoxCount; box++)
        {
            for (int slot = 0; slot < sav.BoxSlotCount; slot++)
            {
                var pk = sav.GetBoxSlotAtIndex(box, slot);
                if (pk.Species == 0 || !pk.ChecksumValid)
                    continue;

                totalCount++;

                var replaced = TryReplaceOT(pk, trainerData, sav);
                if (replaced != null)
                {
                    sav.SetBoxSlotAtIndex(replaced, box, slot);
                    successCount++;
                }
            }
        }

        return (successCount, totalCount);
    }

    /// <summary>
    /// Tries to replace the OT of a single Pokémon.
    /// 尝试对单个宝可梦进行自ID替换。
    /// </summary>
    /// <param name="pk">Pokemon object. / 宝可梦对象。</param>
    /// <param name="trainerData">Trainer data. / 训练家数据。</param>
    /// <param name="sav">Save file. / 存档文件。</param>
    /// <returns>Modified Pokemon object or null. / 修改后的宝可梦对象或null。</returns>
    private static PKM? TryReplaceOT(PKM pk, TrainerData trainerData, SaveFile sav)
    {
        // 跳过有追踪码的宝可梦（HOME追踪）
        if (pk is IHomeTrack ht && ht.HasTracker)
        {
            System.Diagnostics.Debug.WriteLine($"跳过有追踪码的宝可梦: {pk.Species}");
            return null;
        }

        // 跳过不同世代的宝可梦（Generation != Format的情况）
        if (pk.Generation != pk.Format)
        {
            System.Diagnostics.Debug.WriteLine($"跳过不同世代的宝可梦: {pk.Species} (Gen {pk.Generation} != Format {pk.Format})");
            return null;
        }

        // 先尝试改变版本
        var result = TryReplaceWithVersion(pk, trainerData, sav);
        if (result != null)
        {
            System.Diagnostics.Debug.WriteLine($"成功替换（改变版本）: {pk.Species}");
            return result;
        }

        // 如果改变版本失败，尝试不改变版本
        result = TryReplaceKeepVersion(pk, trainerData, sav);
        if (result != null)
        {
            System.Diagnostics.Debug.WriteLine($"成功替换（保持版本）: {pk.Species}");
            return result;
        }

        System.Diagnostics.Debug.WriteLine($"替换失败，保持原样: {pk.Species}");
        return null;
    }

    /// <summary>
    /// Tries to replace OT and change game version.
    /// 尝试替换OT并改变游戏版本。
    /// </summary>
    /// <param name="pk">Pokemon object. / 宝可梦对象。</param>
    /// <param name="trainerData">Trainer data. / 训练家数据。</param>
    /// <param name="sav">Save file. / 存档文件。</param>
    /// <returns>Modified Pokemon object or null. / 修改后的宝可梦对象或null。</returns>
    private static PKM? TryReplaceWithVersion(PKM pk, TrainerData trainerData, SaveFile sav)
    {
        var clone = pk.Clone();

        // 应用训练家信息
        ApplyTrainerInfo(clone, trainerData);

        // 设置语言（如果不是神秘礼物则设置语言）
        bool isMysteryGift = clone.FatefulEncounter;
        if (!isMysteryGift)
        {
            clone.Language = trainerData.Language;
        }

        // 设置游戏版本为目标版本
        clone.Version = sav.Version;

        // 清除昵称（设置为该语言的种族名）
        if (!pk.IsNicknamed)
            clone.ClearNickname();

        // 设置当前持有人：如果OT信息和存档训练家一致则为OT(0)，否则为HT(1)
        clone.CurrentHandler = (byte)(IsMatchingSaveTrainer(clone, sav) ? 0 : 1);

        // 清除HT相关信息
        ClearHandlerInfo(clone);

        // 重置HT记忆和友好度等信息
        ResetHandlerMemories(clone);

        // 如果是闪光，重新计算PID以保持闪光
        if (pk.IsShiny)
        {
            clone.PID = (uint)((clone.TID16 ^ clone.SID16 ^ (clone.PID & 0xFFFF) ^ pk.ShinyXor) << 16) | (clone.PID & 0xFFFF);
        }

        // 刷新校验和
        clone.RefreshChecksum();

        // 合法性检查
        var la = new LegalityAnalysis(clone);
        if (la.Valid)
        {
            return clone;
        }

        return null;
    }

    /// <summary>
    /// Tries to replace OT but keep the game version.
    /// 尝试替换OT但保持游戏版本。
    /// </summary>
    /// <param name="pk">Pokemon object. / 宝可梦对象。</param>
    /// <param name="trainerData">Trainer data. / 训练家数据。</param>
    /// <param name="sav">Save file. / 存档文件。</param>
    /// <returns>Modified Pokemon object or null. / 修改后的宝可梦对象或null。</returns>
    private static PKM? TryReplaceKeepVersion(PKM pk, TrainerData trainerData, SaveFile sav)
    {
        var clone = pk.Clone();

        // 应用训练家信息
        ApplyTrainerInfo(clone, trainerData);

        // 设置语言（如果不是神秘礼物则设置语言）
        bool isMysteryGift = clone.FatefulEncounter;
        if (!isMysteryGift)
        {
            clone.Language = trainerData.Language;
        }

        // 保持原版本不变

        // 清除昵称（设置为该语言的种族名）
        if (!pk.IsNicknamed)
            clone.ClearNickname();

        // 设置当前持有人：如果OT信息和存档训练家一致则为OT(0)，否则为HT(1)
        clone.CurrentHandler = (byte)(IsMatchingSaveTrainer(clone, sav) ? 0 : 1);

        // 清除HT相关信息
        ClearHandlerInfo(clone);

        // 重置HT记忆和友好度等信息
        ResetHandlerMemories(clone);

        // 如果是闪光，重新计算PID以保持闪光
        if (pk.IsShiny)
        {
            clone.PID = (uint)((clone.TID16 ^ clone.SID16 ^ (clone.PID & 0xFFFF) ^ pk.ShinyXor) << 16) | (clone.PID & 0xFFFF);
        }

        // 刷新校验和
        clone.RefreshChecksum();

        // 合法性检查
        var la = new LegalityAnalysis(clone);
        if (la.Valid)
        {
            return clone;
        }

        return null;
    }

    /// <summary>
    /// Checks if the Pokémon matches the save file's trainer.
    /// 检查宝可梦的训练家信息是否与存档的训练家匹配。
    /// </summary>
    /// <param name="pk">Pokemon object. / 宝可梦对象。</param>
    /// <param name="sav">Save file. / 存档文件。</param>
    /// <returns>True if matches, false otherwise. / 如果匹配则为true，否则为false。</returns>
    private static bool IsMatchingSaveTrainer(PKM pk, SaveFile sav)
    {
        return pk.OriginalTrainerName == sav.OT &&
               pk.TID16 == sav.TID16 &&
               pk.SID16 == sav.SID16;
    }

    /// <summary>
    /// Clears handler information from the Pokémon.
    /// 清除宝可梦的Handler信息。
    /// </summary>
    /// <param name="clone">Pokemon object to modify. / 要修改的宝可梦对象。</param>
    private static void ClearHandlerInfo(PKM clone)
    {
        if (clone is not IHandlerUpdate)
            return;

        var t = clone.GetType();

        // 清除HandlerName
        var propName = t.GetProperty("HandlerName");
        if (propName != null && propName.CanWrite)
            propName.SetValue(clone, string.Empty);

        // 清除HandlerGender
        var propGender = t.GetProperty("HandlerGender");
        if (propGender != null && propGender.CanWrite)
        {
            var genderValue = Convert.ChangeType(0, propGender.PropertyType);
            propGender.SetValue(clone, genderValue);
        }
    }

    /// <summary>
    /// Resets handler-related memories and friendship.
    /// 重置Handler相关的记忆和友好度信息。
    /// </summary>
    /// <param name="clone">Pokemon object to modify. / 要修改的宝可梦对象。</param>
    private static void ResetHandlerMemories(PKM clone)
    {
        var t = clone.GetType();

        // 清除HT记忆
        var propHTMemory = t.GetProperty("HandlerMemory");
        if (propHTMemory != null && propHTMemory.CanWrite)
            propHTMemory.SetValue(clone, Convert.ChangeType(0, propHTMemory.PropertyType));

        var propHTIntensity = t.GetProperty("HandlerMemoryIntensity");
        if (propHTIntensity != null && propHTIntensity.CanWrite)
            propHTIntensity.SetValue(clone, Convert.ChangeType(0, propHTIntensity.PropertyType));

        var propHTFeeling = t.GetProperty("HandlerMemoryFeeling");
        if (propHTFeeling != null && propHTFeeling.CanWrite)
            propHTFeeling.SetValue(clone, Convert.ChangeType(0, propHTFeeling.PropertyType));

        var propHTTextVar = t.GetProperty("HandlerMemoryVariable");
        if (propHTTextVar != null && propHTTextVar.CanWrite)
            propHTTextVar.SetValue(clone, Convert.ChangeType(0, propHTTextVar.PropertyType));

        // 清除HT友好度
        var propHTFriendship = t.GetProperty("HandlerFriendship");
        if (propHTFriendship != null && propHTFriendship.CanWrite)
            propHTFriendship.SetValue(clone, Convert.ChangeType(0, propHTFriendship.PropertyType));

        // 清除HT亲密度
        var propHTAffection = t.GetProperty("HandlerAffection");
        if (propHTAffection != null && propHTAffection.CanWrite)
            propHTAffection.SetValue(clone, Convert.ChangeType(0, propHTAffection.PropertyType));

        // 尝试清除其他可能的HT属性
        var propHTLanguage = t.GetProperty("HandlerLanguage");
        if (propHTLanguage != null && propHTLanguage.CanWrite)
            propHTLanguage.SetValue(clone, Convert.ChangeType(0, propHTLanguage.PropertyType));

        // Gen6/7的HT相关属性
        var propHT_Memory = t.GetProperty("HT_Memory");
        if (propHT_Memory != null && propHT_Memory.CanWrite)
            propHT_Memory.SetValue(clone, Convert.ChangeType(0, propHT_Memory.PropertyType));

        var propHT_Intensity = t.GetProperty("HT_Intensity");
        if (propHT_Intensity != null && propHT_Intensity.CanWrite)
            propHT_Intensity.SetValue(clone, Convert.ChangeType(0, propHT_Intensity.PropertyType));

        var propHT_Feeling = t.GetProperty("HT_Feeling");
        if (propHT_Feeling != null && propHT_Feeling.CanWrite)
            propHT_Feeling.SetValue(clone, Convert.ChangeType(0, propHT_Feeling.PropertyType));

        var propHT_TextVar = t.GetProperty("HT_TextVar");
        if (propHT_TextVar != null && propHT_TextVar.CanWrite)
            propHT_TextVar.SetValue(clone, Convert.ChangeType(0, propHT_TextVar.PropertyType));

        var propHT_Friendship = t.GetProperty("HT_Friendship");
        if (propHT_Friendship != null && propHT_Friendship.CanWrite)
            propHT_Friendship.SetValue(clone, Convert.ChangeType(0, propHT_Friendship.PropertyType));

        var propHT_Affection = t.GetProperty("HT_Affection");
        if (propHT_Affection != null && propHT_Affection.CanWrite)
            propHT_Affection.SetValue(clone, Convert.ChangeType(0, propHT_Affection.PropertyType));

        var propHT_Language = t.GetProperty("HT_Language");
        if (propHT_Language != null && propHT_Language.CanWrite)
            propHT_Language.SetValue(clone, Convert.ChangeType(0, propHT_Language.PropertyType));
    }

    /// <summary>
    /// Gets trainer data from folder or save file.
    /// 获取训练家数据（通过文件夹或存档）。
    /// </summary>
    /// <param name="sav">Save file. / 存档文件。</param>
    /// <param name="useTrainerFolder">Whether to use trainer folder. / 是否使用trainers文件夹。</param>
    /// <returns>Trainer data. / 训练家数据。</returns>
    private static TrainerData? GetTrainerData(SaveFile sav, bool useTrainerFolder)
    {
        if (useTrainerFolder)
        {
            return GetTrainerDataFromFolder(sav);
        }
        else
        {
            return GetTrainerDataFromSave(sav);
        }
    }

    /// <summary>
    /// Gets trainer data from the save file.
    /// 从存档获取训练家数据。
    /// </summary>
    /// <param name="sav">The save file. / 存档文件。</param>
    /// <returns>Trainer data derived from save. / 从存档派生的训练家数据。</returns>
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

    /// <summary>
    /// Gets trainer data from the trainers folder.
    /// 从trainers文件夹获取训练家数据。
    /// </summary>
    /// <param name="sav">The save file (used for version checking). / 存档文件（用于版本检查）。</param>
    /// <returns>Trainer data from file or save if not found. / 文件中的训练家数据，如果未找到则返回存档数据。</returns>
    private static TrainerData? GetTrainerDataFromFolder(SaveFile sav)
    {
        var trainersPath = Path.Combine(Directory.GetCurrentDirectory(), "trainers");

        System.Diagnostics.Debug.WriteLine($"查找trainers文件夹: {trainersPath}");

        if (!Directory.Exists(trainersPath))
        {
            System.Diagnostics.Debug.WriteLine($"trainers文件夹不存在，使用存档数据");
            return GetTrainerDataFromSave(sav);
        }

        // 根据存档世代确定文件扩展名
        var extension = GetFileExtensionForGeneration(sav);
        if (string.IsNullOrEmpty(extension))
        {
            System.Diagnostics.Debug.WriteLine($"无法确定文件扩展名，使用存档数据");
            return GetTrainerDataFromSave(sav);
        }

        System.Diagnostics.Debug.WriteLine($"查找文件扩展名: *.{extension}");

        // 查找对应世代的宝可梦文件
        var files = Directory.GetFiles(trainersPath, $"*.{extension}", SearchOption.AllDirectories);

        System.Diagnostics.Debug.WriteLine($"找到 {files.Length} 个 .{extension} 文件");

        if (files.Length == 0)
        {
            System.Diagnostics.Debug.WriteLine($"未找到 .{extension} 文件，使用存档数据");
            return GetTrainerDataFromSave(sav);
        }

        // 获取最新的文件
        var latestFile = files
            .Select(f => new FileInfo(f))
            .OrderByDescending(f => f.LastWriteTime)
            .FirstOrDefault();

        if (latestFile == null)
        {
            System.Diagnostics.Debug.WriteLine($"无法获取最新文件，使用存档数据");
            return GetTrainerDataFromSave(sav);
        }

        System.Diagnostics.Debug.WriteLine($"选择最新文件: {latestFile.Name} ({latestFile.LastWriteTime})");

        // 读取宝可梦文件
        try
        {
            var data = File.ReadAllBytes(latestFile.FullName);
            System.Diagnostics.Debug.WriteLine($"读取文件字节数: {data.Length}");

            var pk = EntityFormat.GetFromBytes(data, prefer: EntityContext.None);

            if (pk == null)
            {
                System.Diagnostics.Debug.WriteLine($"无法解析文件: {latestFile.Name}，使用存档数据");
                return GetTrainerDataFromSave(sav);
            }

            System.Diagnostics.Debug.WriteLine($"成功解析文件: {latestFile.Name}");
            System.Diagnostics.Debug.WriteLine($"宝可梦信息: Species={pk.Species}, OT={pk.OriginalTrainerName}, TID={pk.TID16}, SID={pk.SID16}, Language={pk.Language}, Gender={pk.OriginalTrainerGender}");

            var trainerData = new TrainerData
            {
                OT = pk.OriginalTrainerName,
                TID16 = pk.TID16,
                SID16 = pk.SID16,
                Gender = pk.OriginalTrainerGender,
                Language = pk.Language
            };

            System.Diagnostics.Debug.WriteLine($"从文件读取训练家数据成功: OT={trainerData.OT}, TID={trainerData.TID16}, SID={trainerData.SID16}");

            return trainerData;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"读取文件失败: {ex.Message}");
            System.Diagnostics.Debug.WriteLine($"异常堆栈: {ex.StackTrace}");
            return GetTrainerDataFromSave(sav);
        }
    }

    /// <summary>
    /// Gets the file extension for the given generation.
    /// 根据世代获取文件扩展名。
    /// </summary>
    /// <param name="sav">Save file. / 存档文件。</param>
    /// <returns>File extension string. / 文件扩展名字符串。</returns>
    private static string GetFileExtensionForGeneration(SaveFile sav)
    {
        return sav.Generation switch
        {
            1 => "pk1",
            2 => "pk2",
            3 => "pk3",
            4 => "pk4",
            5 => "pk5",
            6 => "pk6",
            7 => sav.Version switch
            {
                GameVersion.GP or GameVersion.GE or GameVersion.GO => "pb7",
                _ => "pk7"
            },
            8 => sav.Version switch
            {
                GameVersion.PLA => "pa8",
                GameVersion.BD or GameVersion.SP => "pb8",
                _ => "pk8"
            },
            9 => sav.Version switch
            {
                GameVersion.ZA => "pa9",
                _ => "pk9"
            },
            _ => string.Empty
        };
    }

    /// <summary>
    /// Applies trainer info to a Pokémon.
    /// 应用训练家信息到宝可梦。
    /// </summary>
    /// <param name="pk">Pokemon object. / 宝可梦对象。</param>
    /// <param name="trainerData">Trainer data to apply. / 要应用的训练家数据。</param>
    private static void ApplyTrainerInfo(PKM pk, TrainerData trainerData)
    {
        pk.OriginalTrainerName = trainerData.OT;
        pk.TID16 = trainerData.TID16;
        pk.SID16 = trainerData.SID16;
        pk.OriginalTrainerGender = (byte)trainerData.Gender;

        // 清除OT垃圾数据
        ClearOTTrash(pk, trainerData.OT);
    }

    /// <summary>
    /// Clears OT trash bytes.
    /// 清除OT垃圾数据。
    /// </summary>
    /// <param name="pk">Pokemon object. / 宝可梦对象。</param>
    /// <param name="otName">OT Name. / OT 名称。</param>
    private static void ClearOTTrash(PKM pk, string otName)
    {
        Span<byte> trash = pk.OriginalTrainerTrash;
        trash.Clear();

        int maxLength = trash.Length / 2;
        int actualLength = Math.Min(otName.Length, maxLength);

        for (int i = 0; i < actualLength; i++)
        {
            char value = otName[i];
            trash[i * 2] = (byte)value;
            trash[(i * 2) + 1] = (byte)(value >> 8);
        }

        if (actualLength < maxLength)
        {
            trash[actualLength * 2] = 0x00;
            trash[(actualLength * 2) + 1] = 0x00;
        }
    }

    private class TrainerData
    {
        public string OT { get; set; } = string.Empty;
        public ushort TID16 { get; set; }
        public ushort SID16 { get; set; }
        public int Gender { get; set; }
        public int Language { get; set; }
    }
}