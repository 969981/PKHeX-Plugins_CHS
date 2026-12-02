using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using static PKHeX.Core.AutoMod.APILegality;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// Contains logic to create a <see cref="PKM"/> from its elemental details.
/// </summary>
public static class Legalizer
{
    public static bool EnableEasterEggs { get; set; } = true;

    /// <summary>
    /// Tries to regenerate the <see cref="pk"/> into a valid pkm.
    /// </summary>
    /// <param name="pk">Currently invalid pkm data</param>
    /// <returns>Legalized PKM (hopefully legal)</returns>
    public static PKM Legalize(this PKM pk)
    {
        var tr = TrainerSettings.GetSavedTrainerData(pk.Version);
        return tr.MutateLanguage((LanguageID)pk.Language, pk.Version).Legalize(pk);
    }

    /// <summary>
    /// Tries to regenerate the <see cref="pk"/> into a valid pkm.
    /// </summary>
    /// <param name="tr">Source/Destination trainer</param>
    /// <param name="pk">Currently invalid pkm data</param>
    /// <param name="la">Legality analysis, if available</param>
    /// <returns>Legalized PKM (hopefully legal)</returns>
    public static PKM Legalize(this ITrainerInfo tr, PKM pk, LegalityAnalysis? la = null)
    {
        // var set = new ShowdownSet(pk);
        // Use RegenTemplate to preserve Alpha status and other extended properties (Ball, Shiny type, etc.)
        // RegenSet(PKM) constructor properly captures IAlphaReadOnly.IsAlpha for PLA/ZA games
        var set = new RegenTemplate(pk, pk.Format);
        var almres = tr.GetLegalFromSet(set, pk, la?.EncounterOriginal); //keep the current pkm as template
        var result = almres.Status;
        return result == LegalizationResult.VersionMismatch ? throw new MissingMethodException("PKHeX and Plugins have a version mismatch") : almres.Created;
    }
    // Batch repair must never accept an Easter egg or another best-effort failure.
    internal static PKM? TryRegenerateForRepair(this ITrainerInfo tr, PKM pk, LegalityAnalysis la,
        Action<RepairTrainerTransition>? trainerAudit = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var sourceTrainer = trainerAudit is null ? null : RepairTrainerState.Capture(pk);
        var set = new RegenTemplate(pk, pk.Format);
        // Repair is not a new competitive build: don't apply the global
        // Showdown level-50-to-100 preference to an existing entity.
        set.Level = pk.CurrentLevel;
        bool repairMet = EncounterMetadataRepair.CanRepair(pk, la);
        // Preserve a valid native Gen3 source language in the repair template.
        // The existing trainer/encounter selection and final legality gates
        // still decide whether the candidate is acceptable.
        set.Regen = new RegenSet(pk, preserveMetData: !repairMet, preserveNativeTrainerLanguage: true);
        Action<RepairTrainerState, RepairTrainerState, bool>? finalizationAudit = null;
        if (trainerAudit is not null && sourceTrainer is not null)
            finalizationAudit = (generated, finalized, valid) =>
                trainerAudit(RepairTrainerTransition.Compare(sourceTrainer, generated, finalized, valid));
        var result = TryAPIConvertCore(tr, set, RepairEntityClone.CopyDecoded(pk), cancellationToken, la.EncounterOriginal, true, finalizationAudit);
        cancellationToken.ThrowIfCancellationRequested();
        // Metadata repair does not authorize changing the source version.
        if (repairMet && result.Status == LegalizationResult.Regenerated && result.Created.Version != pk.Version)
            return null;
        if (result.Status == LegalizationResult.VersionMismatch)
            throw new MissingMethodException("PKHeX and Plugins have a version mismatch");
        return result.Status == LegalizationResult.Regenerated ? result.Created : null;
    }

