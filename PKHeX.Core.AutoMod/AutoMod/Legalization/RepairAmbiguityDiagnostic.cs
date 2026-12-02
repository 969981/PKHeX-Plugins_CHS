using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace PKHeX.Core.AutoMod;

public enum RepairDiagnosticField { Ball, OriginVersion, MetLocation }

public sealed record RepairCompatibleValue(int Value, string EncounterType, string EncounterVersion);
public sealed record RepairAmbiguityReport(RepairDiagnosticField Field, bool Eligible, bool Complete,
    int Attempted, RepairCompatibleValue[] Candidates)
{
    public string Status => !Eligible ? "NotEligible" : !Complete ? "Incomplete" :
        Candidates.Length == 0 ? "NoCandidate" : Candidates.Length == 1 ? "Unique" : "Ambiguous";
    // All candidates in this diagnostic change exactly one requested field.
    // Numeric ordering is presentation only; it must never break a repair tie.
    public RepairCompatibleValue[] GetPreviewOrder(int? externallyPreferredValue = null)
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
public static class RepairAmbiguityDiagnostic
{
    public static RepairAmbiguityReport Inspect(PKM source, RepairDiagnosticField field) => Inspect(source, field, CancellationToken.None);

    public static RepairAmbiguityReport Inspect(PKM source, RepairDiagnosticField field, CancellationToken cancellationToken)
    {
        using var gate = RepairCoreGate.Enter(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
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
            case RepairDiagnosticField.MetLocation when source.WasEgg && !source.FatefulEncounter &&
                source.Context is EntityContext.Gen4 or EntityContext.Gen5 or EntityContext.Gen8b &&
                source.Version.IsValidSavedVersion() && source.Version.Context == source.Context &&
                source.HasOriginalMetLocation && source.MetLocation == ushort.MaxValue:
                values.AddRange(GameInfo.GetLocationList(source.Version, source.Context, egg: false)
                    .Select(z => z.Value).Where(z => z >= 0 && z < ushort.MaxValue).Distinct());
                break;
            default:
                return new(field, false, false, 0, []);
        }

        var candidates = new List<RepairCompatibleValue>();
        var timer = Stopwatch.StartNew();
        int attempted = 0;
        foreach (int value in values)
        {
            cancellationToken.ThrowIfCancellationRequested();
            APILegality.CheckSearchBudget();
            if (timer.ElapsedMilliseconds >= 3000)
                return new(field, true, false, attempted, candidates.ToArray());
            attempted++;
            if (TryCreateCandidate(source, field, value, out var description) is not null)
                candidates.Add(description!);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new(field, true, true, attempted, candidates.ToArray());
    }

    // Explicit selection only, using a fresh complete report; a stale or
    // incomplete preview must never authorize a write. Caller owns the result.
    public static PKM? TryCreateSelected(PKM source, RepairDiagnosticField field, int selectedValue)
    {
        using var gate = RepairCoreGate.Enter();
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
        if (field == RepairDiagnosticField.MetLocation && source.WasEgg && source is not PK3 &&
            (analysis.EncounterOriginal is not IEncounterEgg egg || egg.Context != source.Context ||
             !egg.Version.Contains(source.Version)))
            return null;
        var expectedField = field switch
        {
            RepairDiagnosticField.Ball => "Ball",
            RepairDiagnosticField.OriginVersion => "Version",
            RepairDiagnosticField.MetLocation => "MetLocation",
            _ => "",
        };
        var delta = RepairChangeReport.Compare(source, copy);
        if (!delta.Fields.Any(z => z.Field == expectedField) ||
            delta.Fields.Any(z => z.Field != expectedField && z.Field != "ChecksumValid"))
            return null;
        description = new(value, analysis.EncounterOriginal.GetType().Name,
            analysis.EncounterOriginal.Version.ToString());
        return copy;
    }
}
