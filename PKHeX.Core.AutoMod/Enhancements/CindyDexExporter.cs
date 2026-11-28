using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PKHeX.Core;

namespace PKHeX.Core.AutoMod
{
    public static class CindyDexExporter
    {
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
            var save = SaveUtil.GetBlankSAV(game, "Cindy", lang);
            save.Language = (int)lang;
            save.OT = "Cindy";
            save.TID16 = (ushort)(p.DisplayId & 0xFFFF);
            save.SID16 = p.Gen == 7 ? (ushort)(p.DisplayId >> 16) : (ushort)12345;
            return save;
        }

        private static bool Identity(PKM pk, Profile p) =>
            pk.OriginalTrainerName.Normalize(NormalizationForm.FormKC) == "Cindy" &&
            (p.Gen == 7 ? pk.ID32 % 1000000 == p.DisplayId : pk.TID16 == p.DisplayId);

        private static int IVTotal(PKM p) => p.IV_HP + p.IV_ATK + p.IV_DEF + p.IV_SPA + p.IV_SPD + p.IV_SPE;

        private static bool Accept(PKM? pk, ushort species, byte form, int gen, bool shiny)
            => pk != null && pk.Species == species && pk.Form == form && pk.Format == gen &&
               pk.IsShiny == shiny && !pk.IsEgg && new LegalityAnalysis(pk).Valid;

        private static Nature[] PreferredNatures(PKM pk)
        {
            var info = pk.PersonalInfo;
            if (info.ATK >= info.SPA + 15)
                return [Nature.Adamant, Nature.Jolly];
            if (info.SPA >= info.ATK + 15)
                return [Nature.Modest, Nature.Timid];
            if (info.DEF >= info.ATK && info.DEF >= info.SPA && info.DEF >= info.SPD)
                return [Nature.Bold, Nature.Impish];
            if (info.SPD >= info.ATK && info.SPD >= info.SPA)
                return [Nature.Calm, Nature.Careful];
            return info.ATK >= info.SPA ? [Nature.Adamant, Nature.Jolly] : [Nature.Modest, Nature.Timid];
        }

        private static int Quality(PKM pk)
        {
            var preferred = PreferredNatures(pk);
            // Nature is more important than six perfect IVs; then prioritize IVs
            // useful for the species, with total IVs as the last tiebreaker.
            int useful = pk.IV_HP + pk.IV_DEF + pk.IV_SPD + pk.IV_SPE +
                (pk.PersonalInfo.ATK >= pk.PersonalInfo.SPA ? pk.IV_ATK : pk.IV_SPA);
            return (preferred.Contains(pk.Nature) ? 1000000 : 0) +
                (IVTotal(pk) == 186 ? 100000 : 0) + useful * 200 + IVTotal(pk);
        }