    /// <summary>
    /// Tries to regenerate the <see cref="pk"/> into a valid pkm. For Blazor WASM.
    /// </summary>
    /// <param name="tr">Source/Destination trainer</param>
    /// <param name="pk">Currently invalid pkm data</param>
    /// Will timeout after the configured at <see cref="APILegality.Timeout"/>
    /// <returns>Legalized PKM (hopefully legal)</returns>
    public static async Task<PKM> LegalizeAsync(this ITrainerInfo tr, PKM pk)
    {
        //         var set = new ShowdownSet(pk);
        // Use RegenTemplate to preserve Alpha status and other extended properties
        var set = new RegenTemplate(pk, pk.Format);
        var almres = await tr.GetLegalFromSetAsync(set);
        var result = almres.Status;
        return result == LegalizationResult.VersionMismatch ? throw new MissingMethodException("PKHeX and Plugins have a version mismatch") : almres.Created;
    }

    /// <summary>
    /// Imports <see cref="sets"/> to a provided <see cref="arr"/>, with a context of <see cref="tr"/>.
    /// </summary>
    /// <param name="tr">Source/Destination trainer</param>
    /// <param name="sets">Set data to import</param>
    /// <param name="arr">Current list of data to write to</param>
    /// <param name="invalidAPISets">Returned list of invalid sets that failed to be generated by this api call</param>
    /// <param name="timedoutSets">Returned list of sets that failed to be generated in the premitted time.</param>
    /// <param name="start">Starting offset to place converted details</param>
    /// <param name="overwrite">Overwrite</param>
    /// <returns>Result code indicating success or failure</returns>
    public static AutoModErrorCode ImportToExisting(this SaveFile tr, IReadOnlyList<ShowdownSet> sets, IList<PKM> arr, out List<RegenTemplate> invalidAPISets, out List<RegenTemplate> timedoutSets, int start = 0, bool overwrite = true)
    {
        var preparation = ShowdownImportSupport.Prepare(sets, tr.Generation);
        if (preparation.Issues.Count != 0)
        {
            invalidAPISets = [];
            timedoutSets = [];
            return AutoModErrorCode.InvalidLines;
        }

        return tr.ImportToExisting(preparation.Regens, arr, out invalidAPISets, out timedoutSets, start, overwrite);
    }

    /// <summary>
    /// Imports pre-built <see cref="RegenTemplate"/> entries to a provided <see cref="arr"/>, with a context of <see cref="tr"/>.
    /// </summary>
    public static AutoModErrorCode ImportToExisting(this SaveFile tr, IReadOnlyList<RegenTemplate> sets, IList<PKM> arr, out List<RegenTemplate> invalidAPISets, out List<RegenTemplate> timedoutSets, int start = 0, bool overwrite = true)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        int limit = Math.Min(arr.Count, tr.SlotCount);
        var emptySlots = Enumerable.Range(Math.Min(start, limit), Math.Max(0, limit - start))
            .Where(i => !tr.IsBoxSlotOverwriteProtected(i) && (overwrite || arr[i].Species == 0))
            .Take(sets.Count).ToList();
        invalidAPISets = [];
        timedoutSets = [];

        if (emptySlots.Count < sets.Count)
            return AutoModErrorCode.NotEnoughSpace;

        var generated = 0;
        for (int i = 0; i < sets.Count; i++)
        {
            var regen = sets[i];

            Debug.WriteLine($"Generating Set: {GameInfo.Strings.Species[regen.Species]}");
            var almres = tr.GetLegalFromSet(regen);
            if (almres.Status == LegalizationResult.VersionMismatch)
                return AutoModErrorCode.VersionMismatch;

            var pk = almres.Created;
            pk.ResetPartyStats();
            pk.SetBoxForm();
            if (almres.Status == LegalizationResult.Failed)
            {
                invalidAPISets.Add(regen);
                continue;
            }

            if (almres.Status == LegalizationResult.Timeout)
            {
                timedoutSets.Add(regen);
                continue;
            }

            if (almres.Status != LegalizationResult.Regenerated || !FinalLegalityValidator.IsAccepted(pk))
            {
                invalidAPISets.Add(regen);
                continue;
            }

            var index = emptySlots[i];
            if (tr.IsBoxSlotOverwriteProtected(index))
                throw new InvalidOperationException($"Slot {index} became overwrite protected during import.");
            tr.SetBoxSlotAtIndex(pk, index);
            generated++;
        }

        foreach (var r in timedoutSets)
            Dump(r);

