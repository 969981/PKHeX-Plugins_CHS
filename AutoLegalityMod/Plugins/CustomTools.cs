using AutoModPlugins.Properties;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("AutoModTests")]

namespace AutoModPlugins;

/// <summary>
/// Custom Tools Plugin - Provides box-wide OT replacement and trainer trash byte clearing functionality.
/// 自制小工具 - 提供箱子精灵自ID替换和训练家垃圾字节清除功能。
/// </summary>
public class CustomTools : AutoModPlugin
{
    public override string Name => "梦想佳小工具";
    public override int Priority => 1;

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        // 创建父菜单项
        var parentMenu = new ToolStripMenuItem(Name) { Image = Resources.autolegalitymod };
        parentMenu.Name = "Menu_CustomTools";

        // 添加子菜单：箱子自ID替换
        var otReplaceMenu = new ToolStripMenuItem("箱子自ID替换") { Image = Resources.exportboxtoshowdown };
        otReplaceMenu.Click += ReplaceAllOT;
        otReplaceMenu.Name = "Menu_BoxOTReplace";
        parentMenu.DropDownItems.Add(otReplaceMenu);

        // 添加子菜单：箱子训练家垃圾字节清除
        var clearTrashMenu = new ToolStripMenuItem("箱子训练家垃圾字节清除") { Image = Resources.upload };
        clearTrashMenu.Click += ClearAllTrainerTrash;
        clearTrashMenu.Name = "Menu_ClearTrainerTrash";
        parentMenu.DropDownItems.Add(clearTrashMenu);

        // 添加子菜单：箱子批量合法化
        var legalizeMenu = new ToolStripMenuItem("箱子批量合法化") { Image = Resources.legalizeboxes };
        legalizeMenu.Click += LegalizeAllBoxes;
        legalizeMenu.Name = "Menu_LegalizeAllBoxes";
        parentMenu.DropDownItems.Add(legalizeMenu);

        // 添加子菜单：箱子批量添加全合规缎带
        var ribbonsMenu = new ToolStripMenuItem("箱子批量添加全合规缎带") { Image = Resources.livingdex };
        ribbonsMenu.Click += SetAllRibbonsBoxes;
        ribbonsMenu.Name = "Menu_SetAllRibbonsBoxes";
        parentMenu.DropDownItems.Add(ribbonsMenu);

        // 添加子菜单：箱子批量设置全合规重学技能
        var relearnMenu = new ToolStripMenuItem("箱子批量设置全合规重学技能") { Image = Resources.exportboxtoshowdown };
        relearnMenu.Click += SetAllRelearnMovesBoxes;
        relearnMenu.Name = "Menu_SetAllRelearnMovesBoxes";
        parentMenu.DropDownItems.Add(relearnMenu);

        // 添加子菜单：箱子批量设置完美状态 (全缎带/亲密度/华丽属性)
        var completionistMenu = new ToolStripMenuItem("箱子批量设置完美状态") { Image = Resources.autolegalitymod };
        completionistMenu.Click += SetCompletionistStatusBoxes;
        completionistMenu.Name = "Menu_SetCompletionistStatusBoxes";
        parentMenu.DropDownItems.Add(completionistMenu);

        // 添加子菜单：箱子批量设置智能努力值与性格
        var smartStatMenu = new ToolStripMenuItem("箱子批量设置智能努力值与性格") { Image = Resources.autolegalitymod };
        smartStatMenu.Click += SetSmartEVsNatureBoxes;
        smartStatMenu.Name = "Menu_SetSmartEVsNature";
        parentMenu.DropDownItems.Add(smartStatMenu);

        // 添加子菜单：箱子批量随机相遇日期
        var randDateMenu = new ToolStripMenuItem("箱子批量随机相遇日期") { Image = Resources.autolegalitymod };
        randDateMenu.Click += RandomizeMetDateBoxes;
        randDateMenu.Name = "Menu_RandomizeMetDateBoxes";
        parentMenu.DropDownItems.Add(randDateMenu);

