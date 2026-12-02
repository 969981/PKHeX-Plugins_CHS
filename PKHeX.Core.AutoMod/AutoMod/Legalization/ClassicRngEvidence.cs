using System;
using System.Collections.Generic;
using System.Threading;

namespace PKHeX.Core.AutoMod;

public sealed record ClassicRngEvidenceReport(bool Eligible, bool InputLegal, string EncounterType,
    PIDType? ObservedMethod, int PidSeedCount, uint[] Method1OriginSeeds)
{
    public bool Method1Compatible => Method1OriginSeeds.Length != 0;
    public string Status => !Eligible ? "NotEligible" :
        Method1Compatible ? "Method1Compatible" : "NoMethod1Match";
}

/// <summary>
/// Read-only native Gen3/4 classic RNG audit. A mathematical PID/IV
/// correlation is not proof of a valid encounter or historical origin.
/// </summary>
public static class ClassicRngEvidence
{
    public static ClassicRngEvidenceReport Inspect(PKM source, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var gate = RepairCoreGate.Enter(cancellationToken);
        if (source is not (PK3 or PK4) || source.Species == 0 || source.IsEgg || source.WasEgg ||
            !source.Version.IsValidSavedVersion() || source.Context != source.Version.Context)
            return new(false, false, "", null, 0, []);

        // Work exclusively with a detached decoded copy even when invoking
        // Core APIs. In native Gen3/4 the EC accessor represents the PID.
        var copy = RepairEntityClone.CopyDecoded(source);
        uint pid = copy.EncryptionConstant;
        uint packed = copy.GetIVs();
        Span<uint> seeds = stackalloc uint[LCRNG.MaxCountSeedsPID];
        int count = LCRNGReversal.GetSeeds(seeds, pid << 16, pid & 0xFFFF0000);
        var matches = new List<uint>(count);
        for (int i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            APILegality.CheckSearchBudget();
            uint seed = seeds[i];
            uint state = seed;
            uint low = LCRNG.Next16(ref state);
            uint high = LCRNG.Next16(ref state);
            uint first = LCRNG.Next15(ref state);
            uint second = LCRNG.Next15(ref state);
            if (((high << 16) | low) == pid && ((second << 15) | first) == packed)
                matches.Add(seed);
        }
        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var method = MethodFinder.Analyze(copy);
        var analysis = new LegalityAnalysis(copy);
        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        return new(true, analysis.Valid, analysis.EncounterOriginal.GetType().Name,
            method.Type, count, matches.ToArray());
    }
}