        foreach (var r in invalidAPISets)
            Dump(r, true);

        Debug.WriteLine($"API Generated Sets: {generated}/{sets.Count}, {invalidAPISets.Count} were invalid and {timedoutSets.Count} timed out.");
        foreach (var set in invalidAPISets)
            Debug.WriteLine(set.Text);

        return AutoModErrorCode.None;
    }

    public static void Dump(RegenTemplate set, bool invalid = false)
    {
        var msg = (invalid ? $"[Invalid] [DateTime: {DateTime.Now}]" : $"[Timeout : {APILegality.Timeout} seconds] [DateTime: {DateTime.Now}]") + Environment.NewLine + set.Text + Environment.NewLine;
        System.IO.File.AppendAllText("error_log.txt", msg);
    }

    /// <summary>
    /// Imports a <see cref="set"/> to create a new <see cref="PKM"/> with a context of <see cref="tr"/>.
    /// </summary>
    /// <param name="tr">Source/Destination trainer</param>
    /// <param name="set">Set data to import</param>
    /// <returns>Legalization Result (hopefully legal)</returns>
    public static AsyncLegalizationResult GetLegalFromSet(this ITrainerInfo tr, IBattleTemplate set) =>
        GetLegalFromSet(tr, set, CancellationToken.None);

    public static AsyncLegalizationResult GetLegalFromSet(this ITrainerInfo tr, IBattleTemplate set, CancellationToken cancellationToken) =>
        RunWithCapturedSettings(() => GetLegalFromSetCore(tr, set, cancellationToken));

    private static AsyncLegalizationResult GetLegalFromSetCore(ITrainerInfo tr, IBattleTemplate set, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (set is ShowdownSet s)
            set = new RegenTemplate(s, tr.Generation);

        set = APILegality.GetEffectiveTemplate(set, tr.Generation);
        var template = EntityBlank.GetBlank(tr);
        if (template.Version == 0)
            template.Version = tr.Version;

        EncounterMovesetGenerator.OptimizeCriteria(template, tr);
        template.ApplySetDetails(set);
        return tr.GetLegalFromSet(set, template, cancellationToken: cancellationToken);
    }
    /// <summary>
    /// For Blazor WASM
    /// </summary>
    /// <param name="tr"></param>
    /// <param name="set"></param>
    /// <returns></returns>
    public static Task<AsyncLegalizationResult> GetLegalFromSetAsync(this ITrainerInfo tr, IBattleTemplate set) =>
        GetLegalFromSetAsync(tr, set, CancellationToken.None);

    public static Task<AsyncLegalizationResult> GetLegalFromSetAsync(this ITrainerInfo tr, IBattleTemplate set, CancellationToken cancellationToken) =>
        RunWithCapturedSettingsAsync(() => tr.GetLegalFromSet(set, cancellationToken), cancellationToken);

    /// <summary>
    /// Regenerates the set by searching for an encounter that can generate the template.
    /// </summary>
    /// <param name="tr">Trainer Data that was passed in</param>
    /// <param name="set">Showdown set being used</param>
    /// <param name="template">template PKM to legalize</param>
    /// <param name="enc">Encounter to generate with, if available</param>
    /// <returns>Legalization Result</returns>
    private static AsyncLegalizationResult GetLegalFromSet(this ITrainerInfo tr, IBattleTemplate set, PKM template, IEncounterable? enc = null, CancellationToken cancellationToken = default)
    {
        var almres = tr.TryAPIConvert(set, template, cancellationToken, enc);
        cancellationToken.ThrowIfCancellationRequested();
        if (almres.Status == LegalizationResult.Regenerated)
            return almres;

        if (EnableEasterEggs)
        {
            var easteregg = tr.GetEasterEggFromSet(set, template);
            return almres with { Created = easteregg };
        }

        return almres;
    }

    private static PKM GetEasterEggFromSet(this ITrainerInfo tr, IBattleTemplate set, PKM template)
    {
        var species = (ushort)EasterEggs.GetMemeSpecies(template.Context);

        template.Species = species;
        var form = template.GetAvailableForm();
        if (form is not { } f)
            return template;

        template.Form = f;
        var legalencs = tr.GetRandomEncounter(species, f, set.Shiny, false, out var legal);
        if (legalencs && legal != null)
            template = legal;

        template.SetNickname(EasterEggs.GetMemeNickname(template.Context));
        return template;
    }

    private static byte? GetAvailableForm(this PKM pk)
    {
        var species = pk.Species;
        var pi = pk.PersonalInfo;
        var formcount = pi.FormCount;
        if (formcount == 0)
            return null;

        if (!(pk.SWSH || pk.BDSP || pk.LA))
            return pk.Form;

        static bool IsPresentInGameSWSH(ushort species, byte form) => PersonalTable.SWSH.IsPresentInGame(species, form);
        static bool IsPresentInGameBDSP(ushort species, byte form) => PersonalTable.BDSP.IsPresentInGame(species, form);
        static bool IsPresentInGameLA(ushort species, byte form) => PersonalTable.LA.IsPresentInGame(species, form);
        for (byte f = 0; f < formcount; f++)
        {
            if (pk.LA && IsPresentInGameLA(species, f))
                return f;

            if (pk.BDSP && IsPresentInGameBDSP(species, f))
                return f;

            if (pk.SWSH && IsPresentInGameSWSH(species, f))
                return f;
        }
        return null;
    }

    /// <summary>
    /// API Legality
    /// </summary>
    /// <param name="tr">trainer data</param>
    /// <param name="set">showdown set to legalize from</param>
    /// <param name="template">pkm file to legalize</param>
    /// <param name="enc">Encounter to generate with, if available</param>
    /// <returns>LegalizationResult</returns>
    public static AsyncLegalizationResult TryAPIConvert(this ITrainerInfo tr, IBattleTemplate set, PKM template, IEncounterable? enc = null) =>
        TryAPIConvert(tr, set, template, CancellationToken.None, enc);

    public static AsyncLegalizationResult TryAPIConvert(this ITrainerInfo tr, IBattleTemplate set, PKM template, CancellationToken cancellationToken, IEncounterable? enc = null) =>
        TryAPIConvertCore(tr, set, template, cancellationToken, enc, false);

    private static AsyncLegalizationResult TryAPIConvertCore(ITrainerInfo tr, IBattleTemplate set, PKM template, CancellationToken cancellationToken, IEncounterable? enc, bool retainAccepted,
        Action<RepairTrainerState, RepairTrainerState, bool>? trainerAudit = null)
    {
        var almres = retainAccepted
            ? tr.GetLegalFromTemplateRepairTimeout(template, set, cancellationToken, enc)
            : tr.GetLegalFromTemplateTimeout(template, set, cancellationToken, enc);
        cancellationToken.ThrowIfCancellationRequested();
        if (almres.Status != LegalizationResult.Regenerated)
            return almres;

        // Never mutate the last accepted candidate in place. Re-check after handler edits.
        var generatedTrainer = trainerAudit is null ? null : RepairTrainerState.Capture(almres.Created);
        var pkm = almres.Created.Clone();
        pkm.SetAllTrainerData(tr);
        cancellationToken.ThrowIfCancellationRequested();
        bool finalValid = FinalLegalityValidator.IsAccepted(pkm);
        if (trainerAudit is not null && generatedTrainer is not null)
            trainerAudit(generatedTrainer, RepairTrainerState.Capture(pkm), finalValid);
        return finalValid
            ? almres with { Created = pkm }
            : almres with
            {
                Status = LegalizationResult.Failed,
                Failure = new LegalizationFailure("TrainerFinalization", "InvalidAfterTrainerUpdate", "Trainer or handler edits failed the final legality check.", 0)
            };
    }

    /// <summary>
    /// Method to find all empty slots in a current box
    /// </summary>
    /// <param name="data">Box Data of the save file</param>
    /// <param name="start">Starting position for finding an empty slot</param>
    /// <returns>A list of all indices in the current box that are empty</returns>
    public static List<int> FindAllEmptySlots(IList<PKM> data, int start)
    {
        var emptySlots = new List<int>();
        for (int i = start; i < data.Count; i++)
        {
            if (data[i].Species == 0)
                emptySlots.Add(i);
        }
        return emptySlots;
    }

}
