using System;
using System.Text.Json;

namespace AutoModPlugins;

internal static class BatchWorkflowCodec
{
    internal const int MaxJsonLength = 262144;

    internal static string Serialize(BatchWorkflow workflow)
    {
        BatchWorkflowCore.ValidateConfiguration(workflow);
        var json = JsonSerializer.Serialize(workflow, BatchPresetCore.Options);
        if (json.Length > MaxJsonLength)
            throw new ArgumentException("Workflow exceeds size limit.", nameof(workflow));
        return json;
    }

    internal static BatchWorkflow Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > MaxJsonLength)
            throw new ArgumentException("Workflow exceeds size limit.", nameof(json));
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        BatchPresetCore.RejectDuplicateMembers(document.RootElement);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("schemaVersion", out _))
            throw new JsonException("Missing workflow schema version.");
        var workflow = JsonSerializer.Deserialize<BatchWorkflow>(json, BatchPresetCore.Options)
            ?? throw new JsonException("Missing workflow.");
        BatchWorkflowCore.ValidateConfiguration(workflow);
        return workflow with { Steps = Array.AsReadOnly(System.Linq.Enumerable.ToArray(workflow.Steps)) };
    }
}
