using System.Collections.Generic;
using DrawingImage = System.Drawing.Image;
using PdfImage = QuestPDF.Infrastructure.Image;

namespace AutoModPlugins.GUI;

/// <summary>Document-local shared QuestPDF images. Source bitmaps remain owned by their caller.</summary>
internal sealed class QuestPdfImageCache
{
    private readonly ReportImageCache _png;

    internal QuestPdfImageCache(ReportImageEncodingCache? encoding = null)
    {
        _png = new ReportImageCache(encoding);
    }
    private readonly Dictionary<int, PdfImage> _images = new();

    internal int EncodingCount => _png.EncodingCount;
    internal int SharedImageCount => _images.Count;

    internal PdfImage GetOrAdd(DrawingImage image)
    {
        var id = _png.GetOrAdd(image);
        if (_images.TryGetValue(id, out var shared))
            return shared;

        shared = PdfImage.FromBinaryData(_png.Media[id - 1]);
        _images.Add(id, shared);
        return shared;
    }
}
