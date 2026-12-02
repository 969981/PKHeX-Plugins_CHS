using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace PKHeX.Core.AutoMod;

public sealed record ClassicMethodEvidence(PIDType Method, int PidSeedCount, uint[] OriginSeeds)
{
    public bool Compatible => OriginSeeds.Length != 0;
}

public sealed record ClassicRngEvidenceReport(bool Eligible, bool InputLegal, string EncounterType,
    PIDType? ObservedMethod, int PidSeedCount, uint[] Method1OriginSeeds)
{
    public bool Method1Compatible => Method1OriginSeeds.Length != 0;
    public ClassicMethodEvidence[] ClassicMethods { get; init; } = [];
    public bool AnyClassicMethodCompatible => ClassicMethods.Any(z => z.Compatible);
    public string ClassicStatus => !Eligible ? "NotEligible" :
        AnyClassicMethodCompatible ? "ClassicMethodCompatible" : "NoClassicMethodMatch";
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
        var methods = new ClassicMethodEvidence[4];
        methods[0] = Replay(PIDType.Method_1, seeds[..count], pid, packed, cancellationToken);
        methods[1] = Replay(PIDType.Method_2, seeds[..count], pid, packed, cancellationToken);
        methods[3] = Replay(PIDType.Method_4, seeds[..count], pid, packed, cancellationToken);
        int skippedPidCount = LCRNGReversalSkip.GetSeeds(seeds, pid << 16, pid & 0xFFFF0000);
        methods[2] = Replay(PIDType.Method_3, seeds[..skippedPidCount], pid, packed, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        var method = MethodFinder.Analyze(copy);
        var analysis = new LegalityAnalysis(copy);
        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        return new(true, analysis.Valid, analysis.EncounterOriginal.GetType().Name,
            method.Type, count, methods[0].OriginSeeds) { ClassicMethods = methods };
    }

    private static ClassicMethodEvidence Replay(PIDType method, ReadOnlySpan<uint> seeds,
        uint pid, uint packed, CancellationToken cancellationToken)
    {
        var matches = new List<uint>(seeds.Length);
        foreach (uint seed in seeds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            APILegality.CheckSearchBudget();
            uint state = seed;
            uint low = LCRNG.Next16(ref state);
            if (method == PIDType.Method_3) state = LCRNG.Next(state);
            uint high = LCRNG.Next16(ref state);
            if (method == PIDType.Method_2) state = LCRNG.Next(state);
            uint first = LCRNG.Next15(ref state);
            if (method == PIDType.Method_4) state = LCRNG.Next(state);
            uint second = LCRNG.Next15(ref state);
            if (((high << 16) | low) == pid && ((second << 15) | first) == packed)
                matches.Add(seed);
        }
        return new(method, seeds.Length, matches.Distinct().OrderBy(z => z).ToArray());
    }
}
