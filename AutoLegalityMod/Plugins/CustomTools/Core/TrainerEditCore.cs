using System;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

internal sealed record TrainerIdentity(string OT, ushort TID16, ushort SID16, byte Gender, int Language);

// Preserve original legal-candidate strategy; no dependency on the plugin or UI.
internal static class TrainerEditCore
{
    internal static bool MatchesIdentity(PKM source, TrainerIdentity target) =>
        source.OriginalTrainerName == target.OT && source.TID16 == target.TID16 &&
        source.SID16 == target.SID16 && source.OriginalTrainerGender == target.Gender &&
        source.Language == target.Language;

    internal static PKM? TryReplaceOT(PKM pk, TrainerIdentity trainerData, SaveFile sav, bool allowClosestIV = false)
    {
        // A transferred entity must retain its original game, tracker, PID and EC.
        // The final Core check, rather than a blanket generation exclusion, decides
        // whether a direct identity edit is possible.
        if (pk.Generation != pk.Format)
            return TryReplaceCandidate(pk, trainerData, sav, clearTracker: false, changeVersion: false);

        foreach (var clearTracker in GetTrackerProcessingModes(pk, sav))
        {
            // Preserve origin first even when the current save is another version pair.
            var keep = TryReplaceCandidate(pk, trainerData, sav, clearTracker, changeVersion: false, allowClosestIV: allowClosestIV);
            if (keep is not null)
                return keep;
            if (pk.Version == sav.Version)
                continue;
            var changed = TryReplaceWithVersion(pk, trainerData, sav, clearTracker);
            if (changed is not null)
                return changed;
        }
        return null;
    }

    private static PKM? TryReplaceWithVersion(PKM pk, TrainerIdentity trainerData, SaveFile sav, bool clearTracker)
        => TryReplaceCandidate(pk, trainerData, sav, clearTracker, changeVersion: true);

    private static PKM? TryReplaceCandidate(PKM pk, TrainerIdentity trainerData, SaveFile sav, bool clearTracker, bool changeVersion, bool allowClosestIV = false)
    {
        var clone = pk.Clone();
        if (clearTracker && clone is IHomeTrack ht)
            ht.Tracker = 0;

        if (!clone.FatefulEncounter)
            clone.Language = trainerData.Language;
        if (changeVersion)
            clone.Version = sav.Version;

        ApplyTrainerInfo(clone, trainerData);
        if (!pk.IsNicknamed)
            clone.ClearNickname();

        if (clone is IHandlerUpdate handler)
            handler.UpdateHandler(sav);

        // Do not count an encoding-truncated identity as success.
        if (clone.OriginalTrainerName != trainerData.OT ||
            clone.TID16 != trainerData.TID16 || clone.SID16 != trainerData.SID16)
            return null;

        // Fast path: retain the original PID when it still satisfies legality.
        if (clone.IsShiny == pk.IsShiny)
        {
            clone.RefreshChecksum();
            if (FinalLegalityValidator.IsAccepted(clone))
                return clone;
        }

        // Native Gen3/4 use the shared bounded RNG solver before any generic
        // PID adjustment. Do not rewrite the origin or relax exact IV requests.
        if (pk is PK3 or PK4)
        {
            if (changeVersion || pk.Generation != pk.Format)
                return null;
            var trainer = new SimpleTrainerInfo(pk.Version)
            {
                OT = trainerData.OT, TID16 = trainerData.TID16, SID16 = trainerData.SID16,
                Gender = (byte)trainerData.Gender, Language = trainerData.Language
            };
            var exact = APILegality.TryRepairNativeHistoricalOT(pk, clone, trainer, out _);
            if (exact is not null || !allowClosestIV)
                return exact;
            return APILegality.TryRepairNativeHistoricalOTClosestIV(pk, clone, trainer, out _, out _);
        }

        // Transferred entities may have PID/EC and historical RNG correlations;
        // never rewrite those correlations in this direct-edit path.
        if (pk.Generation != pk.Format || !pk.IsShiny)
            return null;

        uint adjusted = (uint)((clone.TID16 ^ clone.SID16 ^ (clone.PID & 0xFFFF) ^ pk.ShinyXor) << 16) | (clone.PID & 0xFFFF);
        if (adjusted == clone.PID)
            return null;
        clone.PID = adjusted;
        if (clone.IsShiny != pk.IsShiny)
            return null;
        clone.RefreshChecksum();
        return FinalLegalityValidator.IsAccepted(clone) ? clone : null;
    }


