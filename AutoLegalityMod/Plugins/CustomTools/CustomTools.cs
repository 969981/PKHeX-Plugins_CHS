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
    public override string Name => "Custom Tools";
    public override int Priority => 1;

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        // Create parent menu item
        var parentMenu = new ToolStripMenuItem(Name) { Image = Resources.autolegalitymod };
        parentMenu.Name = "Menu_CustomTools";

        // Add sub-menu: Box OT Replacement
        var otReplaceMenu = new ToolStripMenuItem("Box OT Replacement") { Image = Resources.icon_ot_replace };
        otReplaceMenu.Click += ReplaceAllOT;
        otReplaceMenu.Name = "Menu_BoxOTReplace";
        parentMenu.DropDownItems.Add(otReplaceMenu);

        // Add sub-menu: Clear Box Trainer Trash
        var clearTrashMenu = new ToolStripMenuItem("Clear Box Trainer Trash") { Image = Resources.icon_clear_trash };
        clearTrashMenu.Click += ClearAllTrainerTrash;
        clearTrashMenu.Name = "Menu_ClearTrainerTrash";
        parentMenu.DropDownItems.Add(clearTrashMenu);

        // Add sub-menu: Legalize All Boxes
        var legalizeMenu = new ToolStripMenuItem("Legalize All Boxes") { Image = Resources.legalizeboxes };
        legalizeMenu.Click += LegalizeAllBoxes;
        legalizeMenu.Name = "Menu_LegalizeAllBoxes";
        parentMenu.DropDownItems.Add(legalizeMenu);

        // Add sub-menu: Set All Legal Ribbons for Boxes
        var ribbonsMenu = new ToolStripMenuItem("Set All Legal Ribbons for Boxes") { Image = Resources.icon_ribbons };
        ribbonsMenu.Click += SetAllRibbonsBoxes;
        ribbonsMenu.Name = "Menu_SetAllRibbonsBoxes";
        parentMenu.DropDownItems.Add(ribbonsMenu);

        // Add sub-menu: Set All Legal Relearn Moves for Boxes
        var relearnMenu = new ToolStripMenuItem("Set All Legal Relearn Moves for Boxes") { Image = Resources.icon_relearn_moves };
        relearnMenu.Click += SetAllRelearnMovesBoxes;
        relearnMenu.Name = "Menu_SetAllRelearnMovesBoxes";
        parentMenu.DropDownItems.Add(relearnMenu);

        // Add sub-menu: Set Completionist Status for Boxes
        var completionistMenu = new ToolStripMenuItem("Set Completionist Status for Boxes") { Image = Resources.livingdex };
        completionistMenu.Click += SetCompletionistStatusBoxes;
        completionistMenu.Name = "Menu_SetCompletionistStatusBoxes";
        parentMenu.DropDownItems.Add(completionistMenu);

        // Add sub-menu: Set Smart EVs & Nature for Boxes
        var smartStatMenu = new ToolStripMenuItem("Set Smart EVs & Nature for Boxes") { Image = Resources.icon_smart_evs };
        smartStatMenu.Click += SetSmartEVsNatureBoxes;
        smartStatMenu.Name = "Menu_SetSmartEVsNature";
        parentMenu.DropDownItems.Add(smartStatMenu);

        // Add sub-menu: Randomize Met Date for Boxes
        var randDateMenu = new ToolStripMenuItem("Randomize Met Date for Boxes") { Image = Resources.icon_random_date };
        randDateMenu.Click += RandomizeMetDateBoxes;
        randDateMenu.Name = "Menu_RandomizeMetDateBoxes";
        parentMenu.DropDownItems.Add(randDateMenu);

        // Add sub-menu: Convert All to Eggs
        var convertToEggMenu = new ToolStripMenuItem("Convert All to Eggs") { Image = Resources.livingdex };
        convertToEggMenu.Click += ConvertAllToEggs;
        convertToEggMenu.Name = "Menu_ConvertAllToEggs";
        parentMenu.DropDownItems.Add(convertToEggMenu);

        // Add sub-menu: Export Box Report
        var boxReportMenu = new ToolStripMenuItem("Export Box Report") { Image = Resources.exportboxtoshowdown };
        boxReportMenu.Click += ShowBoxReportDialog;
        boxReportMenu.Name = "Menu_ExportBoxReport";
        parentMenu.DropDownItems.Add(boxReportMenu);

        // Add parent menu to main menu
        modmenu.DropDownItems.Add(parentMenu);
    }
}