        // 将父菜单添加到主菜单
        modmenu.DropDownItems.Add(parentMenu);
    }

    /// <summary>
    /// Event handler to legalize all boxes.
    /// 批量合法化所有盒子的事件处理程序。
    /// </summary>
    /// <param name="sender">Event sender. / 事件发送者。</param>
    /// <param name="e">Event arguments. / 事件参数。</param>
    private void LegalizeAllBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否尝试合法化所有盒子中的非法宝可梦？\n\n" +
            "此操作将会：\n" +
            "1. 跳过已经合法的宝可梦\n" +
            "2. 尝试生成非法宝可梦的合法版本\n" +
            "3. 如果合法化失败，保持原样\n" +
            "4. 如果合法化成功，替换原始宝可梦");

        if (confirmResult != DialogResult.Yes)
            return;

        int count = sav.LegalizeBoxes();

        if (count <= 0)
        {
            WinFormsUtil.Alert("没有宝可梦被合法化。\n可能是所有宝可梦原本就是合法的，或者无法为非法宝可梦生成合法数据。");
        }
        else
        {
            SaveFileEditor.ReloadSlots();
            WinFormsUtil.Alert($"批量合法化完成！\n成功合法化了 {count} 只宝可梦。");
        }
    }

    /// <summary>
    /// Event handler to apply all legal ribbons to all boxes.
    /// 为所有盒子中的宝可梦批量添加所有合规缎带的事件处理程序。
    /// </summary>
    /// <param name="sender">Event sender. / 事件发送者。</param>
    /// <param name="e">Event arguments. / 事件参数。</param>
    private void SetAllRibbonsBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否为所有盒子中的宝可梦批量添加所有合规的缎带和标记？\n\n" +
            "此操作将会：\n" +
            "1. 自动识别并添加该宝可梦在当前存档下所有合法的缎带\n" +
            "2. 对于第 8/9 世代，还会尝试分配一个随机的合法标记 (Mark)");

        if (confirmResult != DialogResult.Yes)
            return;

        int count = 0;
        for (int i = 0; i < sav.BoxCount; i++)
        {
            var data = sav.GetBoxData(i);
            bool modified = false;
            for (int j = 0; j < data.Length; j++)
            {
                var pk = data[j];
                if (pk.Species == 0) continue;

                var la = new LegalityAnalysis(pk);
                var set = new ShowdownSet(pk);
                var enc = la.EncounterMatch;

                // SetSuggestedRibbons will call RibbonApplicator.SetAllValidRibbons internally
                // We pass true for allValid to ensure it applies them.
                pk.SetSuggestedRibbons(set, enc, true);

                // Heal to ensure checksum is refreshed and any HP-related issues are fixed (common in batch edits)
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
            WinFormsUtil.Alert($"批量缎带添加完成！\n处理了 {count} 只宝可梦。");
        }
        else
        {
            WinFormsUtil.Alert("没有宝可梦被处理。");
        }
    }

    /// <summary>
    /// Event handler to set four legal relearn moves to all boxes.
    /// 为所有盒子中的宝可梦批量设置四个合规重学技能的事件处理程序。
    /// </summary>
    /// <param name="sender">Event sender. / 事件发送者。</param>
    /// <param name="e">Event arguments. / 事件参数。</param>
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

    /// <summary>
    /// Event handler to replace OT for all Pokémon in boxes.
    /// 替换箱子中所有宝可梦 OT 的事件处理程序。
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
            "是：从trainers文件夹读取同版本对最新的宝可梦文件\n" +
            "否：使用当前存档的训练家信息\n" +
            "取消：取消操作");

        if (result == DialogResult.Cancel)
            return;

        bool useTrainerFolder = (result == DialogResult.Yes);

        // 获取训练家数据
        var trainerDataResult = GetTrainerData(sav, useTrainerFolder);

        if (trainerDataResult.Data == null)
        {
            WinFormsUtil.Alert("无法获取训练家数据！");
            return;
        }

        // 如果有警告信息，显示给用户
        if (!string.IsNullOrEmpty(trainerDataResult.Warning))
        {
            var warningResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
                trainerDataResult.Warning + "\n\n是否继续？");

            if (warningResult != DialogResult.Yes)
                return;
        }

        var trainerData = trainerDataResult.Data;

        // 显示训练家信息确认对话框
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
                         "2. 清除同版本对非HOME配信的追踪码\n" +
                         "3. 跳过不同版本对的宝可梦\n" +
                         "4. 只替换合法的宝可梦";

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
    /// Event handler to clear trainer trash bytes for all Pokémon in boxes.
    /// 清除箱子中所有宝可梦训练家垃圾字节的事件处理程序。
    /// </summary>
    /// <param name="sender">Event sender. / 事件发送者。</param>
    /// <param name="e">Event arguments. / 事件参数。</param>
    private void ClearAllTrainerTrash(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否清除所有盒子中宝可梦的训练家垃圾字节？\n\n" +
            "此操作将会清除OT和HT的垃圾数据。");

        if (confirmResult != DialogResult.Yes)
            return;

        int successCount = ClearAllTrainerTrashBytes(sav);

        // 刷新显示
        SaveFileEditor.ReloadSlots();

        WinFormsUtil.Alert($"垃圾字节清除完成！\n成功处理了 {successCount} 只宝可梦。");
    }

    /// <summary>
    /// Gets the version pair information string for display.
    /// 获取版本对信息字符串用于显示。
    /// </summary>
    /// <param name="version">Game Version. / 游戏版本。</param>
    /// <returns>Formatted version string. / 格式化的版本字符串。</returns>
    private static string GetVersionPairInfo(GameVersion version)
    {
        return version switch
        {
            GameVersion.SW => "剑（剑盾版本对）",
            GameVersion.SH => "盾（剑盾版本对）",
            GameVersion.BD => "晶灿钻石（BDSP版本对）",
            GameVersion.SP => "明亮珍珠（BDSP版本对）",
            GameVersion.PLA => "传说 阿尔宙斯（单版本）",
            GameVersion.GP => "Let's Go 皮卡丘（LGPE版本对）",
            GameVersion.GE => "Let's Go 伊布（LGPE版本对）",
            GameVersion.SL => "朱（朱紫版本对）",
            GameVersion.VL => "紫（朱紫版本对）",
            GameVersion.ZA => "传说 Z-A（单版本）",
            _ => version.ToString()
        };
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

        System.Diagnostics.Debug.WriteLine($"使用训练家数据: OT={trainerData.OT}, TID={trainerData.TID16}, SID={trainerData.SID16}, Language={trainerData.Language}, Gender={trainerData.Gender}");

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
        // 跳过不同世代的宝可梦（Generation != Format的情况）
        if (pk.Generation != pk.Format)
        {
            System.Diagnostics.Debug.WriteLine($"跳过不同世代的宝可梦: {pk.Species} (Gen {pk.Generation} != Format {pk.Format})");
            return null;
        }

        // 检查是否可以清除追踪码
        bool canClearTracker = CanClearHomeTracker(pk, sav);

        // 如果有追踪码但不能清除，则跳过
        if (pk is IHomeTrack ht && ht.HasTracker && !canClearTracker)
        {
            System.Diagnostics.Debug.WriteLine($"跳过HOME配信的宝可梦: {pk.Species}");
            return null;
        }

        // 优先尝试保持原版本（如果是同版本对）
        if (IsSameVersionPair(pk, sav))
        {
            var result = TryReplaceKeepVersion(pk, trainerData, sav, canClearTracker);
            if (result != null)
            {
                System.Diagnostics.Debug.WriteLine($"成功替换（保持版本）: {pk.Species} - {pk.Version}");
                return result;
            }
        }

        // 如果保持版本失败，尝试改变为存档版本
        var resultWithVersion = TryReplaceWithVersion(pk, trainerData, sav, canClearTracker);
        if (resultWithVersion != null)
        {
            System.Diagnostics.Debug.WriteLine($"成功替换（改变版本）: {pk.Species} - {pk.Version} -> {sav.Version}");
            return resultWithVersion;
        }

        System.Diagnostics.Debug.WriteLine($"替换失败，保持原样: {pk.Species}");
        return null;
    }

    /// <summary>
    /// Checks if the Home Tracker can be cleared for a Pokémon.
    /// 检查是否可以清除宝可梦的 Home 追踪码。
    /// </summary>
    /// <param name="pk">Pokemon object. / 宝可梦对象。</param>
    /// <param name="sav">Save file. / 存档文件。</param>
    /// <returns>True if tracker can be cleared, false otherwise. / 如果可以清除追踪码则返回 true，否则返回 false。</returns>
    private static bool CanClearHomeTracker(PKM pk, SaveFile sav)
    {
        // 检查是否是同版本对精灵
        if (!IsSameVersionPair(pk, sav))
            return false;

        // 检查是否是HOME特殊配信（不清除追踪码）
        if (IsHomeSpecialDistribution(pk))
            return false;

        return true;
    }

    /// <summary>
    /// Checks if the Pokémon version and save version are in the same version pair.
    /// 检查宝可梦版本和存档版本是否在同一版本对中。
    /// </summary>
    /// <param name="pk">Pokemon object. / 宝可梦对象。</param>
    /// <param name="sav">Save file. / 存档文件。</param>
    /// <returns>True if same version pair, false otherwise. / 如果是同一版本对则返回 true，否则返回 false。</returns>
    private static bool IsSameVersionPair(PKM pk, SaveFile sav)
    {
        var pkVersion = pk.Version;
        var savVersion = sav.Version;

        // 剑盾版本对
        if ((pkVersion is GameVersion.SW or GameVersion.SH) &&
            (savVersion is GameVersion.SW or GameVersion.SH))
            return true;

        // BDSP版本对
        if ((pkVersion is GameVersion.BD or GameVersion.SP) &&
            (savVersion is GameVersion.BD or GameVersion.SP))
            return true;

        // 阿尔宙斯（单版本）
        if (pkVersion == GameVersion.PLA && savVersion == GameVersion.PLA)
            return true;

        // LGPE版本对（Let's Go 皮卡丘/伊布）
        if ((pkVersion is GameVersion.GP or GameVersion.GE) &&
            (savVersion is GameVersion.GP or GameVersion.GE))
            return true;

        // 朱紫版本对
        if ((pkVersion is GameVersion.SL or GameVersion.VL) &&
            (savVersion is GameVersion.SL or GameVersion.VL))
            return true;

        // ZA（单版本）
        if (pkVersion == GameVersion.ZA && savVersion == GameVersion.ZA)
            return true;

        return false;
    }

    /// <summary>
    /// Checks if a save file is a pre-Switch generation (Gen 1-7, up to Ultra Sun/Moon).
    /// 检查存档文件是否是Switch前世代（第1-7世代，至究极日月）。
    /// </summary>
    /// <param name="sav">Save file. / 存档文件。</param>
    /// <returns>True if pre-Switch generation, false otherwise. / 如果是前 Switch 世代则返回 true，否则返回 false。</returns>
    private static bool IsPreSwitchGeneration(SaveFile sav)
    {
        // 7代但不是LGPE（GP/GE）才算前代
        return sav.Generation < 7 || (sav.Generation == 7 && sav.Version is not (GameVersion.GP or GameVersion.GE));
    }

    /// <summary>
    /// Checks if the Pokémon is a special Home distribution that should retain its tracker.
    /// 检查宝可梦是否是应保留其追踪码的特殊 Home 配信。
    /// </summary>
    /// <param name="pk">Pokemon object. / 宝可梦对象。</param>
    /// <returns>True if special distribution, false otherwise. / 如果是特殊配信则返回 true，否则返回 false。</returns>
    private static bool IsHomeSpecialDistribution(PKM pk)
    {
        // 检查是否是HOME追踪精灵
        if (pk is not IHomeTrack ht || !ht.HasTracker)
            return false;

        // 检查物种和形态，判断是否是HOME特殊配信
        // 玛机雅娜 (Magearna) - 全国图鉴编号 801 HOME
        if (pk.Species == (int)Species.Magearna && pk.MetLocation == 30018)
        {
            // 如果是剑盾的玛机雅娜可以清除
            if (pk.Version is GameVersion.SW or GameVersion.SH)
                return false;

            return true; // 其他版本的玛机雅娜不清除
        }

        // 闪光美洛耶塔 (Meloetta) - 全国图鉴编号 648 朱紫
        if ((pk.Species == (int)Species.Meloetta && pk.IsShiny) || pk.MetLocation == 40078)
            return true;

        // 闪光凯路迪欧 (Keldeo) - 全国图鉴编号 646 剑盾
        if ((pk.Species == (int)Species.Keldeo && pk.IsShiny) || pk.MetLocation == 40086)
            return true;

        // 闪光玛纳菲 (Manaphy) - 全国图鉴编号 490 BDSP
        if ((pk.Species == (int)Species.Manaphy && pk.IsShiny) || pk.MetLocation == 40086)
            return true;

        // 闪光眷恋云 (Enamorus) - 全国图鉴编号 905 LA
        if ((pk.Species == (int)Species.Enamorus && pk.IsShiny) || pk.MetLocation == 40086)
            return true;

        return false;
    }

    /// <summary>
    /// Tries to replace OT and change game version.
    /// 尝试替换OT并改变游戏版本。
    /// </summary>
    /// <param name="pk">Pokemon object. / 宝可梦对象。</param>
    /// <param name="trainerData">Trainer data. / 训练家数据。</param>
    /// <param name="sav">Save file. / 存档文件。</param>
    /// <param name="clearTracker">Whether to clear tracker. / 是否清除追踪码。</param>
    /// <returns>Modified Pokemon object or null. / 修改后的宝可梦对象或null。</returns>
    private static PKM? TryReplaceWithVersion(PKM pk, TrainerData trainerData, SaveFile sav, bool clearTracker)
    {
        var clone = pk.Clone();

        // 如果可以清除追踪码，则清除
        if (clearTracker && clone is IHomeTrack ht)
        {
            ht.Tracker = 0;
            System.Diagnostics.Debug.WriteLine($"清除追踪码: {pk.Species}");
        }

        ApplyTrainerInfo(clone, trainerData);

        bool isMysteryGift = clone.FatefulEncounter;
        if (!isMysteryGift)
        {
            clone.Language = trainerData.Language;
        }

        clone.Version = sav.Version;

        if (!pk.IsNicknamed)
            clone.ClearNickname();

        clone.CurrentHandler = (byte)(IsMatchingSaveTrainer(clone, sav) ? 0 : 1);

        ClearHandlerInfo(clone);
        ResetHandlerMemories(clone);

        if (pk.IsShiny)
        {
            clone.PID = (uint)((clone.TID16 ^ clone.SID16 ^ (clone.PID & 0xFFFF) ^ pk.ShinyXor) << 16) | (clone.PID & 0xFFFF);
        }

        clone.RefreshChecksum();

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
    /// <param name="clearTracker">Whether to clear tracker. / 是否清除追踪码。</param>
    /// <returns>Modified Pokemon object or null. / 修改后的宝可梦对象或null。</returns>
    private static PKM? TryReplaceKeepVersion(PKM pk, TrainerData trainerData, SaveFile sav, bool clearTracker)
    {
        var clone = pk.Clone();

        // 如果可以清除追踪码，则清除
        if (clearTracker && clone is IHomeTrack ht)
        {
            ht.Tracker = 0;
            System.Diagnostics.Debug.WriteLine($"清除追踪码: {pk.Species}");
        }

        ApplyTrainerInfo(clone, trainerData);

        bool isMysteryGift = clone.FatefulEncounter;
        if (!isMysteryGift)
        {
            clone.Language = trainerData.Language;
        }

        if (!pk.IsNicknamed)
            clone.ClearNickname();

        clone.CurrentHandler = (byte)(IsMatchingSaveTrainer(clone, sav) ? 0 : 1);

        ClearHandlerInfo(clone);
        ResetHandlerMemories(clone);

        if (pk.IsShiny)
        {
            clone.PID = (uint)((clone.TID16 ^ clone.SID16 ^ (clone.PID & 0xFFFF) ^ pk.ShinyXor) << 16) | (clone.PID & 0xFFFF);
        }

        clone.RefreshChecksum();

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

        var propName = t.GetProperty("HandlerName");
        if (propName != null && propName.CanWrite)
            propName.SetValue(clone, string.Empty);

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

        var propHTFriendship = t.GetProperty("HandlerFriendship");
        if (propHTFriendship != null && propHTFriendship.CanWrite)
            propHTFriendship.SetValue(clone, Convert.ChangeType(0, propHTFriendship.PropertyType));

        var propHTAffection = t.GetProperty("HandlerAffection");
        if (propHTAffection != null && propHTAffection.CanWrite)
            propHTAffection.SetValue(clone, Convert.ChangeType(0, propHTAffection.PropertyType));

        var propHTLanguage = t.GetProperty("HandlerLanguage");
        if (propHTLanguage != null && propHTLanguage.CanWrite)
            propHTLanguage.SetValue(clone, Convert.ChangeType(0, propHTLanguage.PropertyType));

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
    /// Clears trainer trash bytes for all Pokémon in boxes.
    /// 清除所有盒子中宝可梦的训练家垃圾字节。
    /// </summary>
    /// <param name="sav">Save file. / 存档文件。</param>
    /// <returns>Number of Pokémon modified. / 修改的宝可梦数量。</returns>
    private static int ClearAllTrainerTrashBytes(SaveFile sav)
    {
        int successCount = 0;

        for (int box = 0; box < sav.BoxCount; box++)
        {
            for (int slot = 0; slot < sav.BoxSlotCount; slot++)
            {
                var pk = sav.GetBoxSlotAtIndex(box, slot);
                if (pk.Species == 0 || !pk.ChecksumValid)
                    continue;

                var clone = pk.Clone();

                ClearOTTrash(clone, clone.OriginalTrainerName);

                if (clone is IHandlerUpdate)
                {
                    var t = clone.GetType();
                    var propName = t.GetProperty("HandlerName");
                    if (propName != null && propName.CanRead)
                    {
                        var htName = propName.GetValue(clone) as string ?? string.Empty;
                        ClearHTTrash(clone, htName);
                    }
                }

                clone.RefreshChecksum();

                sav.SetBoxSlotAtIndex(clone, box, slot);
                successCount++;
            }
        }

        return successCount;
    }

    /// <summary>
    /// Gets trainer data from save or trainers folder with version validation.
    /// 从存档或trainers文件夹获取训练家数据，包含版本验证。
    /// </summary>
    /// <param name="sav">Save file. / 存档文件。</param>
    /// <param name="useTrainerFolder">Whether to use trainer folder. / 是否使用trainers文件夹。</param>
    /// <returns>TrainerDataResult object. / TrainerDataResult 对象。</returns>
    private static TrainerDataResult GetTrainerData(SaveFile sav, bool useTrainerFolder)
    {
        if (useTrainerFolder)
        {
            return GetTrainerDataFromFolder(sav);
        }
        else
        {
            // return GetTrainerDataFromSave(sav);
            return new TrainerDataResult
            {
                Data = GetTrainerDataFromSave(sav),
                SourceVersion = sav.Version.ToString()
            };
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
    /// Gets trainer data from trainers folder with version checking and warnings.
    /// 从trainers文件夹获取训练家数据，包含版本检查和警告。
    /// </summary>
    /// <param name="sav">The save file. / 存档文件。</param>
    /// <returns>TrainerDataResult object containing data and potential warnings. / 包含数据和潜在警告的 TrainerDataResult 对象。</returns>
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
            // 如果是Switch前代游戏，给出特殊提示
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

            // 检查版本是否匹配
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
            // 如果是Switch前代游戏，额外提示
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

    private static void ClearHTTrash(PKM pk, string htName)
    {
        var t = pk.GetType();
        var propTrash = t.GetProperty("HandlerTrash") ?? t.GetProperty("HT_Trash");

        if (propTrash == null || !propTrash.CanWrite)
            return;

        var trash = propTrash.GetValue(pk) as byte[];
        if (trash == null)
            return;

        Array.Clear(trash, 0, trash.Length);

        int maxLength = trash.Length / 2;
        int actualLength = Math.Min(htName.Length, maxLength);

        for (int i = 0; i < actualLength; i++)
        {
            char value = htName[i];
            trash[i * 2] = (byte)value;
            trash[(i * 2) + 1] = (byte)(value >> 8);
        }

        if (actualLength < maxLength)
        {
            trash[actualLength * 2] = 0x00;
            trash[(actualLength * 2) + 1] = 0x00;
        }

        propTrash.SetValue(pk, trash);
    }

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

        // var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
        //     "是否为所有盒子中的宝可梦批量设置“完美状态”？\n\n" +
        //     "此操作将会尝试执行以下操作：\n" +
        //     "1. 亲密度与友好度 (Friendship/Affection) 设为 255 (若导致非法则回滚)\n" +
        //     "2. 华丽大赛属性 (Contest Stats) 设为 255 (若导致非法则回滚)\n" +
        //     "3. 自动添加所有合规的缎带与标记 (Ribbons/Marks)\n" +
        //     "4. 回复所有 HP/PP 并刷新状态");
        //
        // if (confirmResult != DialogResult.Yes)
        //     return;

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

    /// <summary>
    /// Event handler to apply smart EV spreads and Natures to all boxes based on species base stats.
    /// 为所有盒子中的宝可梦批量设置智能努力值与性格（基于种族值优势）。
    /// </summary>
    private void SetSmartEVsNatureBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否为所有盒子中的宝可梦批量设置“智能努力值与性格”？\n\n" +
            "系统将根据每只宝可梦的种族值自动判断其定位：\n" +
            "1. 物理/特殊速攻手：分配攻击与速度，对应性格/薄荷\n" +
            "2. 空间队手：低速宝可梦将分配 HP 与攻击，设置 0 速度个体，-速度性格\n" +
            "3. 坦克/盾牌：分配 HP 与双防，对应性格/薄荷\n\n" +
            "注意：此操作会覆盖现有的努力值与性格！");

        if (confirmResult != DialogResult.Yes)
            return;

        int count = 0;
        for (int i = 0; i < sav.BoxCount; i++)
        {
            var data = sav.GetBoxData(i);
            bool modified = false;
            for (int j = 0; j < data.Length; j++)
            {
                var pk = data[j];
                if (pk.Species == 0) continue;

                ApplySmartEVsNature(pk);
                count++;
                modified = true;
            }
            if (modified)
                sav.SetBoxData(data, i);
        }

        if (count > 0)
        {
            SaveFileEditor.ReloadSlots();
            WinFormsUtil.Alert($"智能分配完成！已处理 {count} 只宝可梦。");
        }
    }

    /// <summary>
    /// Applies smart EV/Nature assignment to a single PKM.
    /// 为单只宝可梦应用智能努力值与性格分配。
    /// </summary>
    internal static void ApplySmartEVsNature(PKM pk)
    {
        var archetype = GetArchetype(pk);
        ApplyArchetype(pk, archetype);
        pk.Heal();
    }

    /// <summary>
    /// Detects the best archetype for a Pokémon based on its base stats.
    /// 根据种族值检测宝可梦的最佳角色定位。
    /// </summary>
    internal static Archetype GetArchetype(PKM pk)
    {
        var pi = pk.PersonalInfo;
        int hp = pi.HP;
        int atk = pi.ATK;
        int def = pi.DEF;
        int spa = pi.SPA;
        int spd = pi.SPD;
        int spe = pi.SPE;

        // 1. Extreme Tanks (Prioritize over Sweepers for very high defensive stats)
        if (def > 120 && def > spd + 15) return Archetype.PhysicalTank;
        if (spd > 120 && spd > def + 15) return Archetype.SpecialTank;

        // 2. Trick Room threshold: Speed < 60
        bool isSlow = spe < 60;
        if (isSlow)
        {
            if (atk > spa + 15) return Archetype.TrickRoomPhysical;
            if (spa > atk + 15) return Archetype.TrickRoomSpecial;
            // Fall through for balanced slow mons
        }

        // 3. Mixed Sweepers (Both offensive stats high and very close)
        if (atk > 90 && spa > 90 && Math.Abs(atk - spa) <= 10) return Archetype.MixedSweeper;

        // 4. General Sweepers (Speed or very high single offensive stat)
        if (atk > spa + 15 && (spe >= 70 || atk > 100)) return Archetype.PhysicalSweeper;
        if (spa > atk + 15 && (spe >= 70 || spa > 100)) return Archetype.SpecialSweeper;

        // 5. Standard Tanks/Walls
        if (hp > 80 || def > 80 || spd > 80)
        {
            if (def > spd + 15) return Archetype.PhysicalTank;
            if (spd > def + 15) return Archetype.SpecialTank;
            return Archetype.Balanced; // If defensive but no clear bias
        }

        return Archetype.Balanced;
    }

    /// <summary>
    /// Applies the archetype template (EVs and Nature/StatNature) to the Pokémon.
    /// 将角色原型的模板（努力值和性格/能力性格）应用到宝可梦。
    /// </summary>
    internal static void ApplyArchetype(PKM pk, Archetype type)
    {
        // 1. Reset EVs
        Span<int> allZero = stackalloc int[6];
        for (int i = 0; i < 6; i++) allZero[i] = 0;
        pk.SetEVs(allZero);

        Span<int> evs = stackalloc int[6];
        for (int i = 0; i < 6; i++) evs[i] = 0;

        Nature targetNature = Nature.Serious;
        bool isTrickRoom = false;

        switch (type)
        {
            case Archetype.PhysicalSweeper:
                evs[1] = 252; evs[3] = 252; evs[5] = 4; // Atk, Spe, SpD
                targetNature = Nature.Jolly;
                break;
            case Archetype.SpecialSweeper:
                evs[4] = 252; evs[3] = 252; evs[5] = 4; // SpA, Spe, SpD
                targetNature = Nature.Timid;
                break;
            case Archetype.TrickRoomPhysical:
                evs[0] = 252; evs[1] = 252; evs[2] = 4; // HP, Atk, Def
                targetNature = Nature.Brave;
                isTrickRoom = true;
                break;
            case Archetype.TrickRoomSpecial:
                evs[0] = 252; evs[4] = 252; evs[5] = 4; // HP, SpA, SpD
                targetNature = Nature.Quiet;
                isTrickRoom = true;
                break;
            case Archetype.PhysicalTank:
                evs[0] = 252; evs[2] = 252; evs[5] = 4; // HP, Def, SpD
                targetNature = Nature.Impish;
                break;
            case Archetype.SpecialTank:
                evs[0] = 252; evs[5] = 252; evs[2] = 4; // HP, SpD, Def
                targetNature = Nature.Careful;
                break;
            case Archetype.MixedSweeper:
                evs[1] = 128; evs[4] = 128; evs[3] = 252; // Atk, SpA, Spe
                targetNature = Nature.Hasty;
                break;
            case Archetype.Balanced:
            default:
                evs[0] = 252; evs[2] = 128; evs[5] = 128; // HP, Def, SpD
                targetNature = Nature.Serious;
                break;
        }

        pk.SetEVs(evs);

        // 2. Trick Room IV adjustment
        if (isTrickRoom)
        {
            int origIV = pk.IV_SPE;
            pk.IV_SPE = 0;
            if (!new LegalityAnalysis(pk).Valid)
                pk.IV_SPE = origIV; // Revert if illegal (e.g. Gen 3/4 PID-IV link)
        }

        // 3. Nature / StatNature adjustment (Legality-First)
        Nature origNature = (Nature)pk.Nature;

        if (pk.Format >= 8)
        {
            pk.Nature = targetNature;
            pk.StatNature = targetNature;
            if (!new LegalityAnalysis(pk).Valid)
            {
                pk.Nature = origNature; // Revert original Nature (aesthetic), but keep StatNature
                pk.StatNature = targetNature;
            }
        }
        else
        {
            pk.Nature = targetNature;
            if (!new LegalityAnalysis(pk).Valid)
                pk.Nature = origNature; // Revert if illegal (Gen 3/4 PID-Nature link)
        }
    }

    /// <summary>
    /// Safely sets a property value via reflection.
    /// 通过反射安全地设置属性值。
    /// </summary>
    private static void SetPropertyValue(object obj, string? propName, object value)
    {
        if (propName == null) return;
        var prop = obj.GetType().GetProperty(propName);
        if (prop == null || !prop.CanWrite) return;
        try
        {
            var type = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
            var convertedValue = Convert.ChangeType(value, type);
            prop.SetValue(obj, convertedValue);
        }
        catch { /* ignore */ }
    }

    /// <summary>
    /// Safely gets a property value via reflection.
    /// 通过反射安全地获取属性值。
    /// </summary>
    private static object? GetPropertyValue(object obj, string? propName)
    {
        if (propName == null) return null;
        var prop = obj.GetType().GetProperty(propName);
        if (prop == null || !prop.CanRead) return null;
        try { return prop.GetValue(obj); }
        catch { return null; }
    }

    /// <summary>
    /// Archetypes for smart EV/Nature assignment.
    /// 智能努力值/性格分配的角色原型。
    /// </summary>
    public enum Archetype
    {
        PhysicalSweeper,
        SpecialSweeper,
        PhysicalTank,
        SpecialTank,
        TrickRoomPhysical,
        TrickRoomSpecial,
        MixedSweeper,
        Balanced
    }

    /// <summary>
    /// Trainer data class containing OT information.
    /// 训练家数据类，包含OT信息。
    /// </summary>
    private class TrainerData
    {
        public string OT { get; set; } = string.Empty;
        public ushort TID16 { get; set; }
        public ushort SID16 { get; set; }
        public int Gender { get; set; }
        public int Language { get; set; }
    }

    /// <summary>
    /// Result class for trainer data retrieval with version info and warnings.
    /// 训练家数据检索结果类，包含版本信息和警告。
    /// </summary>
    private class TrainerDataResult
    {
        public TrainerData? Data { get; set; }
        public string SourceVersion { get; set; } = string.Empty;
        public string? Warning { get; set; }
    }

    /// <summary>
    /// Event handler to randomize Met Date for all/selected boxes.
    /// 箱子批量随机相遇日期的事件处理程序。
    /// </summary>
    /// <param name="sender">Event sender. / 事件发送者。</param>
    /// <param name="e">Event arguments. / 事件参数。</param>
    private void RandomizeMetDateBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        using var prompt = new AutoModPlugins.GUI.RandomMetDateModifier(sav.BoxCount);
        if (prompt.ShowDialog() != DialogResult.OK)
            return;

        var startBox = prompt.ApplyToAllBoxes ? 0 : prompt.StartBox;
        var endBox = prompt.ApplyToAllBoxes ? sav.BoxCount - 1 : prompt.EndBox;
        var dateStart = prompt.StartDate;
        var dateEnd = prompt.EndDate;

        // Ensure dateStart <= dateEnd (handled in dialog, but safe to be sure)
        if (dateStart > dateEnd) (dateStart, dateEnd) = (dateEnd, dateStart);

        int range = (dateEnd - dateStart).Days;
        int count = 0;

        for (int i = startBox; i <= endBox; i++)
        {
            var data = sav.GetBoxData(i);
            bool modified = false;
            for (int j = 0; j < data.Length; j++)
            {
                var pk = data[j];
                if (pk.Species == 0 || !pk.ChecksumValid)
                    continue;

                // Gen 3 and below do not have Met Date
                if (pk.Format < 4)
                    continue;

                // Randomize date
                var randDays = Util.Rand.Next(range + 1);
                var newDate = dateStart.AddDays(randDays);
                var newDateOnly = DateOnly.FromDateTime(newDate);

                pk.MetDate = newDateOnly;
                // Also update Egg Met Date if present
                if (pk.EggLocation != 0 && pk.EggMetDate > pk.MetDate)
                    pk.EggMetDate = pk.MetDate;

                pk.Heal(); // Refresh checksum
                count++;
                modified = true;
            }
            if (modified)
                sav.SetBoxData(data, i);
        }

        if (count > 0)
        {
            SaveFileEditor.ReloadSlots();
            WinFormsUtil.Alert($"批量随机日期完成！\n处理了 {count} 只宝可梦。");
        }
        else
        {
            WinFormsUtil.Alert("没有宝可梦被处理。");
        }
    }
}
