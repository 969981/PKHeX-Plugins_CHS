using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace PKHeX.Core.AutoMod;

[Flags]
public enum GiftIdentityField { PID = 1, EC = 2 }

public sealed record GiftIdentityCandidate(uint PID, uint EC, int CardID);
public sealed record GiftIdentityEvidenceReport(bool Eligible, bool FixedDomainComplete, int TemplatesExamined,
    int FixedTemplatesExamined, int VariableTemplatesSkipped, GiftIdentityCandidate[] Candidates)
{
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

    public static GiftIdentityEvidenceReport Inspect(PKM source, GiftIdentityField fields,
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
            return new(false, false, 0, 0, 0, []);

        var timer = Stopwatch.StartNew();
        int examined = 0, fixedCount = 0, skipped = 0;
        var candidates = new List<GiftIdentityCandidate>();
        var visited = new HashSet<(uint PID, uint EC)>();
        GiftIdentityEvidenceReport Finish(bool complete) =>
            new(true, complete, examined, fixedCount, skipped, candidates.ToArray());
        foreach (var gift in EncounterEvent.GetAllEvents(false).OfType<WC9>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            APILegality.CheckSearchBudget();
            if (timer.ElapsedMilliseconds >= 3000) return Finish(false);
            if (!gift.IsEntity || gift.IsEgg || gift.Species != source.Species ||
                gift.Form != source.Form || !gift.Version.Contains(source.Version) ||
                gift.Location != source.MetLocation || (gift.MetLevel != 0 && gift.MetLevel != source.MetLevel) ||
                (gift.Ball == 0 ? 4 : gift.Ball) != source.Ball)
                continue;
            examined++;
            if (!TryGetFixedValues(gift, source, fields, out uint pid, out uint ec))
            { skipped++; continue; }
            fixedCount++;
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
                !TryGetFixedValues(matched, source, fields, out uint matchedPid, out uint matchedEc) ||
                matchedPid != pid || matchedEc != ec)
                continue;
            candidates.Add(new(pid, ec, matched.CardID));
        }
        cancellationToken.ThrowIfCancellationRequested();
        APILegality.CheckSearchBudget();
        return Finish(timer.ElapsedMilliseconds < 3000);
    }
}
