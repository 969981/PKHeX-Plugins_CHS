using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using PKHeX.Core;

namespace AutoModPlugins;

internal enum CollectionFileStatus { Imported, DuplicateFile, InvalidSave, TooLarge, ReadFailed, CapacityLimit }
internal sealed record CollectionFileResult(string FileName, CollectionFileStatus Status, string? SourceId = null,
    string? Detail = null, bool? SaveChecksumsValid = null);
internal sealed record CollectionFileImport(CollectionLibrary Library, IReadOnlyList<CollectionFileResult> Files);

// Read-only import of explicitly selected files. Content hash is computed
// before parsing, because Core may mutate its private input buffer.
internal static class CollectionFileCore
{
    internal const int MaxFiles = 64;
    internal const int MaxFileBytes = 64 * 1024 * 1024;
    internal const int MaxTotalSlots = 65536;

    internal static CollectionFileImport Import(IReadOnlyList<string> paths, bool checkLegality,
        CancellationToken token, IProgress<int>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        token.ThrowIfCancellationRequested();
        if (paths.Count > MaxFiles)
            throw new ArgumentException("Too many selected save files.", nameof(paths));
        var sources = new List<CollectionSource>();
        var results = new List<CollectionFileResult>();
        var imported = new HashSet<string>(StringComparer.Ordinal);
        int capacity = 0;
        for (int i = 0; i < paths.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            string label = Path.GetFileName(paths[i]);
            try
            {
                using var stream = new FileStream(paths[i], FileMode.Open, FileAccess.Read, FileShare.Read);
                long size = stream.Length;
                if (size > MaxFileBytes)
                {
                    results.Add(new(label, CollectionFileStatus.TooLarge));
                    continue;
                }
                if (size <= 0)
                {
                    results.Add(new(label, CollectionFileStatus.InvalidSave));
                    continue;
                }
                var data = new byte[(int)size];
                stream.ReadExactly(data);
                if (stream.ReadByte() != -1)
                    throw new IOException("Save length changed during read.");
                token.ThrowIfCancellationRequested();
                string id = Convert.ToHexString(SHA256.HashData(data));
                if (imported.Contains(id))
                {
                    results.Add(new(label, CollectionFileStatus.DuplicateFile, id));
                    continue;
                }
                if (!SaveUtil.TryGetSaveFile(data.AsMemory(), out var save, paths[i]) ||
                    save.BoxCount <= 0 || save.BoxSlotCount <= 0)
                {
                    results.Add(new(label, CollectionFileStatus.InvalidSave));
                    continue;
                }
                int slots = checked(save.BoxCount * save.BoxSlotCount);
                if (slots > MaxTotalSlots - capacity)
                {
                    results.Add(new(label, CollectionFileStatus.CapacityLimit));
                    continue;
                }
                bool checksums = save.ChecksumsValid;
                var index = CollectionCore.Scan(save, checkLegality, token);
                sources.Add(new(id, label, index));
                imported.Add(id);
                capacity += slots;
                results.Add(new(label, CollectionFileStatus.Imported, id, SaveChecksumsValid: checksums));
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                // Do not expose full local file paths in export diagnostics.
                results.Add(new(label, CollectionFileStatus.ReadFailed, Detail: ex.GetType().Name));
            }
            finally
            {
                progress?.Report(i + 1);
            }
        }
        token.ThrowIfCancellationRequested();
        return new(CollectionLibraryCore.Build(sources, token), results.AsReadOnly());
    }
}
