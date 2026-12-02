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

        // Group box actions by intent so the second-level menu stays scannable.
        var legalizationMenu = new ToolStripMenuItem("Legalization & Battle Build") { Image = Resources.legalizeboxes };
        legalizationMenu.Name = "Menu_BoxLegalization";
        boxToolsMenu.DropDownItems.Add(legalizationMenu);

        var cleanupMenu = new ToolStripMenuItem("Cleanup & Repair") { Image = Resources.icon_clear_trash };
        cleanupMenu.Name = "Menu_BoxCleanup";
        boxToolsMenu.DropDownItems.Add(cleanupMenu);

        var clearBoxesMenu = new ToolStripMenuItem("Clear All Box Pokémon") { Image = Resources.icon_clear_trash };
        clearBoxesMenu.Click += ClearAllBoxPokemonMenu;
        clearBoxesMenu.Name = "Menu_ClearAllBoxPokemon";
        cleanupMenu.DropDownItems.Add(clearBoxesMenu);

        var attributesMenu = new ToolStripMenuItem("Gender & Eggs") { Image = Resources.icon_gender_random };
        attributesMenu.Name = "Menu_BoxAttributes";
        boxToolsMenu.DropDownItems.Add(attributesMenu);

        // Cleanup & Repair: identity, date, terminator, and tracker maintenance.
        var otReplaceMenu = new ToolStripMenuItem("Box OT Replacement") { Image = Resources.icon_ot_replace };
        otReplaceMenu.Click += ReplaceAllOT;
        otReplaceMenu.Name = "Menu_BoxOTReplace";
        cleanupMenu.DropDownItems.Add(otReplaceMenu);

        // Add sub-menu: Clear Box Trainer Trash
        var clearTrashMenu = new ToolStripMenuItem("Clear Box Trainer Trash") { Image = Resources.icon_clear_trash };
        clearTrashMenu.Click += ClearAllTrainerTrash;
        clearTrashMenu.Name = "Menu_ClearTrainerTrash";
        cleanupMenu.DropDownItems.Add(clearTrashMenu);

        // Add sub-menu: Fix Missing Final Terminator for Boxes
        var fixFinalTerminatorMenu = new ToolStripMenuItem("Fix Missing Final Terminator for Boxes") { Image = Resources.icon_fix_terminator };
        fixFinalTerminatorMenu.Click += FixMissingFinalTerminatorBoxes;
        fixFinalTerminatorMenu.Name = "Menu_FixMissingFinalTerminatorBoxes";
        cleanupMenu.DropDownItems.Add(fixFinalTerminatorMenu);

        // Legalization & Battle Build.
        var legalizeMenu = new ToolStripMenuItem("Legalize All Boxes") { Image = Resources.legalizeboxes };
        legalizeMenu.Click += LegalizeAllBoxes;
        legalizeMenu.Name = "Menu_LegalizeAllBoxes";
        legalizationMenu.DropDownItems.Add(legalizeMenu);

        var minimumLevelMenu = new ToolStripMenuItem("Set Minimum Legal Level for Boxes") { Image = Resources.legalizeboxes };
        minimumLevelMenu.Click += SetMinimumLegalLevelBoxes;
        minimumLevelMenu.Name = "Menu_SetMinimumLegalLevelBoxes";
        legalizationMenu.DropDownItems.Add(minimumLevelMenu);

        var recommendedMovesMenu = new ToolStripMenuItem("Set Recommended Moves for Boxes") { Image = Resources.icon_relearn_moves };
        recommendedMovesMenu.Click += SetRecommendedMovesBoxes;
        recommendedMovesMenu.Name = "Menu_SetRecommendedMovesBoxes";
        legalizationMenu.DropDownItems.Add(recommendedMovesMenu);

        // Add sub-menu: Set All Legal Ribbons for Boxes
        var ribbonsMenu = new ToolStripMenuItem("Set All Legal Ribbons for Boxes") { Image = Resources.icon_ribbons };
        ribbonsMenu.Click += SetAllRibbonsBoxes;
        ribbonsMenu.Name = "Menu_SetAllRibbonsBoxes";
        legalizationMenu.DropDownItems.Add(ribbonsMenu);

        // Add sub-menu: Set All Legal Relearn Moves for Boxes
        var relearnMenu = new ToolStripMenuItem("Set All Legal Relearn Moves for Boxes") { Image = Resources.icon_relearn_moves };
        relearnMenu.Click += SetAllRelearnMovesBoxes;
        relearnMenu.Name = "Menu_SetAllRelearnMovesBoxes";
        legalizationMenu.DropDownItems.Add(relearnMenu);

        // Add sub-menu: Set Completionist Status for Boxes
        var completionistMenu = new ToolStripMenuItem("Set Completionist Status for Boxes") { Image = Resources.livingdex };
        completionistMenu.Click += SetCompletionistStatusBoxes;
        completionistMenu.Name = "Menu_SetCompletionistStatusBoxes";
        legalizationMenu.DropDownItems.Add(completionistMenu);

        // Add sub-menu: Set Smart EVs & Nature for Boxes
        var smartStatMenu = new ToolStripMenuItem("Set Smart EVs & Nature for Boxes") { Image = Resources.icon_smart_evs };
        smartStatMenu.Click += SetSmartEVsNatureBoxes;
        smartStatMenu.Name = "Menu_SetSmartEVsNature";
        legalizationMenu.DropDownItems.Add(smartStatMenu);
        var cachedBuildMenu = new ToolStripMenuItem("本地 Smogon 推荐配置") { Name = "Menu_CachedSmogonBuildBoxes" };
        cachedBuildMenu.Click += (_, _) => RunCachedSmogonBuildBatch();
        legalizationMenu.DropDownItems.Add(cachedBuildMenu);
        var prefetchSmogonMenu = new ToolStripMenuItem("Smogon 配置预下载") { Name = "Menu_SmogonCachePrefetch" };
        prefetchSmogonMenu.Click += (_, _) => RunSmogonCachePrefetch();
        legalizationMenu.DropDownItems.Add(prefetchSmogonMenu);
        var hyperTrainingMenu = new ToolStripMenuItem("一键合法极限训练") { Name = "Menu_LegalHyperTrainingBoxes" };
        hyperTrainingMenu.Click += (_, _) => RunHyperTrainingBatch();
        legalizationMenu.DropDownItems.Add(hyperTrainingMenu);

        // Cleanup & Repair: metadata maintenance.
        var randDateMenu = new ToolStripMenuItem("Randomize Met Date for Boxes") { Image = Resources.icon_random_date };
        randDateMenu.Click += RandomizeMetDateBoxes;
        randDateMenu.Name = "Menu_RandomizeMetDateBoxes";
        cleanupMenu.DropDownItems.Add(randDateMenu);

        // Gender & Eggs.
        var convertToEggMenu = new ToolStripMenuItem("Convert All to Eggs") { Image = Resources.icon_convert_egg };
        convertToEggMenu.Click += ConvertAllToEggs;
        convertToEggMenu.Name = "Menu_ConvertAllToEggs";
        attributesMenu.DropDownItems.Add(convertToEggMenu);

        // Add sub-menu: Set All Male for Boxes
        var setMaleMenu = new ToolStripMenuItem("Set All Male for Boxes") { Image = Resources.icon_gender_male };
        setMaleMenu.Click += SetGenderMaleBoxes;
        setMaleMenu.Name = "Menu_SetGenderMaleBoxes";
        attributesMenu.DropDownItems.Add(setMaleMenu);

        // Add sub-menu: Set All Female for Boxes
        var setFemaleMenu = new ToolStripMenuItem("Set All Female for Boxes") { Image = Resources.icon_gender_female };
        setFemaleMenu.Click += SetGenderFemaleBoxes;
        setFemaleMenu.Name = "Menu_SetGenderFemaleBoxes";
        attributesMenu.DropDownItems.Add(setFemaleMenu);

        // Add sub-menu: Randomize Gender for Boxes
        var randGenderMenu = new ToolStripMenuItem("Randomize Gender for Boxes") { Image = Resources.icon_gender_random };
        randGenderMenu.Click += RandomizeGenderBoxes;
        randGenderMenu.Name = "Menu_RandomizeGenderBoxes";
        attributesMenu.DropDownItems.Add(randGenderMenu);

        // Add sub-menu: Flip Gender for Boxes
        var flipGenderMenu = new ToolStripMenuItem("Flip Gender for Boxes") { Image = Resources.icon_gender_flip };
        flipGenderMenu.Click += FlipGenderBoxes;
        flipGenderMenu.Name = "Menu_FlipGenderBoxes";
        attributesMenu.DropDownItems.Add(flipGenderMenu);

        // Attribute edits share the staged batch preview/commit pipeline.
        var shinyMenu = new ToolStripMenuItem("Set All Shiny for Boxes");
        shinyMenu.Name = "Menu_SetAllShinyBoxes";
        shinyMenu.Click += (_, _) => RunShinyAttributeBatch(true);
        attributesMenu.DropDownItems.Add(shinyMenu);
        var nonShinyMenu = new ToolStripMenuItem("Set All Non-Shiny for Boxes");
        nonShinyMenu.Name = "Menu_SetAllNonShinyBoxes";
        nonShinyMenu.Click += (_, _) => RunShinyAttributeBatch(false);
        attributesMenu.DropDownItems.Add(nonShinyMenu);
        string[] historicalNatureNames = ["勤奋", "怕寂寞", "勇敢", "固执", "顽皮", "大胆", "坦率", "悠闲", "淘气", "乐天",
            "胆小", "急躁", "认真", "爽朗", "天真", "内敛", "慢吞吞", "冷静", "害羞", "马虎", "温和", "温顺", "自大", "慎重", "浮躁"];
        var historicalNatureMenu = new ToolStripMenuItem("历史世代性格修改") { Name = "Menu_HistoricalNatureBoxes" };
        for (int n = 0; n < 25; n++)
        {
            var targetNature = (Nature)n;
            var natureItem = new ToolStripMenuItem(historicalNatureNames[n]) { Name = $"Menu_HistoricalNature{n}" };
            natureItem.Click += (_, _) =>
            {
                var mode = SelectHistoricalAttributeMode(true);
                if (mode is not null)
                    RunRegisteredAttributeBatch(BatchOperationRegistry.HistoricalNature,
                        new(Nature: targetNature, SearchMode: (AttributeSearchMode)mode.Value), $"历史性格 {targetNature}");
            };
            historicalNatureMenu.DropDownItems.Add(natureItem);
        }
        attributesMenu.DropDownItems.Add(historicalNatureMenu);

        var abilityMenu = new ToolStripMenuItem("Ability Slots for Boxes") { Name = "Menu_AbilitySlotsBoxes" };
        for (int i = 0; i < 3; i++)
        {
            int index = i;
            string label = index == 2 ? "Hidden Ability" : $"Ability {index + 1}";
            var item = new ToolStripMenuItem(label) { Name = $"Menu_SetAbilitySlot{index}" };
            item.Click += (_, _) => RunRegisteredAttributeBatch(BatchOperationRegistry.Ability,
                new(AbilityIndex: index), $"批量设置{label}");
            abilityMenu.DropDownItems.Add(item);
        }
        attributesMenu.DropDownItems.Add(abilityMenu);

        // Cleanup & Repair: tracker maintenance.
        var clearNativeTrackerMenu = new ToolStripMenuItem("Clear Native Tracker for Boxes") { Image = Resources.icon_tracker_native };
        clearNativeTrackerMenu.Click += ClearNativeTrackerBoxes;
        clearNativeTrackerMenu.Name = "Menu_ClearNativeTrackerBoxes";
        cleanupMenu.DropDownItems.Add(clearNativeTrackerMenu);

        // Add sub-menu: Clear All Trackers for Boxes
        var clearAllTrackerMenu = new ToolStripMenuItem("Clear All Trackers for Boxes") { Image = Resources.icon_tracker_clear_all };
        clearAllTrackerMenu.Click += ClearAllTrackerBoxes;
        clearAllTrackerMenu.Name = "Menu_ClearAllTrackerBoxes";
        cleanupMenu.DropDownItems.Add(clearAllTrackerMenu);

        AddBatchPresetMenu(parentMenu);
        AddBatchWorkflowMenu(parentMenu);
        AddBatchHistoryMenu(parentMenu);
        AddCollectionMenu(parentMenu);

        // Keep the report dialog as a direct Custom Tools action; it is not a batch mutation.
        var boxReportMenu = new ToolStripMenuItem("Export Box Report") { Image = Resources.icon_box_report };
        boxReportMenu.Click += ShowBoxReportDialog;
        boxReportMenu.Name = "Menu_ExportBoxReport";
        parentMenu.DropDownItems.Add(boxReportMenu);

        // Add parent menu to main menu
        modmenu.DropDownItems.Add(parentMenu);
    }
}
