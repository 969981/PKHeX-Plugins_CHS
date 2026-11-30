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
    private readonly Dictionary<ReportImageHash, int> _byContent = [];
    private readonly List<byte[]> _media = [];
    // Managed-only scratch stream, scoped to this export cache. Retain at most the largest encoding buffer.
    private readonly ReportPngEncoder _encoder = new();
    internal IReadOnlyList<byte[]> Media => _media;
    internal int EncodingCount { get; private set; }

    internal int GetOrAdd(Image image)
    {
        if (_byReference.TryGetValue(image, out var id))
            return id;

        var encoded = _encoder.Encode(image, out var hash);
        EncodingCount++;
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

/// <summary>Reusable managed scratch buffer; returned spans are valid until the next encode.</summary>
internal sealed class ReportPngEncoder
{
    private readonly MemoryStream _buffer = new();
    internal int Capacity => _buffer.Capacity;

    internal ReadOnlySpan<byte> Encode(Image image, out ReportImageHash hash)
    {
        _buffer.SetLength(0);
        _buffer.Position = 0;
        image.Save(_buffer, ImageFormat.Png);
        var encoded = _buffer.GetBuffer().AsSpan(0, checked((int)_buffer.Length));
        Span<byte> digest = stackalloc byte[32];
        SHA256.HashData(encoded, digest);
        hash = ReportImageHash.FromDigest(digest);
        return encoded;
    }
}
