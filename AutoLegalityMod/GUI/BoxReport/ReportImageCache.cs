using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.CompilerServices;

namespace AutoModPlugins.GUI;

/// <summary>Per-export PNG store with stable IDs and optional bounded resident payload bytes.</summary>
internal sealed class ReportImageEncodingCache : IDisposable
{
    private readonly ConditionalWeakTable<Image, MediaId> _byReference = new();
    private sealed record MediaId(int Value);
    private readonly Dictionary<ReportImageHash, int> _byContent = [];
    private readonly List<MediaRecord> _records = [];
    private readonly ReportPngEncoder _encoder = new();
    private readonly long _budget;
    private FileStream? _spool;
    private bool _disposed;

    private readonly record struct MediaRecord(byte[]? Bytes, long Offset, int Length);

    internal ReportImageEncodingCache(long budget = long.MaxValue)
    {
        if (budget < 0) throw new ArgumentOutOfRangeException(nameof(budget));
        _budget = budget;
        Media = new ReportMediaView(() => _records.Count, ReadMedia);
    }

    internal IReadOnlyList<byte[]> Media { get; }
    internal int EncodingCount { get; private set; }
    internal long ResidentPayloadBytes { get; private set; }
    internal long SpilledPayloadBytes { get; private set; }
    internal string? SpillPath { get; private set; }

    internal int GetOrAdd(Image image)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_byReference.TryGetValue(image, out var reference))
            return reference.Value;

        var encoded = _encoder.Encode(image, out var hash);
        EncodingCount++;
        if (!_byContent.TryGetValue(hash, out int id))
        {
            if (encoded.Length <= _budget - ResidentPayloadBytes)
            {
                _records.Add(new MediaRecord(encoded.ToArray(), 0, encoded.Length));
                ResidentPayloadBytes += encoded.Length;
            }
            else
            {
                var spool = GetSpool();
                long offset = spool.Length;
                spool.Position = offset;
                try { spool.Write(encoded); }
                catch
                {
                    try { spool.SetLength(offset); }
                    catch (IOException) { }
                    throw;
                }
                _records.Add(new MediaRecord(null, offset, encoded.Length));
                SpilledPayloadBytes += encoded.Length;
            }

            id = _records.Count;
            _byContent.Add(hash, id);
        }
        _byReference.Add(image, new MediaId(id));
        return id;
    }

    // A reconstructed image may be rendered from original PNG bytes without
    // re-encoding it. Callers must establish pixel equivalence before aliasing.
    internal void RegisterReplayImage(Image image, int mediaId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (mediaId <= 0 || mediaId > _records.Count)
            throw new ArgumentOutOfRangeException(nameof(mediaId));
        if (_byReference.TryGetValue(image, out var existing))
        {
            if (existing.Value != mediaId) throw new InvalidOperationException("Conflicting media alias.");
            return;
        }
        _byReference.Add(image, new MediaId(mediaId));
    }

    private FileStream GetSpool()
    {
        if (_spool is not null) return _spool;
        var path = Path.Combine(Path.GetTempPath(), $"box-report-media-{Guid.NewGuid():N}.tmp");
        _spool = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite,
            FileShare.None, 4096, FileOptions.DeleteOnClose);
        SpillPath = path;
        return _spool;
    }

    internal byte[] ReadMedia(int index)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var record = _records[index];
        if (record.Bytes is not null) return record.Bytes;
        var bytes = new byte[record.Length];
        _spool!.Position = record.Offset;
        _spool.ReadExactly(bytes);
        return bytes;
    }

    internal void CopyMediaTo(int index, Stream destination)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var record = _records[index];
        if (record.Bytes is not null)
        {
            destination.Write(record.Bytes);
            return;
        }

        _spool!.Position = record.Offset;
        Span<byte> buffer = stackalloc byte[8192];
        int remaining = record.Length;
        while (remaining > 0)
        {
            int size = Math.Min(remaining, buffer.Length);
            _spool.ReadExactly(buffer[..size]);
            destination.Write(buffer[..size]);
            remaining -= size;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _spool?.Dispose(); }
        finally
        {
            _spool = null;
            _records.Clear();
            _byReference.Clear();
            _byContent.Clear();
            ResidentPayloadBytes = 0;
            SpilledPayloadBytes = 0;
        }
    }
}

// Indexed views do not retain spilled byte arrays. Indexing reads one payload at a time.
internal sealed class ReportMediaView(Func<int> count, Func<int, byte[]> read) : IReadOnlyList<byte[]>
{
    public int Count => count();
    public byte[] this[int index] => read(index);
    public IEnumerator<byte[]> GetEnumerator()
    {
        for (int i = 0; i < Count; i++) yield return this[i];
    }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Document-local media IDs backed by an optionally shared PNG store.</summary>
internal sealed class ReportImageCache : IDisposable
{
    private readonly ReportImageEncodingCache _encoding;
    private readonly bool _ownsEncoding;
    private readonly Dictionary<int, int> _localIds = [];
    private readonly List<int> _mediaIds = [];

    internal ReportImageCache(ReportImageEncodingCache? encoding = null, long budget = long.MaxValue)
    {
        _ownsEncoding = encoding is null;
        _encoding = encoding ?? new ReportImageEncodingCache(budget);
        Media = new ReportMediaView(() => _mediaIds.Count, index => _encoding.ReadMedia(_mediaIds[index] - 1));
    }

    internal IReadOnlyList<byte[]> Media { get; }
    internal int EncodingCount => _encoding.EncodingCount;

    internal int GetOrAdd(Image image)
    {
        int sharedId = _encoding.GetOrAdd(image);
        if (_localIds.TryGetValue(sharedId, out int localId))
            return localId;

        _mediaIds.Add(sharedId);
        localId = _mediaIds.Count;
        _localIds.Add(sharedId, localId);
        return localId;
    }

    internal void CopyMediaTo(int index, Stream destination) =>
        _encoding.CopyMediaTo(_mediaIds[index] - 1, destination);

    public void Dispose()
    {
        if (_ownsEncoding) _encoding.Dispose();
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
