using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace PKHeX.Core.AutoMod;

internal enum RepairDiagnosticField { Ball, OriginVersion, MetLocation }

internal sealed record RepairCompatibleValue(int Value, string EncounterType, string EncounterVersion);
internal sealed record RepairAmbiguityReport(RepairDiagnosticField Field, bool Eligible, bool Complete,
    int Attempted, RepairCompatibleValue[] Candidates)
{
    internal string Status => !Eligible ? "NotEligible" : !Complete ? "Incomplete" :
        Candidates.Length == 0 ? "NoCandidate" : Candidates.Length == 1 ? "Unique" : "Ambiguous";
    // All candidates in this diagnostic change exactly one requested field.
    // Numeric ordering is presentation only; it must never break a repair tie.
    internal RepairCompatibleValue[] GetPreviewOrder(int? externallyPreferredValue = null)
    {
        var result = (RepairCompatibleValue[])Candidates.Clone();
        Array.Sort(result, (left, right) =>
        {
            int preferred = (right.Value == externallyPreferredValue).CompareTo(left.Value == externallyPreferredValue);
            return preferred != 0 ? preferred : left.Value.CompareTo(right.Value);
        });
        return result;
    }

}

/// <summary>
/// Read-only, bounded compatibility diagnostic. Does not select a repair, return
/// writable entities, or establish historical provenance. Domains are limited
/// to representable same-context values, not cross-game transfer recovery.
/// </summary>
internal static class RepairAmbiguityDiagnostic
{
    internal static RepairAmbiguityReport Inspect(PKM source, RepairDiagnosticField field)
    {
        if (source.Species == 0 || source.Format < 3 || source.IsEgg ||
            source is IHomeTrack { HasTracker: true } || new LegalityAnalysis(source).Valid)
            return new(field, false, false, 0, []);

        var values = new List<int>();
        switch (field)
        {
            case RepairDiagnosticField.Ball when source.Ball == 0 &&
                source.Version.IsValidSavedVersion() && source.Version.Context == source.Context:
                for (int i = 1; i <= Math.Min((int)source.MaxBallID, byte.MaxValue); i++)
                    values.Add(i);
                break;
            case RepairDiagnosticField.OriginVersion when !source.Version.IsValidSavedVersion():
                var seen = new HashSet<GameVersion>();
                foreach (var version in Enum.GetValues<GameVersion>())
                    if (seen.Add(version) && version.IsValidSavedVersion() && version.Context == source.Context)
                        values.Add((int)version);
                break;
            case RepairDiagnosticField.MetLocation when source is PK3 &&
                source.Version.IsValidSavedVersion() && source.Version.Context == source.Context &&
                source.MetLocation == byte.MaxValue:
                for (int i = 0; i <= byte.MaxValue; i++) values.Add(i);
                break;
            default:
                return new(field, false, false, 0, []);
        }

        var candidates = new List<RepairCompatibleValue>();
        var timer = Stopwatch.StartNew();
        int attempted = 0;
        foreach (int value in values)
        {
            if (timer.ElapsedMilliseconds >= 3000)
                return new(field, true, false, attempted, candidates.ToArray());
            attempted++;
            if (TryCreateCandidate(source, field, value, out var description) is not null)
                candidates.Add(description!);
        }
        return new(field, true, true, attempted, candidates.ToArray());
    }

    // Explicit selection only, using a fresh complete report; a stale or
    // incomplete preview must never authorize a write. Caller owns the result.
    internal static PKM? TryCreateSelected(PKM source, RepairDiagnosticField field, int selectedValue)
    {
        var report = Inspect(source, field);
        if (!report.Eligible || !report.Complete ||
            !Array.Exists(report.Candidates, z => z.Value == selectedValue))
            return null;
        return TryCreateCandidate(source, field, selectedValue, out _);
    }

    private static PKM? TryCreateCandidate(PKM source, RepairDiagnosticField field, int value,
        out RepairCompatibleValue? description)
    {
        description = null;
        var copy = RepairEntityClone.CopyDecoded(source);
        bool stored;
        switch (field)
        {
            case RepairDiagnosticField.Ball:
                copy.Ball = (byte)value;
                stored = copy.Ball == value;
                break;
            case RepairDiagnosticField.OriginVersion:
                copy.Version = (GameVersion)value;
                stored = copy.Version == (GameVersion)value;
                break;
            case RepairDiagnosticField.MetLocation:
                copy.MetLocation = (ushort)value;
                stored = copy.MetLocation == value;
                break;
            default:
                return null;
        }
        if (!stored) return null;
        copy.RefreshChecksum();
        var analysis = new LegalityAnalysis(copy);
        if (!analysis.Valid || copy.PID != source.PID ||
            copy.EncryptionConstant != source.EncryptionConstant ||
            copy.Species != source.Species || copy.Form != source.Form ||
            copy.IsShiny != source.IsShiny || copy.IsEgg != source.IsEgg)
            return null;
        description = new(value, analysis.EncounterOriginal.GetType().Name,
            analysis.EncounterOriginal.Version.ToString());
        return copy;
    }
}
