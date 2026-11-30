using System.Collections.Generic;
using DrawingImage = System.Drawing.Image;
using PdfImage = QuestPDF.Infrastructure.Image;

namespace AutoModPlugins.GUI;

/// <summary>Document-local native image cache. Only joint exports retain a separate PNG byte store.</summary>
internal sealed class QuestPdfImageCache
{
    private readonly ReportImageEncodingCache? _shared;
    private readonly Dictionary<int, PdfImage> _sharedImages = [];
    private readonly Dictionary<DrawingImage, PdfImage> _byReference = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ReportImageHash, PdfImage> _byContent = [];
    private readonly ReportPngEncoder _encoder = new();
    private int _encodingCount;

    internal QuestPdfImageCache(ReportImageEncodingCache? encoding = null)
    {
        _shared = encoding;
    }

    internal int EncodingCount => _shared?.EncodingCount ?? _encodingCount;
    internal int SharedImageCount => _shared is null ? _byContent.Count : _sharedImages.Count;

    // Counts only the separate managed PNG store, not QuestPDF's own native/managed resources.
    internal long RetainedPngPayloadBytes
    {
        get
        {
            long total = 0;
            if (_shared is not null)
                foreach (var bytes in _shared.Media)
                    total += bytes.Length;
            return total;
        }
    }

    internal PdfImage GetOrAdd(DrawingImage image)
    {
        if (_shared is not null)
        {
            int id = _shared.GetOrAdd(image);
            if (_sharedImages.TryGetValue(id, out var existing))
                return existing;

            var shared = PdfImage.FromBinaryData(_shared.Media[id - 1]);
            _sharedImages.Add(id, shared);
            return shared;
        }

        if (_byReference.TryGetValue(image, out var decoded))
            return decoded;

        var encoded = _encoder.Encode(image, out var hash);
        _encodingCount++;
        if (!_byContent.TryGetValue(hash, out decoded))
        {
            // QuestPDF receives an independent array; scratch memory may be overwritten.
            // We do not retain that array in a second managed media index.
            decoded = PdfImage.FromBinaryData(encoded.ToArray());
            _byContent.Add(hash, decoded);
        }
        _byReference.Add(image, decoded);
        return decoded;
    }
}
