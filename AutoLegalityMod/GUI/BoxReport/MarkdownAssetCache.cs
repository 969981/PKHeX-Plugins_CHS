using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace AutoModPlugins.GUI;

internal enum MarkdownAssetKind { Sprite, Item, Ribbon }

internal readonly record struct MarkdownAsset(string FullPath, string RelativePath);

/// <summary>Report-local on-disk assets, backed by the same PNG bytes as Office/PDF when exporting jointly.</summary>
internal sealed class MarkdownAssetCache(string directory, ReportImageEncodingCache? sharedEncoding = null)
{
    private readonly ReportImageEncodingCache _encoding = sharedEncoding ?? new();
    private readonly Dictionary<(MarkdownAssetKind Kind, int SemanticId, int MediaId), MarkdownAsset> _assets = [];

    internal MarkdownAsset GetOrWrite(Image image, MarkdownAssetKind kind, int semanticId, string preferredName)
    {
        int mediaId = _encoding.GetOrAdd(image);
        var key = (kind, semanticId, mediaId);
        if (_assets.TryGetValue(key, out var asset))
            return asset;

        // Preserve the first conventional filename; never overwrite distinct content.
        // Item/ribbon IDs remain separate namespaces even when two icons have equal pixels.
        string name = preferredName;
        string stem = Path.GetFileNameWithoutExtension(preferredName);
        string extension = Path.GetExtension(preferredName);
        string fullPath = Path.Combine(directory, name);
        for (int suffix = 2; File.Exists(fullPath); suffix++)
        {
            name = $"{stem}_{suffix}{extension}";
            fullPath = Path.Combine(directory, name);
        }

        // Only publish the lookup after a complete successful write.
        using (var file = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            try { file.Write(_encoding.Media[mediaId - 1]); }
            catch
            {
                file.Dispose();
                try { File.Delete(fullPath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                throw;
            }
        }
        asset = new MarkdownAsset(fullPath, Path.Combine(Path.GetFileName(directory), name));
        _assets.Add(key, asset);
        return asset;
    }
}
