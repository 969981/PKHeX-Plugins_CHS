using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Security.Cryptography;

namespace AutoModPlugins.GUI;

/// <summary>Per-document PNG encoding and unique media index. Does not own input images.</summary>
internal sealed class ReportImageCache
{
    private readonly Dictionary<Image, int> _byReference = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, int> _byContent = new(StringComparer.Ordinal);
    private readonly List<byte[]> _media = [];
    // Managed-only scratch stream, scoped to this document cache. Retain at most the largest encoding buffer.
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
