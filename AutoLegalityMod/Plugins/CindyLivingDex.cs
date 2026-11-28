using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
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

        private void Export(object? sender, EventArgs e)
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
                Run(root);
                MessageBox.Show("Export finished. Review manifest.tsv and missing entries before importing.\n" + root);
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(root, "FAILED.txt"), ex.ToString());
                MessageBox.Show("Export interrupted; partial results are not a complete collection.\n" + ex.Message);
            }
        }

        private sealed record Profile(int Gen, int Max, uint DisplayId, GameVersion[] Games);
        private static readonly Profile[] Profiles =
        [
            new(3, 386, 55555, [GameVersion.E, GameVersion.R, GameVersion.S, GameVersion.FR, GameVersion.LG]),
            new(4, 493, 52006, [GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS]),
            new(5, 649, 10011, [GameVersion.B, GameVersion.W, GameVersion.B2, GameVersion.W2]),
            new(6, 720, 4288, [GameVersion.X, GameVersion.Y, GameVersion.OR, GameVersion.AS]),
            new(7, 807, 109866, [GameVersion.SN, GameVersion.MN, GameVersion.US, GameVersion.UM]),
        ];

        private static SaveFile Trainer(Profile p, GameVersion game, LanguageID lang)
        {
            var save = SaveUtil.GetBlankSAV(game, "Cindy");
            save.Language = (int)lang;
            save.OT = "Cindy";
            save.TID16 = (ushort)(p.DisplayId & 0xFFFF);
            save.SID16 = p.Gen == 7 ? (ushort)(p.DisplayId >> 16) : (ushort)12345;
            return save;
        }

        private static bool Identity(PKM pk, Profile p) =>
            pk.OriginalTrainerName == "Cindy" &&
            (p.Gen == 7 ? pk.ID32 % 1000000 == p.DisplayId : pk.TID16 == p.DisplayId);

        private static int IVTotal(PKM p) => p.IV_HP + p.IV_ATK + p.IV_DEF + p.IV_SPA + p.IV_SPD + p.IV_SPE;

        private static bool Accept(PKM? pk, ushort species, byte form, int gen, bool shiny)
            => pk != null && pk.Species == species && pk.Form == form && pk.Format == gen &&
               pk.IsShiny == shiny && !pk.IsEgg && new LegalityAnalysis(pk).Valid;

        private static PKM? Generate(Profile p, SaveFile[] saves, ushort species, byte form, bool shiny)
        {
            PKM? best = null;
            // Two passes: same-generation origins first, then legal transfer candidates.
            foreach (var native in new[] { true, false })
            {
                ModLogic.cfg = new LivingDexConfig { IncludeForms = true, SetShiny = shiny, NativeOnly = native };
                foreach (var sav in saves)
                {
                    if (!sav.Personal.IsPresentInGame(species, form))
                        continue;
                    APILegality.PrioritizeGameVersion = sav.Version;
                    RecentTrainerCache.SetRecentTrainer(sav);
                    if (!sav.GetRandomEncounter(species, form, shiny, false, native, out var pk) ||
                        !Accept(pk, species, form, p.Gen, shiny) || pk is null || !Identity(pk, p))
                        continue;
                    if (native && pk.Generation != p.Gen)
                        continue;
                    if (best is null || IVTotal(pk) > IVTotal(best))
                        best = pk;
                    if (IVTotal(best) == 186)
                        return best;
                }
                if (best != null)
                    return best;
            }
            return best;
        }

        private static IEnumerable<(ushort Species, byte Form)> Forms(Profile p, SaveFile[] saves)
        {
            for (ushort s = 1; s <= p.Max; s++)
            {
                var forms = new SortedSet<byte>();
                foreach (var sav in saves)
                {
                    if (!sav.Personal.IsSpeciesInGame(s))
                        continue;
                    var count = Math.Max(sav.Personal[s].FormCount,
                        FormConverter.GetFormList(s, GameInfo.Strings.types, GameInfo.Strings.forms, GameInfo.GenderSymbolUnicode, sav.Context).Length);
                    for (byte f = 0; f < count && f < byte.MaxValue; f++)
                    {
                        if (!sav.Personal.IsPresentInGame(s, f) || FormInfo.IsBattleOnlyForm(s, f, sav.Generation) ||
                            FormInfo.IsFusedForm(s, f, sav.Generation) || FormInfo.IsLordForm(s, f, sav.Context))
                            continue;
                        forms.Add(f);
                    }
                }
                if (forms.Count == 0)
                    forms.Add(0); // Do not silently omit an unavailable species.
                foreach (var f in forms)
                    yield return (s, f);
            }
        }

        private static void Write(StreamWriter log, string root, int gen, string mode, string key, PKM? pk, string status)
        {
            if (pk is null)
            {
                log.WriteLine($"{gen}\t{mode}\t{key}\tMISSING:{status}");
                log.Flush();
                return;
            }
            if (!new LegalityAnalysis(pk).Valid)
                throw new InvalidOperationException("Refusing invalid output " + key);
            var dir = Path.Combine(root, $"Gen{gen}", mode);
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, $"{key}.pk{pk.Format}"), pk.DecryptedPartyData);
            log.WriteLine($"{gen}\t{mode}\t{key}\t{status}\t{pk.Version}\t{pk.Generation}\t{pk.OriginalTrainerName}\t{pk.TID16}\t{pk.ID32}\t{pk.IsShiny}\t{IVTotal(pk)}\t{pk.Language}");
            log.Flush();
        }

        private static void Events(Profile p, string root, StreamWriter log)
        {
            // One output per database entry, not merely one per species/card ID.
            var gifts = EncounterEvent.GetAllEvents().Where(x => x.Generation == p.Gen).ToArray();
            var languages = p.Gen == 7
                ? new[] { (LanguageID)9, LanguageID.Japanese, LanguageID.English }
                : new[] { LanguageID.Japanese, LanguageID.English };
            for (int i = 0; i < gifts.Length; i++)
            {
                var gift = gifts[i];
                var key = $"{i + 1:D5}-card{gift.CardID:D5}-species{gift.Species:D4}";
                PKM? best = null;
                try
                {
                    foreach (var lang in languages)
                    {
                        foreach (var game in p.Games)
                        {
                            var tr = Trainer(p, game, lang);
                            // Keep the original distribution restrictions; never force a PID/OT.
                            var pk = gift.Clone().ConvertToPKM(tr);
                            if (pk.Format != p.Gen || pk.Species != gift.Species ||
                                pk.Form != gift.Form || !new LegalityAnalysis(pk).Valid)
                                continue;
                            var la = new LegalityAnalysis(pk);
                            if (la.EncounterMatch is not MysteryGift matched ||
                                matched.CardID != gift.CardID || matched.GetType() != gift.GetType())
                                continue;
                            if (best is null || (pk.IsShiny && !best.IsShiny))
                                best = pk;
                            if (best.IsShiny)
                                break;
                        }
                        if (best?.IsShiny == true)
                            break;
                    }
                    Write(log, root, p.Gen, "Events", key, best,
                        best?.IsShiny == true ? "EVENT_SHINY" : "EVENT_NONSHINY_OR_UNRESOLVED");
                }
                catch (Exception ex)
                {
                    log.WriteLine($"{p.Gen}\tEvents\t{key}\tERROR:{ex.GetType().Name}");
                    log.Flush();
                }
            }
        }

        private void Run(string root)
        {
            using var log = new StreamWriter(Path.Combine(root, "manifest.tsv"), false, Encoding.UTF8);
            log.WriteLine("Gen\tMode\tKey\tStatus\tOriginVersion\tOriginGen\tOT\tTID16\tID32\tShiny\tIVTotal\tLanguage");
            var old = ModLogic.cfg;
            var useTrainer = APILegality.UseTrainerData;
            var prioritize = APILegality.PrioritizeGame;
            var priorityGame = APILegality.PrioritizeGameVersion;
            var easter = Legalizer.EnableEasterEggs;
            try
            {
                APILegality.UseTrainerData = false;
                APILegality.PrioritizeGame = true;
                Legalizer.EnableEasterEggs = false;
                foreach (var p in Profiles)
                {
                    var lang = p.Gen == 7 ? (LanguageID)9 : LanguageID.English;
                    var saves = p.Games.Select(g => Trainer(p, g, lang)).ToArray();
                    foreach (var (species, form) in Forms(p, saves))
                    {
                        var key = $"{species:D4}-{form:D2}";
                        try
                        {
                            var normal = Generate(p, saves, species, form, false);
                            var shiny = Generate(p, saves, species, form, true);
                            Write(log, root, p.Gen, "AllShiny", key, shiny ?? normal, shiny is null ? "NONSHINY_FALLBACK" : "OK");
                            Write(log, root, p.Gen, "AllNonShiny", key, normal ?? shiny, normal is null ? "SHINY_FALLBACK" : "OK");
                            var preferShiny = (species + form) % 2 == 0;
                            Write(log, root, p.Gen, "Mixed", key, preferShiny ? shiny ?? normal : normal ?? shiny, "MIXED");
                        }
                        catch (Exception ex)
                        {
                            log.WriteLine($"{p.Gen}\tAll\t{key}\tERROR:{ex.GetType().Name}");
                            log.Flush();
                        }
                    }
                    Events(p, root, log);
                }
            }
            finally
            {
                ModLogic.cfg = old;
                APILegality.UseTrainerData = useTrainer;
                APILegality.PrioritizeGame = prioritize;
                APILegality.PrioritizeGameVersion = priorityGame;
                Legalizer.EnableEasterEggs = easter;
                // Restore host trainer context rather than leaving synthetic trainer active.
                RecentTrainerCache.SetRecentTrainer(SaveFileEditor.SAV);
            }
        }
    }
}
