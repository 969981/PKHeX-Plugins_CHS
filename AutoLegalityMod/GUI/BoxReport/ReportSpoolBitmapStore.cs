using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace AutoModPlugins.GUI;

/// <summary>
/// Experimental export-local bitmap replay. Original borrowed bitmaps are never
/// owned or rooted here. Encoded payload ownership stays with the shared media store.
/// Reconstructed images remain valid for active report entries, even after hot-cache eviction.
/// </summary>
internal sealed class ReportSpoolBitmapStore : IDisposable
{
    private readonly ReportImageEncodingCache _media;
    private readonly int _hotLimit;
    private readonly HashSet<int> _ids = [];
    private readonly Dictionary<int, WeakReference<Bitmap>> _decoded = [];
    private readonly Dictionary<int, Bitmap> _hot = [];
    private readonly Queue<int> _order = new();
    private bool _disposed;

    internal ReportSpoolBitmapStore(ReportImageEncodingCache media, int hotLimit = 256)
    {
        ArgumentNullException.ThrowIfNull(media);
        if (hotLimit < 0) throw new ArgumentOutOfRangeException(nameof(hotLimit));
        _media = media;
        _hotLimit = hotLimit;
    }

    internal int Count => _ids.Count;
    internal int HotCount => _hot.Count;
    internal int DecodeCount { get; private set; }

    internal int Add(Bitmap image)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int id = _media.GetOrAdd(image);
        _ids.Add(id);
        return id;
    }

    internal Bitmap Read(int id)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_ids.Contains(id)) throw new InvalidDataException("Unknown spool image ID.");
        if (_hot.TryGetValue(id, out var cached)) return cached;
        if (!_decoded.TryGetValue(id, out var weak) || !weak.TryGetTarget(out cached))
        {
            using var stream = new MemoryStream(_media.ReadMedia(id - 1), writable: false);
            using var source = new Bitmap(stream);
            // Clone while the source stream is open. The returned image owns
            // independent GDI+ state; Office renderers use the original PNG alias.
            cached = (Bitmap)source.Clone();
            try
            {
                _media.RegisterReplayImage(cached, id);
                _decoded[id] = new WeakReference<Bitmap>(cached);
                DecodeCount++;
            }
            catch { cached.Dispose(); throw; }
        }

        if (_hotLimit > 0)
        {
            if (_hot.Count == _hotLimit) _hot.Remove(_order.Dequeue());
            _hot.Add(id, cached);
            _order.Enqueue(id);
        }
        return cached;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        // Only reconstructed bitmaps are owned. The spool is disposed after all
        // renderers have finished; evicted, unreachable bitmaps are left to GC.
        foreach (var reference in _decoded.Values)
            if (reference.TryGetTarget(out var image)) image.Dispose();
        _decoded.Clear();
        _hot.Clear();
        _order.Clear();
        _ids.Clear();
    }
}
