using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

public partial class CustomTools
{
    /// <summary>
    /// Event handler for Convert All to Eggs menu item.
    /// 将所有盒子中的宝可梦转换为蛋的事件处理程序。
    /// </summary>
    private void ConvertAllToEggs(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        // Check if the game version supports eggs
        // 检查游戏版本是否支持蛋
        if (IsNoEggGame(sav.Version))
        {
            WinFormsUtil.Alert("当前存档的游戏版本不支持蛋！\n\n" +
                "以下游戏没有繁殖系统：\n" +
                "• 传说 阿尔宙斯（PLA）\n" +
                "• 传说 Z-A（ZA）\n" +
                "• Let's Go 皮卡丘/伊布（LGPE）\n" +
                "• 竞技场/牧场/神秘大陆等衍生游戏");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否将所有盒子中的宝可梦转换为蛋？\n\n" +
            "此操作将会：\n" +
            "1. 将进化后的宝可梦还原为最初形态（如喷火龙→小火龙蛋）\n" +
            "2. 尝试保留原有宝可梦的异色状态\n" +
            "3. 跳过不能生蛋的宝可梦（神兽、传说等）\n" +
            "4. 跳过已有HOME追踪码的宝可梦\n" +
            "5. 跳过蛋本身");

        if (confirmResult != DialogResult.Yes)
            return;

        var result = ConvertBoxesToEggs(sav);

        SaveFileEditor.ReloadSlots();

        var failedInfo = result.FailedSpecies.Count > 0 
            ? $"\n\n未能转换的物种：{string.Join(", ", result.FailedSpecies.Distinct())}" 
            : "";
            
        WinFormsUtil.Alert($"转换完成！\n\n" +
            $"成功转换：{result.ConvertedCount} 只\n" +
            $"跳过（不支持蛋）：{result.SkippedNoEgg} 只\n" +
            $"跳过（有追踪码）：{result.SkippedTracker} 只\n" +
            $"跳过（蛋/空位）：{result.SkippedEggOrEmpty} 只" + failedInfo);
    }

    /// <summary>
    /// Convert all Pokémon in boxes to eggs.
    /// 将所有盒子中的宝可梦转换为蛋。
    /// </summary>
    private static EggConversionResult ConvertBoxesToEggs(SaveFile sav)
    {
        var result = new EggConversionResult();

        for (int box = 0; box < sav.BoxCount; box++)
        {
            var boxData = sav.GetBoxData(box);
            bool modified = false;

            for (int slot = 0; slot < boxData.Length; slot++)
            {
                var pk = boxData[slot];
                
                // Skip empty slots and existing eggs
                // 跳过空位和蛋
                if (pk.Species == 0 || pk.IsEgg)
                {
                    result.SkippedEggOrEmpty++;
                    continue;
                }

                // Skip Pokémon with HOME tracker
                // 跳过有追踪码的宝可梦
                if (pk is IHomeTrack ht && ht.HasTracker)
                {
                    result.SkippedTracker++;
                    System.Diagnostics.Debug.WriteLine($"跳过有追踪码的宝可梦: {(Species)pk.Species}");
                    continue;
                }

                // Try to convert to egg
                // 尝试转换为蛋
                var egg = TryConvertToEgg(sav, pk, out var canConvert);
                if (canConvert && egg != null)
                {
                    boxData[slot] = egg;
                    result.ConvertedCount++;
                    modified = true;
                    System.Diagnostics.Debug.WriteLine($"成功转换: {(Species)pk.Species} -> {(Species)egg.Species} 蛋");
                }
                else
                {
                    result.SkippedNoEgg++;
                    result.FailedSpecies.Add(((Species)pk.Species).ToString());
                    System.Diagnostics.Debug.WriteLine($"无法转换: {(Species)pk.Species}");
                }
            }

            if (modified)
                sav.SetBoxData(boxData, box);
        }

        return result;
    }

    /// <summary>
    /// Check if the game version does not support eggs (no breeding system).
    /// 检查游戏版本是否不支持蛋（没有繁殖系统）。
    /// </summary>
    private static bool IsNoEggGame(GameVersion version)
    {
        return version switch
        {
            // Games without breeding system
            // 没有繁殖系统的游戏
            GameVersion.PLA => true,      // 传说 阿尔宙斯
            GameVersion.ZA => true,       // 传说 Z-A
            GameVersion.GP => true,       // Let's Go 皮卡丘
            GameVersion.GE => true,       // Let's Go 伊布
            
            // Stadium / Ranch / other spin-offs
            // 竞技场/牧场/其他衍生游戏
            GameVersion.Stadium => true,
            GameVersion.Stadium2 => true,
            GameVersion.CXD => true,      // Colosseum/XD
            GameVersion.BATREV => true,   // Battle Revolution
            GameVersion.ORASDEMO => true,
            GameVersion.GO => true,       // Pokémon GO
            
            _ => false,
        };
    }

    /// <summary>
    /// Try to convert a Pokémon to its base form egg.
    /// 尝试将宝可梦转换为最初形态的蛋。
    /// </summary>
    private static PKM? TryConvertToEgg(SaveFile sav, PKM pk, out bool canConvert)
    {
        canConvert = false;

        try
        {
            // Build Showdown text to generate egg
            // The GenerateEgg method will automatically find the base species
            // 构建 Showdown 文本来生成蛋
            // GenerateEgg 方法会自动找到最初形态
            var strings = GameInfo.GetStrings("en");
            var speciesName = strings.Species[pk.Species];
            var showdownText = $"{speciesName}\nLevel: 1";

            // Try to preserve shiny status
            // 尝试保留异色状态
            if (pk.IsShiny)
                showdownText += "\nShiny: Yes";

            var set = new ShowdownSet(showdownText);
            var regen = new RegenTemplate(set);
            regen.Regen.Extra.Egg = true; // Force egg generation

            var egg = sav.GenerateEgg(regen, out var genResult);

            if (genResult == LegalizationResult.Regenerated && egg.IsEgg)
            {
                // Verify the egg is legal
                // 验证蛋是否合法
                var la = new LegalityAnalysis(egg);
                if (la.Valid)
                {
                    canConvert = true;
                    return egg;
                }

                System.Diagnostics.Debug.WriteLine($"生成的蛋不合法: {(Species)egg.Species}, 报告: {la.Report(false)}");
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"转换失败: {(Species)pk.Species}, 错误: {ex.Message}");
        }

        return null;
    }

    /// <summary>
    /// Result of the convert to egg operation.
    /// 转换为蛋操作的结果。
    /// </summary>
    private sealed class EggConversionResult
    {
        public int ConvertedCount { get; set; }
        public int SkippedNoEgg { get; set; }
        public int SkippedTracker { get; set; }
        public int SkippedEggOrEmpty { get; set; }
        public List<string> FailedSpecies { get; } = [];
    }
}
