using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace AutoModPlugins.GUI;

/// <summary>
/// Export-local compressed record spool. Only one entry is serialized or deserialized at a time.
/// Bitmap references remain borrowed and are indexed by identity, not encoded in each record.
/// No persistent format or cross-process compatibility is promised.
/// </summary>
internal sealed class ReportEntrySpool : IDisposable
{
    private readonly FileStream _file;
    private readonly BitmapReferenceConverter _bitmaps = new();
    private readonly JsonSerializerOptions _json = new();
    private StreamWriter? _writer;
    private bool _sealed;
    private bool _reading;
    private bool _disposed;
    internal int Count { get; private set; }
    internal int BitmapCount => _bitmaps.Count;
    internal long CompressedBytes => _sealed ? _file.Length : throw new InvalidOperationException("Spool is not sealed.");

    internal ReportEntrySpool()
    {
        _json.Converters.Add(_bitmaps);
        var path = Path.Combine(Path.GetTempPath(), $"box-report-entries-{Guid.NewGuid():N}.tmp");
        _file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite,
            FileShare.None, 64 * 1024, FileOptions.DeleteOnClose);
        try
        {
            _writer = new StreamWriter(new GZipStream(_file, CompressionLevel.Fastest, leaveOpen: true),
                new UTF8Encoding(false), 64 * 1024);
        }
        catch { _file.Dispose(); throw; }
    }

    internal void Append(PokemonReportEntry entry)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_sealed) throw new InvalidOperationException("Spool is sealed.");
        _writer!.WriteLine(JsonSerializer.Serialize(entry, _json));
        Count = checked(Count + 1);
    }

    internal void Seal()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_sealed) return;
        _writer!.Dispose();
        _writer = null;
        _sealed = true;
    }

    internal IEnumerable<PokemonReportEntry> Replay(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_sealed || _reading) throw new InvalidOperationException("Spool must be sealed and idle.");
        _reading = true;
        try
        {
            _file.Position = 0;
            using var gzip = new GZipStream(_file, CompressionMode.Decompress, leaveOpen: true);
            using var reader = new StreamReader(gzip, Encoding.UTF8, false, 64 * 1024);
            int seen = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var line = reader.ReadLine();
                if (line == null) break;
                var entry = JsonSerializer.Deserialize<PokemonReportEntry>(line, _json)
                    ?? throw new InvalidDataException("Missing report entry.");
                seen++;
                yield return entry;
            }
            if (seen != Count) throw new InvalidDataException("Report entry count mismatch.");
        }
        finally { _reading = false; }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _writer?.Dispose(); }
        finally
        {
            _file.Dispose();
            _bitmaps.Clear();
        }
    }

    private sealed class BitmapReferenceConverter : JsonConverter<Bitmap>
    {
        private readonly Dictionary<Bitmap, int> _ids = new(ReferenceEqualityComparer.Instance);
        private readonly List<Bitmap> _images = [];
        internal int Count => _images.Count;
        public override Bitmap Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            int id = reader.GetInt32();
            if ((uint)id >= (uint)_images.Count) throw new JsonException("Invalid report bitmap reference.");
            return _images[id];
        }
        public override void Write(Utf8JsonWriter writer, Bitmap value, JsonSerializerOptions options)
        {
            if (!_ids.TryGetValue(value, out int id))
            {
                id = _images.Count;
                _images.Add(value);
                _ids.Add(value, id);
            }
            writer.WriteNumberValue(id);
        }
        internal void Clear()
        {
            // Borrowed resources: never dispose the referenced bitmaps.
            _ids.Clear();
            _images.Clear();
        }
    }
}
