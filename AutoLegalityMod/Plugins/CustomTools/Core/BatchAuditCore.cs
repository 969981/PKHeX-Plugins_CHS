using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PKHeX.Core;

namespace AutoModPlugins;

internal sealed record BatchAuditRow(int Index, int Box, int Slot, ushort Species, string Status,
    string? OriginalHash, string? CandidateHash, string? ActualHash, bool? CandidateMatchesActual,
    IReadOnlyList<string> PlannedDiff, IReadOnlyList<string> ActualDiff, IReadOnlyList<string> NormalizationDiff);

internal sealed record BatchAuditReport(string Operation, string Stage, string Game, DateTimeOffset CreatedUtc,
    IReadOnlyList<BatchAuditRow> Rows, string? OperationId = null,
    IReadOnlyList<BatchWorkflowStepResult>? WorkflowSteps = null);

internal static class BatchAuditCore
{
    // Call with a read-back save only after the transaction has succeeded.
    internal static BatchAuditReport Create(string operation, BatchPlan plan, SaveFile? readback = null)
    {
        var rows = new List<BatchAuditRow>();
        int width = plan.Snapshot.BoxSlotCount;
        foreach (var change in plan.Changes)
        {
            var before = plan.Snapshot.GetBoxSlotAtIndex(change.Index);
            var candidate = change.Candidate;
            var actual = readback?.GetBoxSlotAtIndex(change.Index);
            rows.Add(new(change.Index, change.Index / width + 1, change.Index % width + 1,
                before.Species, actual is null ? "Planned" : "Applied",
                Hash(change.Original), Hash(candidate.Data), actual is null ? null : Hash(actual.Data),
                actual is null ? null : candidate.Data.SequenceEqual(actual.Data),
                BatchFieldDiff.Describe(before, candidate),
                actual is null ? [] : BatchFieldDiff.Describe(before, actual),
                actual is null ? [] : BatchFieldDiff.Describe(candidate, actual)));
        }
        foreach (var skip in plan.Diagnostics)
            rows.Add(new(skip.Index, skip.Index / width + 1, skip.Index % width + 1, skip.Species,
                skip.Reason.ToString(), null, null, null, null, [], [], []));
        return new(operation, readback is null ? "Preview" : "CommittedReadback",
            plan.Snapshot.Version.ToString(), DateTimeOffset.UtcNow, rows.OrderBy(z => z.Index).ToArray(),
            plan.OperationId, plan.WorkflowSteps.Count == 0 ? null : plan.WorkflowSteps);
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    internal static string ToJson(BatchAuditReport report) => JsonSerializer.Serialize(report,
        new JsonSerializerOptions { WriteIndented = true });

    internal static string ToCsv(BatchAuditReport report)
    {
        var csv = new StringBuilder();
        csv.AppendLine("operation,stage,game,box,slot,species,status,original_sha256,candidate_sha256,actual_sha256,candidate_matches_actual,planned_diff,actual_diff,normalization_diff,operation_id,workflow_steps_json");
        foreach (var row in report.Rows)
        {
            string?[] cells = [report.Operation, report.Stage, report.Game, row.Box.ToString(), row.Slot.ToString(),
                row.Species.ToString(), row.Status, row.OriginalHash, row.CandidateHash, row.ActualHash,
                row.CandidateMatchesActual?.ToString(), string.Join("; ", row.PlannedDiff),
                string.Join("; ", row.ActualDiff), string.Join("; ", row.NormalizationDiff), report.OperationId,
                report.WorkflowSteps is null ? null : JsonSerializer.Serialize(report.WorkflowSteps)];
            csv.AppendLine(string.Join(",", cells.Select(EscapeCsv)));
        }
        return csv.ToString();
    }

    private static string EscapeCsv(string? value)
    {
        value ??= string.Empty;
        // Mitigate spreadsheet formula interpretation of user-controlled text.
        var trimmed = value.TrimStart();
        if (trimmed.Length > 0 && "=+-@".Contains(trimmed[0]))
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    internal static void Write(string path, BatchAuditReport report)
    {
        var json = string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase);
        File.WriteAllText(path, json ? ToJson(report) : ToCsv(report), new UTF8Encoding(!json));
    }
}
