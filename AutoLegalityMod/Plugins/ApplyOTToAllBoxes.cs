using AutoModPlugins.Properties;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AutoModPlugins;

/// <summary>
/// 自ID替换全部盒子 - 将所有盒子中的宝可梦替换为使用存档或trainers文件夹的训练家信息
/// </summary>
public class ApplyOTToAllBoxes : AutoModPlugin
{
    public override string Name => "自ID替换全部盒子";
    public override int Priority => 1;

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        var ctrl = new ToolStripMenuItem(Name) { Image = Resources.settings };
        ctrl.Click += ApplyOTToAll;
        ctrl.Name = "Menu_ApplyOTToAllBoxes";
        modmenu.DropDownItems.Add(ctrl);
    }

    private void ApplyOTToAll(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        // 确认操作
        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否对所有盒子中的宝可梦进行自ID替换？\n\n" +
            "此操作将会：\n" +
            "1. 使用当前存档的训练家信息（如果启用UseTrainerFolder则使用trainers文件夹）\n" +
            "2. 跳过有HOME追踪码的宝可梦\n" +
            "3. 跳过不同世代的宝可梦\n" +
            "4. 只替换合法的宝可梦");

        if (confirmResult != DialogResult.Yes)
            return;

        // 获取训练家数据
        bool useTrainerFolder = _settings.UseTrainerFolder;
        var trainerData = GetTrainerData(sav, useTrainerFolder);

        if (trainerData == null)
        {
            WinFormsUtil.Alert("无法获取训练家数据！");
            return;
        }

        // 执行替换
        var (successCount, totalCount) = ReplaceAllPokemonOT(sav, trainerData);

        // 刷新显示
        SaveFileEditor.ReloadSlots();

        WinFormsUtil.Alert($"自ID替换完成！\n成功替换了 {successCount}/{totalCount} 只宝可梦。");
    }

    /// <summary>
    /// 对存档中所有盒子的宝可梦进行自ID替换
    /// </summary>
    private static (int successCount, int totalCount) ReplaceAllPokemonOT(SaveFile sav, TrainerData trainerData)
    {
        int successCount = 0;
        int totalCount = 0;

        System.Diagnostics.Debug.WriteLine($"使用训练家数据: OT={trainerData.OT}, TID={trainerData.TID16}, SID={trainerData.SID16}, Language={trainerData.Language}, Gender={trainerData.Gender}");

        // 遍历所有盒子
        for (int box = 0; box < sav.BoxCount; box++)
        {
            for (int slot = 0; slot < sav.BoxSlotCount; slot++)
            {
                var pk = sav.GetBoxSlotAtIndex(box, slot);
                if (pk.Species == 0 || !pk.ChecksumValid)
                    continue;

                totalCount++;

                var replaced = TryReplaceOT(pk, trainerData);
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
    /// 尝试对单个宝可梦进行自ID替换
    /// </summary>
    private static PKM? TryReplaceOT(PKM pk, TrainerData trainerData)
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

        var clone = pk.Clone();

        // 应用训练家信息
        ApplyTrainerInfo(clone, trainerData);

        // 设置语言（如果不是神秘礼物则设置语言）
        bool isMysteryGift = clone.FatefulEncounter;
        if (!isMysteryGift)
        {
            clone.Language = trainerData.Language;
        }

        // 清除昵称（设置为该语言的种族名）
        if (!pk.IsNicknamed)
            clone.ClearNickname();

        // 清除handler信息 - 让它看起来像是OT从未交易过
        clone.CurrentHandler = 0; // 0 = OT是当前持有者

        // 清除HT相关信息
        ClearHandlerInfo(clone);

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
            System.Diagnostics.Debug.WriteLine($"成功替换: {pk.Species}");
            return clone;
        }

        // 如果不合法，返回null（保持原样）
        System.Diagnostics.Debug.WriteLine($"替换后不合法，保持原样: {pk.Species}");
        return null;
    }

    /// <summary>
    /// 清除Handler信息
    /// </summary>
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
    /// 获取训练家数据
    /// </summary>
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
    /// 从存档获取训练家数据
    /// </summary>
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
    /// 从trainers文件夹获取训练家数据
    /// </summary>
    private static TrainerData? GetTrainerDataFromFolder(SaveFile sav)
    {
        var trainersPath = Path.Combine(Directory.GetCurrentDirectory(), "trainers");
        if (!Directory.Exists(trainersPath))
        {
            System.Diagnostics.Debug.WriteLine($"trainers文件夹不存在: {trainersPath}，使用存档数据");
            return GetTrainerDataFromSave(sav);
        }

        // 根据存档世代确定文件扩展名
        var extension = GetFileExtensionForGeneration(sav);
        if (string.IsNullOrEmpty(extension))
        {
            System.Diagnostics.Debug.WriteLine($"无法确定文件扩展名，使用存档数据");
            return GetTrainerDataFromSave(sav);
        }

        // 查找对应世代的宝可梦文件
        var files = Directory.GetFiles(trainersPath, $"*.{extension}", SearchOption.AllDirectories);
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
            return GetTrainerDataFromSave(sav);

        // 读取宝可梦文件
        try
        {
            var data = File.ReadAllBytes(latestFile.FullName);
            var pk = EntityFormat.GetFromBytes(data, prefer: EntityContext.None);

            if (pk == null)
            {
                System.Diagnostics.Debug.WriteLine($"无法解析文件: {latestFile.Name}");
                return GetTrainerDataFromSave(sav);
            }

            System.Diagnostics.Debug.WriteLine($"从文件读取训练家数据: {latestFile.Name}");
            return new TrainerData
            {
                OT = pk.OriginalTrainerName,
                TID16 = pk.TID16,
                SID16 = pk.SID16,
                Gender = pk.OriginalTrainerGender,
                Language = pk.Language
            };
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"读取文件失败: {ex.Message}");
            return GetTrainerDataFromSave(sav);
        }
    }

    /// <summary>
    /// 根据世代获取文件扩展名
    /// </summary>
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
    /// 应用训练家信息到宝可梦
    /// </summary>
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
    /// 清除OT垃圾数据
    /// </summary>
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
