using System;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

internal enum BatchMutationPolicy { Unrestricted, MetDatesOnly, TrackerOnly, MovesOnly, RelearnOnly, SmartStats, SmartStatsWithIVs, CachedBuild, CachedBuildWithMoves, TrainerTrashOnly, HyperTrainingOnly, AbilityOnly, ModernShinyOnly, Gen5HistoricalNatureOnly, HistoricalExactShiny, HistoricalExactNature }

internal static class BatchMutationGuard
{
    // Reconstruct an expected PKM using only the explicitly allowed setters.
    // Compare complete decrypted PKM bytes, including fields not in the UI diff.
    internal static bool Allows(PKM original, PKM candidate, BatchMutationPolicy policy)
    {
        if (policy == BatchMutationPolicy.Unrestricted)
            return true;
        if (original.GetType() != candidate.GetType())
            return false;
        var expected = original.Clone();
        switch (policy)
        {
            case BatchMutationPolicy.MetDatesOnly:
                if (original.Format < 4)
                    return false;
                expected.MetDate = candidate.MetDate;
                if (expected.EggMetDate != candidate.EggMetDate)
                {
                    // Only the existing chronological correction is permitted.
                    if (original.EggLocation == 0 || original.EggMetDate is not { } egg ||
                        candidate.MetDate is not { } met || egg <= met || candidate.EggMetDate != met)
                        return false;
                    expected.EggMetDate = met;
                }
                break;
            case BatchMutationPolicy.TrainerTrashOnly:
                TrainerEditCore.ClearOTTrash(expected, original.OriginalTrainerName);
                if (expected is IHandlerUpdate)
                    TrainerEditCore.ClearHTTrash(expected, original.HandlingTrainerName);
                if (expected.OriginalTrainerName != original.OriginalTrainerName ||
                    expected.HandlingTrainerName != original.HandlingTrainerName)
                    return false;
                break;
            case BatchMutationPolicy.TrackerOnly:
                if (expected is not IHomeTrack tracker || candidate is not IHomeTrack target || target.Tracker != 0)
                    return false;
                tracker.Tracker = 0;
                break;
            case BatchMutationPolicy.MovesOnly:
                expected.SetMoves(candidate.Moves);
                break;
            case BatchMutationPolicy.RelearnOnly:
                if (original.Format < 6)
                    return false;
                expected.SetRelearnMoves(candidate.RelearnMoves);
                break;
            case BatchMutationPolicy.AbilityOnly:
                if (original is not (PK5 or PK6 or PK7 or PK8 or PB8 or PK9) ||
                    candidate.AbilityNumber is not (1 or 2 or 4))
                    return false;
                int abilityIndex = candidate.AbilityNumber == 4 ? 2 : candidate.AbilityNumber - 1;
                if (abilityIndex >= original.PersonalInfo.AbilityCount ||
                    candidate.Ability != original.PersonalInfo.GetAbilityAtIndex(abilityIndex))
                    return false;
                if (original is PK5)
                {
                    if (original.Generation != 5 || abilityIndex > 1 ||
                        candidate.IsShiny != original.IsShiny || candidate.Gender != original.Gender)
                        return false;
                    expected.PID = candidate.PID;
                    expected.Gender = original.Gender;
                    expected.Nature = original.Nature;
                }
                expected.RefreshAbility(abilityIndex);
                if (original is PK5)
                    expected.ResetPartyStats();
                break;
            case BatchMutationPolicy.ModernShinyOnly:
                if (original is not (PK5 or PK6 or PK7 or PK8 or PB8 or PK9) ||
                    original.Generation != original.Format || original.IsShiny == candidate.IsShiny)
                    return false;
                expected.PID = candidate.PID;
                if (original is PK5)
                {
                    expected.Gender = original.Gender;
                    expected.Nature = original.Nature;
                    expected.ResetPartyStats();
                }
                else if ((original.PID & 0xFFFF) != (candidate.PID & 0xFFFF))
                    return false;
                break;
            case BatchMutationPolicy.Gen5HistoricalNatureOnly:
                if (original is not PK5 || original.Generation != 5 ||
                    candidate.IsShiny != original.IsShiny || candidate.Gender != original.Gender)
                    return false;
                expected.PID = candidate.PID;
                expected.Gender = original.Gender;
                expected.Nature = candidate.Nature;
                expected.ResetPartyStats();
                break;
            case BatchMutationPolicy.HistoricalExactShiny:
            case BatchMutationPolicy.HistoricalExactNature:
                if (original is not (PK3 or PK4) || original.Generation != original.Format ||
                    original.IsEgg || original.FatefulEncounter ||
                    original.Gender != candidate.Gender || original.Ability != candidate.Ability ||
                    original.AbilityNumber != candidate.AbilityNumber ||
                    !EntityEditCore.HasSameIVs(original, candidate))
                    return false;
                if (policy == BatchMutationPolicy.HistoricalExactShiny
                    ? original.Nature != candidate.Nature || original.IsShiny == candidate.IsShiny
                    : original.IsShiny != candidate.IsShiny || original.Nature == candidate.Nature)
                    return false;
                // Nature and gender are PID-derived in PK3; PK4 stores gender
                // separately. No unrelated identity, encounter, or IV setters.
                expected.PID = candidate.PID;
                if (expected is PK4)
                    expected.Gender = original.Gender;
                expected.RefreshChecksum();
                if (expected.Data.SequenceEqual(candidate.Data))
                    return true;
                expected.ResetPartyStats();
                break;
            case BatchMutationPolicy.HyperTrainingOnly:
                if (expected is not IHyperTrain expectedHT || candidate is not IHyperTrain candidateHT ||
                    original.MaxIV != 31)
                    return false;
                // This operation only adds training flags to imperfect IVs.
                for (int stat = 0; stat < 6; stat++)
                {
                    bool before = expectedHT.IsHyperTrained(stat);
                    bool after = candidateHT.IsHyperTrained(stat);
                    if (before == after)
                        continue;
                    if (before || original.GetIV(stat) >= original.MaxIV)
                        return false;
                    expectedHT.HyperTrainInvert(stat);
                }
                expected.ResetPartyStats();
                if (expected is ICombatPower cp)
                    cp.ResetCP();
                break;
            case BatchMutationPolicy.SmartStats:
            case BatchMutationPolicy.SmartStatsWithIVs:
            case BatchMutationPolicy.CachedBuild:
            case BatchMutationPolicy.CachedBuildWithMoves:
                if (original is not (PK3 or PK4 or PK5 or PK6 or PK7 or PK8 or PB8 or PK9))
                    return false;
                expected.SetEVs([candidate.EV_HP, candidate.EV_ATK, candidate.EV_DEF,
                    candidate.EV_SPE, candidate.EV_SPA, candidate.EV_SPD]);
                if (policy == BatchMutationPolicy.SmartStatsWithIVs)
                    expected.SetIVs([candidate.IV_HP, candidate.IV_ATK, candidate.IV_DEF,
                        candidate.IV_SPE, candidate.IV_SPA, candidate.IV_SPD]);
                else if (policy == BatchMutationPolicy.SmartStats && candidate.IV_SPE == 0)
                    expected.IV_SPE = 0;
                if (original.Format >= 8)
                    expected.StatAlignment = candidate.StatAlignment;
                else if (original.Format >= 5)
                    expected.Nature = candidate.Nature;
                if (policy == BatchMutationPolicy.CachedBuildWithMoves &&
                    !expected.Moves.AsSpan().SequenceEqual(candidate.Moves))
                    expected.SetMoves(candidate.Moves, false);
                expected.ResetPartyStats();
                break;
            default:
                return false;
        }
        expected.RefreshChecksum();
        return expected.Data.SequenceEqual(candidate.Data);
    }
}
