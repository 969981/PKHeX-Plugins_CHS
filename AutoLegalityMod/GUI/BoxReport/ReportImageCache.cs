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
    internal IReadOnlyList<byte[]> Media => _media;
    internal int EncodingCount { get; private set; }

    internal int GetOrAdd(Image image)
    {
        if (_byReference.TryGetValue(image, out var id))
            return id;

        using var stream = new MemoryStream();
        image.Save(stream, ImageFormat.Png);
        EncodingCount++;
        var bytes = stream.ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        if (!_byContent.TryGetValue(hash, out id))
        {
            _media.Add(bytes);
            id = _media.Count;
            _byContent.Add(hash, id);
        }
        _byReference.Add(image, id);
        return id;
    }
}
