using System.Runtime.CompilerServices;
using System.Windows.Forms;
using AutoModPlugins.Properties;
using PKHeX.Core;

// Expose internals to test project
[assembly: InternalsVisibleTo("AutoModTests")]

namespace AutoModPlugins;

/// <summary>
/// Custom Tools Plugin - Provides box-wide OT replacement and trainer trash byte clearing functionality.
/// 自制小工具 - 提供箱子精灵自ID替换和训练家垃圾字节清除功能。
/// </summary>
public partial class CustomTools : AutoModPlugin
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
}