        private static PKM? Generate(Profile p, SaveFile[] saves, ushort species, byte form, bool shiny)
        {
            PKM? best = null;
            foreach (var native in new[] { true, false })
            {
                ModLogic.cfg = new LivingDexConfig { IncludeForms = true, SetShiny = shiny, NativeOnly = native };
                int accepted = 0;
                foreach (var sav in saves)
                {
                    if (!sav.Personal.IsPresentInGame(species, form))
                        continue;
                    APILegality.PrioritizeGameVersion = sav.Version;
                    RecentTrainerCache.SetRecentTrainer(sav);
                    var rough = EntityBlank.GetBlank(sav);
                    rough.Species = species;
                    rough.Form = form;
                    var natures = PreferredNatures(rough);
                    // Bounded legal search; no direct PID, IV or nature rewriting.
                    foreach (Nature? nature in new Nature?[] { natures[0], natures[1], null })
                    {
                        var pk = sav.GetCindyEncounter(species, form, shiny, native, nature);
                        if (!Accept(pk, species, form, p.Gen, shiny) || pk is null || !Identity(pk, p))
                            continue;
                        if (native && pk.Generation != p.Gen)
                            continue;
                        accepted++;
                        if (best is null || Quality(pk) > Quality(best))
                            best = pk;
                        if (IVTotal(best) == 186 && PreferredNatures(best).Contains(best.Nature))
                            return best;
                    }
                    // Compare multiple legal candidates, with a bounded runtime budget.
                    if (accepted >= 6 && best != null && PreferredNatures(best).Contains(best.Nature))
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
            log.WriteLine($"{gen}\t{mode}\t{key}\t{status}\t{pk.Version}\t{pk.Generation}\t{pk.OriginalTrainerName}\t{pk.TID16}\t{pk.ID32}\t{pk.IsShiny}\t{IVTotal(pk)}\t{pk.Language}\t{pk.Nature}\t{pk.IV_HP}\t{pk.IV_ATK}\t{pk.IV_DEF}\t{pk.IV_SPA}\t{pk.IV_SPD}\t{pk.IV_SPE}\t{PreferredNatures(pk).Contains(pk.Nature)}");
            log.Flush();
        }

        private static List<PKM> Events(Profile p, string root, StreamWriter log)
        {
            // One output per database entry, not merely one per species/card ID.
            var results = new List<PKM>();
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
                            PKM pk;
                            try { pk = gift.Clone().ConvertToPKM(tr); }
                            catch { continue; }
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
                    if (best != null && !best.IsEgg) results.Add(best);
                    Write(log, root, p.Gen, "Events", key, best,
                        best?.IsShiny == true ? "EVENT_SHINY" : "EVENT_NONSHINY_OR_UNRESOLVED");
                }
                catch (Exception ex)
                {
                    log.WriteLine($"{p.Gen}\tEvents\t{key}\tERROR:{ex.GetType().Name}");
                    log.Flush();
                }
            }
            return results;
        }

        private static void ExportSaveCopies(string root, SaveFile template, string mode, List<PKM> entries, StreamWriter log)
        {
            var compatible = new List<PKM>();
            foreach (var pk in entries)
            {
                if (pk.Format != template.Generation || !template.Personal.IsPresentInGame(pk.Species, pk.Form))
                {
                    log.WriteLine($"{template.Generation}\tSave-{mode}\t{pk.Species:D4}-{pk.Form:D2}\tSAVE_UNSUPPORTED_FORM");
                    continue;
                }
                compatible.Add(pk);
            }
            var dir = Path.Combine(root, $"Gen{template.Generation}", "Saves", mode);
            Directory.CreateDirectory(dir);
            var capacity = template.SlotCount;
            if (capacity <= 0)
                throw new InvalidOperationException("Template has no usable box capacity.");
            int part = 0;
            foreach (var chunk in compatible.Chunk(capacity))
            {
                var copy = template.Clone();
                for (int i = 0; i < capacity; i++)
                    copy.SetBoxSlotAtIndex(i < chunk.Length ? chunk[i].Clone() : copy.BlankPKM, i, PKMImportSetting.Skip, PKMImportSetting.Skip);
                var data = copy.Write();
                var read = SaveUtil.GetVariantSAV(data);
                if (read == null || !read.ChecksumsValid)
                    throw new InvalidOperationException($"Save readback/checksum failed: {mode} part {part + 1}");
                var readback = read.BoxData;
                for (int i = 0; i < chunk.Length; i++)
                {
                    var pk = readback[i];
                    var expected = chunk[i];
                    if (pk.Species != expected.Species || pk.Form != expected.Form || pk.PID != expected.PID ||
                        pk.ID32 != expected.ID32 || pk.OriginalTrainerName != expected.OriginalTrainerName ||
                        pk.IsShiny != expected.IsShiny || pk.Nature != expected.Nature ||
                        IVTotal(pk) != IVTotal(expected) || !pk.ChecksumValid || !new LegalityAnalysis(pk).Valid)
                        throw new InvalidOperationException($"Save entity readback failed: {mode} part {part + 1} slot {i + 1}");
                }
                part++;
                var partDir = Path.Combine(dir, $"Part{part:D2}");
                Directory.CreateDirectory(partDir);
                File.WriteAllBytes(Path.Combine(partDir, template.Generation >= 6 ? "main" : "Cindy.sav"), data);
                log.WriteLine($"{template.Generation}\tSave-{mode}\tPart{part:D2}\tSAVE_VERIFIED:{chunk.Length}");
                log.Flush();
            }
        }

