using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace PKHeX.Core.AutoMod;

[Flags]
public enum GiftIdentityField { PID = 1, EC = 2 }

public enum GiftPidEvidence { NotRequested, FixedValue, TrainerDerivedStar, TrainerDerivedSquare }

public sealed record GiftIdentityCandidate(uint PID, uint EC, int CardID)
{
    public GiftPidEvidence PidEvidence { get; init; }
}
public sealed record GiftIdentityEvidenceReport(bool Eligible, bool FixedDomainComplete, int TemplatesExamined,
    int FixedTemplatesExamined, int VariableTemplatesSkipped, GiftIdentityCandidate[] Candidates)
{
    public bool IncludesDerivedPid { get; init; }
    public int DerivedTemplatesExamined { get; init; }
    // This report is intentionally not a proof of uniqueness in the full RNG domain.
    public string Status => !Eligible ? "NotEligible" : !FixedDomainComplete ? "Incomplete" :
        Candidates.Length == 0 ? "NoFixedCandidate" : "FixedCandidates";
}

/// <summary>Read-only audit of explicitly fixed WC9 identity fields, not a repair authorization.</summary>
public static class GiftIdentityEvidence
{
    internal static bool TryGetFixedValues(WC9 gift, PKM source, GiftIdentityField fields, out uint pid, out uint ec)
    {
        pid = source.PID;
        ec = source.EncryptionConstant;
        if ((fields & GiftIdentityField.EC) != 0)
        {
            if (gift.EncryptionConstant == 0) return false;
            ec = gift.EncryptionConstant;
        }
        if ((fields & GiftIdentityField.PID) != 0)
        {
            // Forced shiny types derive PID using the receiving trainer;
            // keep them out of this raw fixed-value evidence domain.
            if (gift.PIDType != ShinyType8.FixedValue) return false;
            pid = gift.PID;
        }
        return true;
    }

    internal static bool TryGetDeterministicValues(WC9 gift, PKM source, GiftIdentityField fields,
        bool includeDerivedPid, out uint pid, out uint ec, out GiftPidEvidence evidence)
    {
        evidence = GiftPidEvidence.NotRequested;
        if (TryGetFixedValues(gift, source, fields, out pid, out ec))
        {
            if ((fields & GiftIdentityField.PID) != 0) evidence = GiftPidEvidence.FixedValue;
            return true;
        }
        if (!includeDerivedPid || (fields & GiftIdentityField.PID) == 0 ||
            ((fields & GiftIdentityField.EC) != 0 && gift.EncryptionConstant == 0))
            return false;
        uint xor;
        switch (gift.PIDType)
        {
            case ShinyType8.AlwaysStar:
                xor = 1; evidence = GiftPidEvidence.TrainerDerivedStar; break;
            case ShinyType8.AlwaysSquare:
                xor = 0; evidence = GiftPidEvidence.TrainerDerivedSquare; break;
            default: return false;
        }
        // Mirror pinned WC9 GetPID(ITrainerID32, ShinyType8); use the
        // actual stored trainer, including older distribution ID handling.
        uint low = gift.PID & 0xFFFF;
        pid = ((xor ^ low ^ source.TID16 ^ source.SID16) << 16) | low;
        ec = (fields & GiftIdentityField.EC) != 0 ? gift.EncryptionConstant : source.EncryptionConstant;
        return true;
    }

    public static GiftIdentityEvidenceReport Inspect(PKM source, GiftIdentityField fields,
        CancellationToken cancellationToken = default) => Inspect(source, fields, false, cancellationToken);

    /// <summary>Optionally include trainer-derived PID rules. Still no write authorization.</summary>
    public static GiftIdentityEvidenceReport Inspect(PKM source, GiftIdentityField fields, bool includeDerivedPid,
        CancellationToken cancellationToken = default)
    {
        if (fields == 0 || (fields & ~(GiftIdentityField.PID | GiftIdentityField.EC)) != 0)
            throw new ArgumentOutOfRangeException(nameof(fields));
        cancellationToken.ThrowIfCancellationRequested();
        using var gate = RepairCoreGate.Enter(cancellationToken);
        if (source is not PK9 || source.Species == 0 || source.IsEgg || source.WasEgg ||
            !source.FatefulEncounter || source is IHomeTrack { HasTracker: true } ||
            !source.Version.IsValidSavedVersion() || source.Context != source.Version.Context ||
            !source.HasOriginalMetLocation || new LegalityAnalysis(source).Valid)
            return new(false, false, 0, 0, 0, []) { IncludesDerivedPid = includeDerivedPid };

        var timer = Stopwatch.StartNew();
        int examined = 0, fixedCount = 0, derivedCount = 0, skipped = 0;
        var candidates = new List<GiftIdentityCandidate>();
        var visited = new HashSet<(uint PID, uint EC)>();
        GiftIdentityEvidenceReport Finish(bool complete) =>
            new(true, complete, examined, fixedCount, skipped, candidates.ToArray())
            { IncludesDerivedPid = includeDerivedPid, DerivedTemplatesExamined = derivedCount };
        foreach (var gift in EncounterEvent.GetAllEvents(false).OfType<WC9>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            APILegality.CheckSearchBudget();
            if (timer.ElapsedMilliseconds >= 3000) return Finish(false);
            if (!gift.IsEntity || gift.IsEgg || gift.Species != source.Species ||
                gift.Form != source.Form || !gift.Version.Contains(source.Version) ||
                !gift.CanBeReceivedByVersion(source) ||
                gift.Location != source.MetLocation || (gift.MetLevel != 0 && gift.MetLevel != source.MetLevel) ||
                (gift.Ball == 0 ? 4 : gift.Ball) != source.Ball)
                continue;
            examined++;
            if (!TryGetDeterministicValues(gift, source, fields, includeDerivedPid, out uint pid, out uint ec, out var evidence))
            { skipped++; continue; }
            if (evidence is GiftPidEvidence.TrainerDerivedStar or GiftPidEvidence.TrainerDerivedSquare) derivedCount++;
            else fixedCount++;
            if (pid == source.PID && ec == source.EncryptionConstant) continue;
            if (visited.Contains((pid, ec))) continue;
            if (visited.Count >= 2048) return Finish(false);
            visited.Add((pid, ec));
            var copy = RepairEntityClone.CopyDecoded(source);
            copy.PID = pid;
            copy.EncryptionConstant = ec;
            copy.RefreshChecksum();
            // Preserve shiny state, other identity and every non-requested semantic field.
            if (copy.IsShiny != source.IsShiny) continue;
            var delta = RepairChangeReport.Compare(source, copy);
            if (!delta.Fields.All(z => z.Field == "ChecksumValid" ||
                (z.Field == "PID" && (fields & GiftIdentityField.PID) != 0) ||
                (z.Field == "EC" && (fields & GiftIdentityField.EC) != 0)))
                continue;
            var analysis = new LegalityAnalysis(copy);
            if (!analysis.Valid || analysis.EncounterOriginal is not WC9 matched ||
                matched.Species != source.Species || matched.Form != source.Form ||
                !matched.Version.Contains(source.Version) ||
                !matched.CanBeReceivedByVersion(source) ||
                !TryGetDeterministicValues(matched, source, fields, includeDerivedPid, out uint matchedPid, out uint matchedEc, out var matchedEvidence) ||
                matchedPid != pid || matchedEc != ec)
                continue;
            candidates.Add(new(pid, ec, matched.CardID) { PidEvidence = matchedEvidence });
        }
        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        return Finish(timer.ElapsedMilliseconds < 3000);
    }
}
