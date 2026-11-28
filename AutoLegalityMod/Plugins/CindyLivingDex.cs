using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Threading.Tasks;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins
{
    // Export-only: never changes the currently loaded save or its boxes.
    public sealed class CindyLivingDex : AutoModPlugin
    {
        public override string Name => "Export Cindy Living Dex (Gen 3-7)";
        public override int Priority => 2;

        protected override void AddPluginControl(ToolStripDropDownItem modmenu)
        {
            var item = new ToolStripMenuItem(Name) { Name = "Menu_CindyLivingDex" };
            item.Click += Export;
            modmenu.DropDownItems.Add(item);
        }

        private async void Export(object? sender, EventArgs e)
        {
            using var folder = new FolderBrowserDialog { Description = "Choose a folder for separate Gen 3-7 collections. Existing saves will not be changed." };
            if (folder.ShowDialog() != DialogResult.OK)
                return;
            if (WinFormsUtil.Prompt(MessageBoxButtons.YesNo, "Generate and verify all five generations, three shiny modes and event templates? This can take a long time.") != DialogResult.Yes)
                return;
            var root = Path.Combine(folder.SelectedPath, "CindyDex-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                try { await Task.Run(() => CindyDexExporter.Run(root)); }
                finally { RecentTrainerCache.SetRecentTrainer(SaveFileEditor.SAV); }
                MessageBox.Show("Export finished. Review manifest.tsv and missing entries before importing.\n" + root);
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(root, "FAILED.txt"), ex.ToString());
                MessageBox.Show("Export interrupted; partial results are not a complete collection.\n" + ex.Message);
            }
        }

    }
}
