using System;

namespace PKHeX.Core.AutoMod;

/// <summary>Detached, independently validated local correction of ordinary EV and PP bounds.</summary>
internal static class IndependentStatRepair
{
    internal static PKM? TryRepair(PKM source)
    {
        if (source.Species == 0 || source.IsEgg) return null;
        var candidate = RepairEntityClone.CopyDecoded(source);
        if (!ApplyKnownBounds(candidate)) return null;
        candidate.RefreshChecksum();
        return FinalLegalityValidator.IsAccepted(candidate) ? candidate : null;
    }

    // Tentative edits on a detached working copy only. The caller must validate
    // the complete candidate before exposing it to a save file.
    internal static bool ApplyKnownBounds(PKM candidate)
    {
        if (candidate.Species == 0 || candidate.IsEgg) return false;
        bool changed = RepairEVs(candidate);
        changed |= RepairPP(candidate);
        return changed;
    }

    private static bool RepairEVs(PKM pk)
    {
        // GB stat experience is not ordinary EVs. Let's Go has separate
        // awakening values; its stored EV fields must be zero.
        if (pk.Format < 3) return false;
        if (pk is PB7)
        {
            if (!pk.Version.IsValidSavedVersion() || pk.Version.Context != pk.Context ||
                pk is IHomeTrack { HasTracker: true } || pk.EVTotal == 0)
                return false;
            pk.SetEVs([0, 0, 0, 0, 0, 0]);
            return true;
        }
        // PA8 has separate stored EV bytes and Ganbaru values. Do not touch GV.
        if (pk is PA8 && pk.Version != GameVersion.PLA) return false;
        Span<int> evs = stackalloc int[6];
        pk.GetEVs(evs);
        bool changed = false;
        int sum = 0;
        for (int i = 0; i < evs.Length; i++)
        {
            int value = Math.Clamp(evs[i], 0, Math.Min(pk.MaxEV, pk.Format >= 6 ? 252 : 255));
            changed |= evs[i] != value;
            evs[i] = value;
            sum += value;
        }

        if (sum > 510)
        {
            // Preserve relative investment; use largest remainders to allocate
            // the remaining points deterministically without exceeding caps.
            Span<int> remainders = stackalloc int[6];
            int assigned = 0;
            for (int i = 0; i < evs.Length; i++)
            {
                int scaled = evs[i] * 510;
                remainders[i] = scaled % sum;
                evs[i] = scaled / sum;
                assigned += evs[i];
            }
            while (assigned < 510)
            {
                int best = 0;
                for (int i = 1; i < remainders.Length; i++)
                    if (remainders[i] > remainders[best]) best = i;
                evs[best]++;
                remainders[best] = -1;
                assigned++;
            }
            changed = true;
        }

        if (changed) pk.SetEVs(evs);
        return changed;
    }

    private static bool RepairPP(PKM pk)
    {
        // Core's special PP rules: PLA has no PP Ups; native Z-A has
        // unused PP stored at the base maximum. Do not apply the Z-A
        // rule to HOME arrivals, which may legitimately retain zero PP.
        bool legends = pk is PA8 || pk.Context == EntityContext.Gen9a;
        bool za = pk.Context == EntityContext.Gen9a;
        if (legends && (!pk.Version.IsValidSavedVersion() || pk.Version.Context != pk.Context ||
            pk is IHomeTrack { HasTracker: true })) return false;
        Span<ushort> moves = stackalloc ushort[4];
        pk.GetMoves(moves);
        Span<int> pp = [pk.Move1_PP, pk.Move2_PP, pk.Move3_PP, pk.Move4_PP];
        Span<int> ups = [pk.Move1_PPUps, pk.Move2_PPUps, pk.Move3_PPUps, pk.Move4_PPUps];
        bool changed = false;
        for (int i = 0; i < moves.Length; i++)
        {
            ushort move = moves[i];
            if (move > pk.MaxMoveID) continue;
            int newUps = legends || move == 0 ? 0 : Math.Clamp(ups[i], 0, 3);
            int maxPP = move == 0 ? 0 : pk.GetMovePP(move, newUps);
            int newPP = za ? maxPP : Math.Clamp(pp[i], 0, maxPP);
            changed |= newUps != ups[i] || newPP != pp[i];
            ups[i] = newUps;
            pp[i] = newPP;
        }
        if (!changed) return false;
        pk.Move1_PPUps = ups[0]; pk.Move2_PPUps = ups[1]; pk.Move3_PPUps = ups[2]; pk.Move4_PPUps = ups[3];
        pk.Move1_PP = pp[0]; pk.Move2_PP = pp[1]; pk.Move3_PP = pp[2]; pk.Move4_PP = pp[3];
        return true;
    }
}
