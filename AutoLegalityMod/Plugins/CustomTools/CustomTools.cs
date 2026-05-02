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
        var parentMenu = new ToolStripMenuItem(Name) { Image = Resources.icon_custom_tools };
        parentMenu.Name = "Menu_CustomTools";

        // Create sub-menu: Box Tools
        var boxToolsMenu = new ToolStripMenuItem("Box Tools") { Image = Resources.icon_box_tools };
        boxToolsMenu.Name = "Menu_BoxTools";
        parentMenu.DropDownItems.Add(boxToolsMenu);

        // Add sub-menu: Box OT Replacement
        var otReplaceMenu = new ToolStripMenuItem("Box OT Replacement") { Image = Resources.icon_ot_replace };
        otReplaceMenu.Click += ReplaceAllOT;
        otReplaceMenu.Name = "Menu_BoxOTReplace";
        boxToolsMenu.DropDownItems.Add(otReplaceMenu);

        // Add sub-menu: Clear Box Trainer Trash
        var clearTrashMenu = new ToolStripMenuItem("Clear Box Trainer Trash") { Image = Resources.icon_clear_trash };
        clearTrashMenu.Click += ClearAllTrainerTrash;
        clearTrashMenu.Name = "Menu_ClearTrainerTrash";
        boxToolsMenu.DropDownItems.Add(clearTrashMenu);

        // Add sub-menu: Fix Missing Final Terminator for Boxes
        var fixFinalTerminatorMenu = new ToolStripMenuItem("Fix Missing Final Terminator for Boxes") { Image = Resources.icon_fix_terminator };
        fixFinalTerminatorMenu.Click += FixMissingFinalTerminatorBoxes;
        fixFinalTerminatorMenu.Name = "Menu_FixMissingFinalTerminatorBoxes";
        boxToolsMenu.DropDownItems.Add(fixFinalTerminatorMenu);

        // Add sub-menu: Legalize All Boxes
        var legalizeMenu = new ToolStripMenuItem("Legalize All Boxes") { Image = Resources.legalizeboxes };
        legalizeMenu.Click += LegalizeAllBoxes;
        legalizeMenu.Name = "Menu_LegalizeAllBoxes";
        boxToolsMenu.DropDownItems.Add(legalizeMenu);

        // Add sub-menu: Set All Legal Ribbons for Boxes
        var ribbonsMenu = new ToolStripMenuItem("Set All Legal Ribbons for Boxes") { Image = Resources.icon_ribbons };
        ribbonsMenu.Click += SetAllRibbonsBoxes;
        ribbonsMenu.Name = "Menu_SetAllRibbonsBoxes";
        boxToolsMenu.DropDownItems.Add(ribbonsMenu);

        // Add sub-menu: Set All Legal Relearn Moves for Boxes
        var relearnMenu = new ToolStripMenuItem("Set All Legal Relearn Moves for Boxes") { Image = Resources.icon_relearn_moves };
        relearnMenu.Click += SetAllRelearnMovesBoxes;
        relearnMenu.Name = "Menu_SetAllRelearnMovesBoxes";
        boxToolsMenu.DropDownItems.Add(relearnMenu);

        // Add sub-menu: Set Completionist Status for Boxes
        var completionistMenu = new ToolStripMenuItem("Set Completionist Status for Boxes") { Image = Resources.livingdex };
        completionistMenu.Click += SetCompletionistStatusBoxes;
        completionistMenu.Name = "Menu_SetCompletionistStatusBoxes";
        boxToolsMenu.DropDownItems.Add(completionistMenu);

        // Add sub-menu: Set Smart EVs & Nature for Boxes
        var smartStatMenu = new ToolStripMenuItem("Set Smart EVs & Nature for Boxes") { Image = Resources.icon_smart_evs };
        smartStatMenu.Click += SetSmartEVsNatureBoxes;
        smartStatMenu.Name = "Menu_SetSmartEVsNature";
        boxToolsMenu.DropDownItems.Add(smartStatMenu);

        // Add sub-menu: Randomize Met Date for Boxes
        var randDateMenu = new ToolStripMenuItem("Randomize Met Date for Boxes") { Image = Resources.icon_random_date };
        randDateMenu.Click += RandomizeMetDateBoxes;
        randDateMenu.Name = "Menu_RandomizeMetDateBoxes";
        boxToolsMenu.DropDownItems.Add(randDateMenu);

        // Add sub-menu: Convert All to Eggs
        var convertToEggMenu = new ToolStripMenuItem("Convert All to Eggs") { Image = Resources.icon_convert_egg };
        convertToEggMenu.Click += ConvertAllToEggs;
        convertToEggMenu.Name = "Menu_ConvertAllToEggs";
        boxToolsMenu.DropDownItems.Add(convertToEggMenu);

        // Add sub-menu: Set All Male for Boxes
        var setMaleMenu = new ToolStripMenuItem("Set All Male for Boxes") { Image = Resources.icon_gender_male };
        setMaleMenu.Click += SetGenderMaleBoxes;
        setMaleMenu.Name = "Menu_SetGenderMaleBoxes";
        boxToolsMenu.DropDownItems.Add(setMaleMenu);

        // Add sub-menu: Set All Female for Boxes
        var setFemaleMenu = new ToolStripMenuItem("Set All Female for Boxes") { Image = Resources.icon_gender_female };
        setFemaleMenu.Click += SetGenderFemaleBoxes;
        setFemaleMenu.Name = "Menu_SetGenderFemaleBoxes";
        boxToolsMenu.DropDownItems.Add(setFemaleMenu);

        // Add sub-menu: Randomize Gender for Boxes
        var randGenderMenu = new ToolStripMenuItem("Randomize Gender for Boxes") { Image = Resources.icon_gender_random };
        randGenderMenu.Click += RandomizeGenderBoxes;
        randGenderMenu.Name = "Menu_RandomizeGenderBoxes";
        boxToolsMenu.DropDownItems.Add(randGenderMenu);

        // Add sub-menu: Flip Gender for Boxes
        var flipGenderMenu = new ToolStripMenuItem("Flip Gender for Boxes") { Image = Resources.icon_gender_flip };
        flipGenderMenu.Click += FlipGenderBoxes;
        flipGenderMenu.Name = "Menu_FlipGenderBoxes";
        boxToolsMenu.DropDownItems.Add(flipGenderMenu);

        // Add sub-menu: Clear Native Tracker for Boxes
        var clearNativeTrackerMenu = new ToolStripMenuItem("Clear Native Tracker for Boxes") { Image = Resources.icon_tracker_native };
        clearNativeTrackerMenu.Click += ClearNativeTrackerBoxes;
        clearNativeTrackerMenu.Name = "Menu_ClearNativeTrackerBoxes";
        boxToolsMenu.DropDownItems.Add(clearNativeTrackerMenu);

        // Add sub-menu: Clear All Trackers for Boxes
        var clearAllTrackerMenu = new ToolStripMenuItem("Clear All Trackers for Boxes") { Image = Resources.icon_tracker_clear_all };
        clearAllTrackerMenu.Click += ClearAllTrackerBoxes;
        clearAllTrackerMenu.Name = "Menu_ClearAllTrackerBoxes";
        boxToolsMenu.DropDownItems.Add(clearAllTrackerMenu);

        // Add sub-menu: Export Box Report
        var boxReportMenu = new ToolStripMenuItem("Export Box Report") { Image = Resources.icon_box_report };
        boxReportMenu.Click += ShowBoxReportDialog;
        boxReportMenu.Name = "Menu_ExportBoxReport";
        parentMenu.DropDownItems.Add(boxReportMenu);

        // Add parent menu to main menu
        modmenu.DropDownItems.Add(parentMenu);
    }
}
