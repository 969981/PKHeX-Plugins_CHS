using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace AutoModPlugins.GUI;

internal enum MarkdownAssetKind { Sprite, Item, Ribbon }

internal readonly record struct MarkdownAsset(string FullPath, string RelativePath);

/// <summary>Report-local on-disk assets. Standalone exports retain hashes and paths, not PNG payloads.</summary>
internal sealed class MarkdownAssetCache(string directory, ReportImageEncodingCache? sharedEncoding = null)
{
    private readonly ReportImageEncodingCache? _shared = sharedEncoding;
    private readonly ReportPngEncoder _encoder = new();
    private readonly Dictionary<Image, ReportImageHash> _hashByReference = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ReportImageHash, string> _writtenByHash = [];
    private readonly Dictionary<(MarkdownAssetKind Kind, int SemanticId, ReportImageHash Hash), MarkdownAsset> _assets = [];
    private readonly Dictionary<(MarkdownAssetKind Kind, int SemanticId, int MediaId), MarkdownAsset> _sharedAssets = [];

    internal int StandaloneEncodingCount { get; private set; }
    internal int StandaloneScratchCapacity => _encoder.Capacity;
    internal int StandaloneUniqueContentCount => _writtenByHash.Count;

    internal MarkdownAsset GetOrWrite(Image image, MarkdownAssetKind kind, int semanticId, string preferredName)
    {
        if (_shared is not null)
        {
            int mediaId = _shared.GetOrAdd(image);
            var sharedKey = (kind, semanticId, mediaId);
            if (_sharedAssets.TryGetValue(sharedKey, out var sharedAsset))
                return sharedAsset;

            sharedAsset = WriteNew(preferredName, _shared.Media[mediaId - 1], null);
            _sharedAssets.Add(sharedKey, sharedAsset);
            return sharedAsset;
        }

        ReadOnlySpan<byte> encoded = default;
        if (!_hashByReference.TryGetValue(image, out var hash))
        {
            encoded = _encoder.Encode(image, out hash);
            StandaloneEncodingCount++;
        }
        var key = (kind, semanticId, hash);
        if (!_assets.TryGetValue(key, out var asset))
        {
            // A different semantic namespace may need its own filename. Copy the previously
            // published bytes from disk rather than re-encoding or retaining a byte array.
            _writtenByHash.TryGetValue(hash, out var existing);
            asset = WriteNew(preferredName, encoded, existing);
            _writtenByHash.TryAdd(hash, asset.FullPath);
            _assets.Add(key, asset);
        }

        // Never remember a reference until its output is successfully available.
        _hashByReference.TryAdd(image, hash);
        return asset;
    }

    private MarkdownAsset WriteNew(string preferredName, ReadOnlySpan<byte> encoded, string? existing)
    {
        string name = preferredName;
        string stem = Path.GetFileNameWithoutExtension(preferredName);
        string extension = Path.GetExtension(preferredName);
        string fullPath = Path.Combine(directory, name);
        for (int suffix = 2; File.Exists(fullPath); suffix++)
        {
            name = $"{stem}_{suffix}{extension}";
            fullPath = Path.Combine(directory, name);
        }

        // CreateNew prevents overwrites; only remove an incomplete file that we created.
        bool created = false;
        try
        {
            using var file = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            created = true;
            if (existing is not null)
            {
                using var source = File.OpenRead(existing);
                source.CopyTo(file);
            }
            else
                file.Write(encoded);
        }
        catch
        {
            if (created)
            {
                try { File.Delete(fullPath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            throw;
        }

        return new MarkdownAsset(fullPath, Path.Combine(Path.GetFileName(directory), name));
    }
}
