using System;
using System.Buffers;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace AutoModPlugins.GUI;

internal enum ReportSpoolCompression { Gzip, Brotli, None }

/// <summary>
/// Export-local compressed record spool. Only one entry is serialized or deserialized at a time.
/// Default bitmap references remain borrowed; experimental replay stores shared media IDs.
/// No persistent format or cross-process compatibility is promised.
/// </summary>
internal sealed class ReportEntrySpool : IDisposable
{
    private readonly FileStream _file;
    private readonly BitmapReferenceConverter _bitmaps;
    private readonly JsonSerializerOptions _json = new();
    private StreamWriter? _writer;
    private BinaryWriter? _binary;
    private ArrayBufferWriter<byte>? _buffer;
    private Utf8JsonWriter? _utf8;
    private readonly bool _legacyText;
    private readonly ReportSpoolCompression _compression;
    private Stream? _compressionWriter;
    private int _maxRecordBytes;
    private bool _sealed;
    private bool _reading;
    private bool _disposed;
    internal int Count { get; private set; }
    internal int BitmapCount => _bitmaps.Count;
    internal long CompressedBytes => _sealed ? _file.Length : throw new InvalidOperationException("Spool is not sealed.");

    internal ReportEntrySpool(bool legacyText = false, ReportSpoolCompression compression = ReportSpoolCompression.Gzip,
        ReportImageEncodingCache? replayMedia = null, int replayHotLimit = 256)
    {
        _legacyText = legacyText;
        _compression = compression;
        _bitmaps = new BitmapReferenceConverter(replayMedia == null ? null : new ReportSpoolBitmapStore(replayMedia, replayHotLimit));
        _json.Converters.Add(_bitmaps);
        var path = Path.Combine(Path.GetTempPath(), $"box-report-entries-{Guid.NewGuid():N}.tmp");
        _file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite,
            FileShare.None, 64 * 1024, FileOptions.DeleteOnClose);
        try
        {
            _compressionWriter = compression switch
            {
                ReportSpoolCompression.Gzip => new GZipStream(_file, CompressionLevel.Fastest, leaveOpen: true),
                ReportSpoolCompression.Brotli => new BrotliStream(_file, CompressionLevel.Fastest, leaveOpen: true),
                ReportSpoolCompression.None => null,
                _ => throw new ArgumentOutOfRangeException(nameof(compression)),
            };
            Stream payload = _compressionWriter ?? _file;
            if (_legacyText)
                _writer = new StreamWriter(payload, new UTF8Encoding(false), 64 * 1024, leaveOpen: true);
            else
            {
                _buffer = new ArrayBufferWriter<byte>(4096);
                _utf8 = new Utf8JsonWriter(_buffer);
                _binary = new BinaryWriter(payload, Encoding.UTF8, leaveOpen: true);
            }
        }
        catch
        {
            try { _compressionWriter?.Dispose(); }
            finally { _file.Dispose(); }
            throw;
        }
    }

    internal void Append(PokemonReportEntry entry)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_sealed) throw new InvalidOperationException("Spool is sealed.");
        if (_legacyText)
            _writer!.WriteLine(JsonSerializer.Serialize(entry, _json));
        else
        {
            // Reuse a single UTF-8 buffer; avoid allocating a UTF-16 string per record.
            var buffer = _buffer!;
            var writer = _utf8!;
            buffer.Clear();
            writer.Reset(buffer);
            JsonSerializer.Serialize(writer, entry, _json);
            writer.Flush();
            int length = buffer.WrittenCount;
            _maxRecordBytes = Math.Max(_maxRecordBytes, length);
            _binary!.Write(length);
            _binary.Write(buffer.WrittenSpan);
        }
        Count = checked(Count + 1);
    }

    internal void Seal()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_sealed) return;
        CloseWriter();
        _file.Flush();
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
            using Stream? decompressor = _compression switch
            {
                ReportSpoolCompression.Gzip => new GZipStream(_file, CompressionMode.Decompress, leaveOpen: true),
                ReportSpoolCompression.Brotli => new BrotliStream(_file, CompressionMode.Decompress, leaveOpen: true),
                ReportSpoolCompression.None => null,
                _ => throw new InvalidOperationException("Unknown report spool codec."),
            };
            Stream payload = decompressor ?? _file;
            if (_legacyText)
            {
                using var reader = new StreamReader(payload, Encoding.UTF8, false, 64 * 1024, leaveOpen: true);
                for (int seen = 0; seen < Count; seen++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var line = reader.ReadLine() ?? throw new InvalidDataException("Missing report entry.");
                    yield return JsonSerializer.Deserialize<PokemonReportEntry>(line, _json)
                        ?? throw new InvalidDataException("Missing report entry.");
                }
                if (reader.ReadLine() != null) throw new InvalidDataException("Report entry count mismatch.");
            }
            else
            {
                using var reader = new BinaryReader(payload, Encoding.UTF8, leaveOpen: true);
                byte[] buffer = ArrayPool<byte>.Shared.Rent(Math.Max(1, _maxRecordBytes));
                try
                {
                    for (int seen = 0; seen < Count; seen++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        int length = reader.ReadInt32();
                        if (length <= 0 || length > _maxRecordBytes)
                            throw new InvalidDataException("Invalid report entry length.");
                        payload.ReadExactly(buffer, 0, length);
                        yield return DeserializeRecord(buffer, length);
                    }
                    if (payload.ReadByte() != -1) throw new InvalidDataException("Report entry count mismatch.");
                }
                finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
            }
        }
        finally { _reading = false; }
    }

    private PokemonReportEntry DeserializeRecord(byte[] buffer, int length) =>
        JsonSerializer.Deserialize<PokemonReportEntry>(buffer.AsSpan(0, length), _json)
            ?? throw new InvalidDataException("Missing report entry.");

    private void CloseWriter()
    {
        try { _writer?.Dispose(); }
        finally
        {
            _writer = null;
            try { _utf8?.Dispose(); }
            finally
            {
                _utf8 = null;
                _buffer?.Clear();
                _buffer = null;
                try { _binary?.Dispose(); }
                finally
                {
                    _binary = null;
                    try { _compressionWriter?.Dispose(); }
                    finally { _compressionWriter = null; }
                }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { CloseWriter(); }
        finally
        {
            _file.Dispose();
            _bitmaps.Clear();
        }
    }

    private sealed class BitmapReferenceConverter(ReportSpoolBitmapStore? replay) : JsonConverter<Bitmap>
    {
        private readonly Dictionary<Bitmap, int> _ids = new(ReferenceEqualityComparer.Instance);
        private readonly List<Bitmap> _images = [];
        internal int Count => replay?.Count ?? _images.Count;
        public override Bitmap Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            int id = reader.GetInt32();
            if (replay != null) return replay.Read(id);
            if ((uint)id >= (uint)_images.Count) throw new JsonException("Invalid report bitmap reference.");
            return _images[id];
        }
        public override void Write(Utf8JsonWriter writer, Bitmap value, JsonSerializerOptions options)
        {
            if (replay != null)
            {
                writer.WriteNumberValue(replay.Add(value));
                return;
            }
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
            replay?.Dispose();
            _ids.Clear();
            _images.Clear();
        }
    }
}
