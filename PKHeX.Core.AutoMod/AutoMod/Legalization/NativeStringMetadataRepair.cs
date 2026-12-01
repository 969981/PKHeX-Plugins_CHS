using System;
using System.Linq;
using static PKHeX.Core.LegalityCheckResultCode;

namespace PKHeX.Core.AutoMod;

/// <summary>Try bounded, name-preserving repairs on modern native UTF-16 string buffers.</summary>
internal static class NativeStringMetadataRepair
{
    internal static PKM? TryRepair(PKM source, LegalityAnalysis analysis)
    {
        if (!analysis.Parsed || analysis.Valid || source.Species == 0 ||
            source.Format < 8 || source.IsEgg || source.WasEgg || source.FatefulEncounter ||
            !source.Version.IsValidSavedVersion() || source.Context != source.Version.Context)
            return null;

        bool Has(CheckIdentifier field, LegalityCheckResultCode code) =>
            analysis.Results.Any(z => z.Identifier == field && z.Result == code);
        bool clear = analysis.Results.Any(z => z.Result == TrashBytesShouldBeEmpty);
        bool final = analysis.Results.Any(z => z.Result == TrashBytesMissingTerminatorFinal);
        if (!clear && !final) return null;

        // Test individual fields first, then pairs, then all three. Never clear
        // any bytes before an existing aligned terminator or guess a missing name.
        ReadOnlySpan<int> masks = [1, 2, 4, 3, 5, 6, 7];
        foreach (int mask in masks)
        {
            APILegality.CheckSearchBudget();
            var candidate = RepairEntityClone.CopyDecoded(source);
            bool changed = false;
            if ((mask & 1) != 0) changed |= Repair(candidate.NicknameTrash,
                Has(CheckIdentifier.Nickname, TrashBytesShouldBeEmpty), Has(CheckIdentifier.Nickname, TrashBytesMissingTerminatorFinal));
            if ((mask & 2) != 0) changed |= Repair(candidate.OriginalTrainerTrash,
                Has(CheckIdentifier.Trainer, TrashBytesShouldBeEmpty), Has(CheckIdentifier.Trainer, TrashBytesMissingTerminatorFinal));
            if ((mask & 4) != 0) changed |= Repair(candidate.HandlingTrainerTrash,
                Has(CheckIdentifier.Handler, TrashBytesShouldBeEmpty), Has(CheckIdentifier.Handler, TrashBytesMissingTerminatorFinal));
            if (!changed || candidate.Nickname != source.Nickname ||
                candidate.OriginalTrainerName != source.OriginalTrainerName ||
                candidate.HandlingTrainerName != source.HandlingTrainerName ||
                candidate.IsNicknamed != source.IsNicknamed)
                continue;

            candidate.RefreshChecksum();
            if (FinalLegalityValidator.IsAccepted(candidate)) return candidate;
        }
        return null;
    }

    private static bool Repair(Span<byte> buffer, bool clear, bool final)
    {
        if (buffer.Length < 2 || (buffer.Length & 1) != 0) return false;
        for (int i = 0; i < buffer.Length - 1; i += 2)
        {
            if (buffer[i] != 0 || buffer[i + 1] != 0) continue;
            var tail = clear ? buffer[(i + 2)..] : final ? buffer[^2..] : Span<byte>.Empty;
            bool changed = false;
            foreach (byte value in tail) changed |= value != 0;
            if (changed) tail.Clear();
            return changed;
        }
        return false;
    }
}
