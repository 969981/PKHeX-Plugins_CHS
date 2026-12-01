using System;
using System.Diagnostics;
using System.Windows.Forms;
using AutoModPlugins.Properties;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

/// <summary>
/// Plugin to legalize Pokémon in boxes.
/// 合法化盒子中宝可梦的插件。
/// </summary>
public class LegalizeBoxes : AutoModPlugin
{
    public override string Name => "Legalize Active Pokemon";
    public override int Priority => 1;

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        var ctrl = new ToolStripMenuItem(Name) { Image = WinFormsUtil.GetIconForTheme(Resources.legalizeboxes, Application.IsDarkModeEnabled) };
        ctrl.Click += Legalize;
        ctrl.Name = "Menu_LegalizeBoxes";
        modmenu.DropDownItems.Add(ctrl);
    }

    /// <summary>
    /// Event handler to legalize Pokémon. Supports modifying current box or all boxes based on modifier keys.
    /// 合法化宝可梦的事件处理程序。支持根据修饰键修改当前盒子或所有盒子。
    /// </summary>
    /// <param name="sender">Event sender. / 事件发送者。</param>
    /// <param name="e">Event arguments. / 事件参数。</param>
    private void Legalize(object? sender, EventArgs e)
    {
        try
        {
            var box = (Control.ModifierKeys & Keys.Control) == Keys.Control;
            if (!box)
            {
                LegalizeActive();
                return;
            }

            var all = (Control.ModifierKeys & Keys.Shift) == Keys.Shift;
            if (!all)
            {
                LegalizeCurrent();
            }
            else
            {
                LegalizeAllBoxes();
            }
        }
        catch (MissingMethodException)
        {
            var msg = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("ALM_Error_Mismatch", "The PKHeX-Plugins version does not match the PKHeX version.\nRefer to the Wiki for how to fix this error.\n\nThe current ALM Version is {0}\nThe current PKHeX Version is {1}");
            var errorstr = string.Format(msg, ALMVersion.Versions.AlmVersionCurrent, ALMVersion.Versions.CoreVersionCurrent);

            var error = WinFormsUtil.ALMErrorBasic(errorstr);
            error.ShowDialog();

            var res = error.DialogResult;
            if (res == DialogResult.Retry)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "https://github.com/santacrab2/PKHeX-Plugins/wiki/Installing-PKHeX-Plugins",
                    UseShellExecute = true,
                });
            }
        }
    }

    private void LegalizeCurrent()
    {
        var sav = SaveFileEditor.SAV;
        ShowBatchReport(sav, sav.LegalizeBoxWithReport(sav.CurrentBox, _settings.RepairPolicy));
    }

    private void LegalizeAllBoxes()
    {
        var sav = SaveFileEditor.SAV;
        ShowBatchReport(sav, sav.LegalizeBoxesWithReport(_settings.RepairPolicy));
    }

    private void ShowBatchReport(SaveFile sav, RepairBatchReport report)
    {
        if (report.Repaired > 0)
            SaveFileEditor.ReloadSlots();
        using var dialog = new GUI.RepairBatchDialog(sav, report, () => SaveFileEditor.SAV);
        dialog.ShowDialog();
        if (dialog.SelectionAttempted)
            SaveFileEditor.ReloadSlots();
    }

    private void LegalizeActive()
    {
        var pk = PKMEditor.PreparePKM();
        var la = new LegalityAnalysis(pk);
        if (la.Valid)
        {
            return; // already valid, don't modify it
        }

        var sav = SaveFileEditor.SAV;
        var policy = _settings.RepairPolicy;
        var result = sav.LegalizeWithTrashAndTerminator(pk, policy, out var path, la);

        // Explicit choice for identity-oriented policies; batch never selects a candidate.
        if ((policy is RepairRegenerationPolicy.LocalOnly or RepairRegenerationPolicy.PreferIdentity) &&
            !new LegalityAnalysis(result).Valid)
        {
            var reports = new System.Collections.Generic.List<RepairAmbiguityReport>();
            foreach (var field in Enum.GetValues<RepairDiagnosticField>())
            {
                var report = RepairAmbiguityDiagnostic.Inspect(pk, field);
                if (report.Eligible && report.Complete && report.Candidates.Length != 0)
                    reports.Add(report);
            }
            if (reports.Count != 0)
            {
                using var dialog = new GUI.RepairCandidateDialog(pk, reports);
                if (dialog.ShowDialog() != DialogResult.OK)
                    return;
                var selected = RepairAmbiguityDiagnostic.TryCreateSelected(pk, dialog.SelectedField, dialog.SelectedValue);
                if (selected is null)
                {
                    WinFormsUtil.Alert("候选重新验证失败，原始个体未修改。 / Candidate revalidation failed; original Pokémon unchanged.");
                    return;
                }
                result = selected;
                path = RepairPath.ExplicitCandidate;
            }
        }

        if (path == RepairPath.CandidateSearchIncomplete && !new LegalityAnalysis(result).Valid)
        {
            WinFormsUtil.Alert("候选搜索未完成，已阻止重生成并保留原始个体。 / Candidate search incomplete; regeneration was blocked.");
            return;
        }

        // let's double check

        la = new LegalityAnalysis(result);
        if (!la.Valid)
        {
            var errorstr = WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("LegalizeBoxes_Error_Unable", "Unable to make the Active Pokemon legal!\n\nNo legal Pokémon matches the provided traits.\n\nVisit the Wiki to learn how to import Showdown Sets.");

            var error = WinFormsUtil.ALMErrorBasic(errorstr);
            error.ShowDialog();

            var res = error.DialogResult;
            if (res == DialogResult.Retry)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "https://github.com/santacrab2/PKHeX-Plugins/wiki/Getting-Started-with-Auto-Legality-Mod",
                    UseShellExecute = true,
                });
            }
            return;
        }

        if (_settings.ShowRepairChangePreview)
        {
            using var preview = new GUI.RepairChangeDialog(path, RepairChangeReport.Compare(pk, result));
            if (preview.ShowDialog() != DialogResult.OK)
                return;
        }

        PKMEditor.PopulateFields(result);
        WinFormsUtil.Alert(WinFormsTranslator.GetContext(WinFormsTranslator.CurrentLanguage).GetTranslatedText("LegalizeBoxes_Alert_Success", "Legalized Active Pokemon!"));
    }
}