    internal static PKM? GetTrainerTrashCandidate(PKM source)
    {
        var clone = source.Clone();
        ClearOTTrash(clone, clone.OriginalTrainerName);
        if (clone is IHandlerUpdate)
            ClearHTTrash(clone, clone.HandlingTrainerName);
        clone.RefreshChecksum();
        if (new LegalityAnalysis(source).Valid && !new LegalityAnalysis(clone).Valid)
            return null;
        return clone;
    }

    internal static PKM? GetTrackerCandidate(PKM source, SaveFile save, bool nativeOnly)
    {
        if (source is not IHomeTrack original || !original.HasTracker)
            return null;
        if (nativeOnly && !CanClearHomeTracker(source, save))
            return null;
        var candidate = source.Clone();
        if (candidate is not IHomeTrack tracker)
            return null;
        tracker.Tracker = 0;
        candidate.RefreshChecksum();
        return !nativeOnly || new LegalityAnalysis(candidate).Valid ? candidate : null;
    }

    internal static bool CanClearHomeTracker(PKM pk, SaveFile sav)
    {
        if (!PKHeXCompatibilityCore.IsSameVersionPair(pk.Version, sav.Version))
            return false;

        if (IsHomeSpecialDistribution(pk))
            return false;

        return true;
    }

    internal static bool[] GetTrackerProcessingModes(PKM pk, SaveFile sav)
    {
        if (pk is not IHomeTrack ht || !ht.HasTracker)
            return [false];

        return CanClearHomeTracker(pk, sav)
            ? [false, true]
            : [false];
    }

    internal static bool IsHomeSpecialDistribution(PKM pk)
    {
        if (pk is not IHomeTrack ht || !ht.HasTracker)
            return false;

        if (pk.Species == (int)Species.Magearna && pk.MetLocation == 30018)
        {
            if (pk.Version is GameVersion.SW or GameVersion.SH)
                return false;
            return true;
        }

        if ((pk.Species == (int)Species.Meloetta && pk.IsShiny) || pk.MetLocation == 40078) return true;
        if ((pk.Species == (int)Species.Keldeo && pk.IsShiny) || pk.MetLocation == 40086) return true;
        if ((pk.Species == (int)Species.Manaphy && pk.IsShiny) || pk.MetLocation == 40086) return true;
        if ((pk.Species == (int)Species.Enamorus && pk.IsShiny) || pk.MetLocation == 40086) return true;

        return false;
    }

    internal static void ApplyTrainerInfo(PKM pk, TrainerIdentity trainerData)
    {
        pk.OriginalTrainerName = trainerData.OT;
        pk.TID16 = trainerData.TID16;
        pk.SID16 = trainerData.SID16;
        pk.OriginalTrainerGender = (byte)trainerData.Gender;

        ClearOTTrash(pk, trainerData.OT);
    }

    internal static void ClearOTTrash(PKM pk, string otName)
    {
        Span<byte> trash = pk.OriginalTrainerTrash;

        if (pk is PK3 pk3)
        {
            // GBA OT data uses the one-byte Gen3 character table, not UTF-16.
            // Japanese PK3 data has a zero-filled final byte after the FF-prefill region.
            trash.Clear();
            var prefillLength = pk3.Japanese ? Math.Min(6, trash.Length) : trash.Length;
            trash[..prefillLength].Fill(StringConverter3.TerminatorByte);
            pk3.OriginalTrainerName = otName;
            return;
        }

        // The format-specific setter handles GB, Gen4/5 glyph tables and
        // terminators; a hand-written UTF-16 loop cannot encode these formats.
        trash.Clear();
        pk.OriginalTrainerName = otName;
    }

    internal static void ClearHTTrash(PKM pk, string htName)
    {
        var trash = pk.HandlingTrainerTrash;
        if (trash.IsEmpty)
            return;
        trash.Clear();
        // Delegate encoding and terminators to the concrete PKM format.
        pk.HandlingTrainerName = htName;
    }
}
