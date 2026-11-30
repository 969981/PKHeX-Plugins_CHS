using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Security.Cryptography;

namespace AutoModPlugins.GUI;

/// <summary>Per-export PNG encoding storage. Does not own or mutate input images.</summary>
internal sealed class ReportImageEncodingCache
{
    private readonly Dictionary<Image, int> _byReference = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, int> _byContent = new(StringComparer.Ordinal);
    private readonly List<byte[]> _media = [];
    // Managed-only scratch stream, scoped to this export cache. Retain at most the largest encoding buffer.
    private readonly MemoryStream _encodingBuffer = new();
    internal IReadOnlyList<byte[]> Media => _media;
    internal int EncodingCount { get; private set; }

    internal int GetOrAdd(Image image)
    {
        if (_byReference.TryGetValue(image, out var id))
            return id;

        _encodingBuffer.SetLength(0);
        _encodingBuffer.Position = 0;
        image.Save(_encodingBuffer, ImageFormat.Png);
        EncodingCount++;

        // Hash only the written bytes, never the unused capacity of the reusable buffer.
        var encoded = _encodingBuffer.GetBuffer().AsSpan(0, checked((int)_encodingBuffer.Length));
        Span<byte> digest = stackalloc byte[32];
        SHA256.HashData(encoded, digest);
        var hash = Convert.ToHexString(digest);
        if (!_byContent.TryGetValue(hash, out id))
        {
            // Unique media must own an immutable copy; duplicates allocate no PNG byte array.
            _media.Add(encoded.ToArray());
            id = _media.Count;
            _byContent.Add(hash, id);
        }
        _byReference.Add(image, id);
        return id;
    }
}

/// <summary>Document-local media IDs backed by an optionally shared PNG encoding store.</summary>
internal sealed class ReportImageCache
{
    private readonly ReportImageEncodingCache _encoding;
    private readonly Dictionary<int, int> _localIds = [];
    private readonly List<byte[]> _media = [];

    internal ReportImageCache(ReportImageEncodingCache? encoding = null)
    {
        _encoding = encoding ?? new ReportImageEncodingCache();
    }

    internal IReadOnlyList<byte[]> Media => _media;
    internal int EncodingCount => _encoding.EncodingCount;

    internal int GetOrAdd(Image image)
    {
        int sharedId = _encoding.GetOrAdd(image);
        if (_localIds.TryGetValue(sharedId, out int localId))
            return localId;

        // The encoded array is immutable by convention; only the reference is shared.
        _media.Add(_encoding.Media[sharedId - 1]);
        localId = _media.Count;
        _localIds.Add(sharedId, localId);
        return localId;
    }
}