        public static void Run(string root, int? generation = null, SaveFile? originalSave = null)
        {
            if (originalSave != null && originalSave.Generation != generation)
                throw new ArgumentException("Template generation does not match requested generation.");
            Directory.CreateDirectory(root);
            using var log = new StreamWriter(Path.Combine(root, "manifest.tsv"), false, Encoding.UTF8);
            log.WriteLine("Gen\tMode\tKey\tStatus\tOriginVersion\tOriginGen\tOT\tTID16\tID32\tShiny\tIVTotal\tLanguage\tNature\tHP_IV\tATK_IV\tDEF_IV\tSPA_IV\tSPD_IV\tSPE_IV\tPreferredNature");
            var old = ModLogic.cfg;
            var useTrainer = APILegality.UseTrainerData;
            var prioritize = APILegality.PrioritizeGame;
            var priorityGame = APILegality.PrioritizeGameVersion;
            var easter = Legalizer.EnableEasterEggs;
            var allowOverride = APILegality.AllowTrainerOverride;
            try
            {
                APILegality.UseTrainerData = false;
                APILegality.AllowTrainerOverride = true;
                APILegality.PrioritizeGame = true;
                Legalizer.EnableEasterEggs = false;
                foreach (var p in Profiles.Where(x => generation is null || x.Gen == generation))
                {
                    var lang = p.Gen == 7 ? (LanguageID)9 : LanguageID.English;
                    var saves = p.Games.SelectMany(g => new[] { lang, LanguageID.Japanese }.Distinct().Select(l => Trainer(p, g, l))).ToArray();
                    var events = Events(p, root, log);
                    var collections = new Dictionary<string, List<PKM>>
                    {
                        ["Mixed"] = new(), ["AllShiny"] = new(), ["AllNonShiny"] = new(), ["Events"] = events
                    };
                    foreach (var (species, form) in Forms(p, saves))
                    {
                        var key = $"{species:D4}-{form:D2}";
                        try
                        {
                            var normal = Generate(p, saves, species, form, false);
                            var shiny = Generate(p, saves, species, form, true);
                            normal ??= events.FirstOrDefault(x => x.Species == species && x.Form == form && !x.IsShiny);
                            shiny ??= events.FirstOrDefault(x => x.Species == species && x.Form == form && x.IsShiny);
                            Write(log, root, p.Gen, "AllShiny", key, shiny ?? normal, shiny is null ? "NONSHINY_FALLBACK" : Identity(shiny, p) ? "OK" : "EVENT_OT_EXCEPTION");
                            Write(log, root, p.Gen, "AllNonShiny", key, normal ?? shiny, normal is null ? "SHINY_FALLBACK" : Identity(normal, p) ? "OK" : "EVENT_OT_EXCEPTION");
                            var preferShiny = (species + form) % 2 == 0;
                            var mixed = preferShiny ? shiny ?? normal : normal ?? shiny;
                            Write(log, root, p.Gen, "Mixed", key, mixed, "MIXED");
                            if ((shiny ?? normal) is PKM sh) collections["AllShiny"].Add(sh);
                            if ((normal ?? shiny) is PKM ns) collections["AllNonShiny"].Add(ns);
                            if (mixed != null) collections["Mixed"].Add(mixed);
                        }
                        catch (Exception ex)
                        {
                            log.WriteLine($"{p.Gen}\tAll\t{key}\tERROR:{ex.GetType().Name}");
                            log.Flush();
                        }
                    }
                    if (originalSave != null)
                        foreach (var (mode, entries) in collections)
                            ExportSaveCopies(root, originalSave, mode, entries, log);
                }
            }
            finally
            {
                ModLogic.cfg = old;
                APILegality.UseTrainerData = useTrainer;
                APILegality.AllowTrainerOverride = allowOverride;
                APILegality.PrioritizeGame = prioritize;
                APILegality.PrioritizeGameVersion = priorityGame;
                Legalizer.EnableEasterEggs = easter;
            }
        }
    }
}
