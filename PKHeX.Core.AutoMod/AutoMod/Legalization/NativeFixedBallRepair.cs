using System.Linq;
using static PKHeX.Core.LegalityCheckResultCode;

namespace PKHeX.Core.AutoMod;

/// <summary>Restore a ball only when the matched native encounter requires one exact value.</summary>
internal static class NativeFixedBallRepair
{
    internal static PKM? TryRepair(PKM source, LegalityAnalysis analysis)
    {
        if (!analysis.Parsed || analysis.Valid || source.Species == 0 || source.Format < 3 ||
            source.IsEgg || source.FatefulEncounter || source is IHomeTrack { HasTracker: true } ||
            !source.Version.IsValidSavedVersion() || source.Context != source.Version.Context)
            return null;

        var enc = analysis.EncounterOriginal;
        if (enc is EncounterInvalid or MysteryGift || enc.Context != source.Context ||
            enc.Species != source.Species || enc.Form != source.Form ||
            !enc.Version.Contains(source.Version))
            return null;
        if (!analysis.Results.Any(z => !z.Valid && z.Result == BallEncMismatch) ||
            analysis.Results.Any(z => !z.Valid && z.Result != BallEncMismatch))
            return null;

        // No wild-ball selection or inheritance guessing. Before Gen6 the
        // ordinary hatched egg rule is always Poke Ball.
        var expected = enc switch
        {
            IFixedBall { FixedBall: not Ball.None } fixedBall => fixedBall.FixedBall,
            IEncounterEgg when enc.Generation is 4 or 5 && source.WasEgg => Ball.Poke,
            _ => Ball.None,
        };
        if (expected == Ball.None || source.Ball == (byte)expected ||
            (int)expected > source.MaxBallID)
            return null;

        var candidate = RepairEntityClone.CopyDecoded(source);
        candidate.Ball = (byte)expected;
        if (candidate.Ball != (byte)expected) return null;
        candidate.RefreshChecksum();

        var after = new LegalityAnalysis(candidate);
        return after.Valid && Equals(enc, after.EncounterOriginal) ? candidate : null;
    }

    // Restrict lost-match recovery to native, untracked, fateful entities
    // whose ball is missing. Enumerate the entire representable ball domain:
    // a second legal value is ambiguity, not permission to choose a ball.
    internal static PKM? TryRepairMissingGiftBall(PKM source, LegalityAnalysis analysis)
    {
        if (analysis.Valid || source.Ball != 0 || source.Format < 6 || source.Species == 0 ||
            !source.FatefulEncounter || source.IsEgg || source.WasEgg ||
            source is IHomeTrack { HasTracker: true } ||
            !source.Version.IsValidSavedVersion() || source.Context != source.Version.Context)
            return null;

        PKM? unique = null;
        bool uniqueGift = false;
        int max = System.Math.Min((int)source.MaxBallID, byte.MaxValue);
        for (int ball = 1; ball <= max; ball++)
        {
            APILegality.CheckSearchBudget();
            var candidate = RepairEntityClone.CopyDecoded(source);
            candidate.Ball = (byte)ball;
            if (candidate.Ball != ball) continue;
            candidate.RefreshChecksum();
            var after = new LegalityAnalysis(candidate);
            if (!after.Valid) continue;
            if (unique is not null) return null;
            unique = candidate;
            uniqueGift = after.EncounterOriginal is MysteryGift;
        }

        // Compatibility is not proof of historical provenance.
        return uniqueGift ? unique : null;
    }
}
