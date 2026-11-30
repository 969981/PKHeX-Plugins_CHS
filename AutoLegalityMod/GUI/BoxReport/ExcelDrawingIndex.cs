using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace AutoModPlugins.GUI;

/// <summary>
/// Sequential, sheet-local drawing anchors. Each record is two little-endian Int32 values.
/// Retains only distinct media relationships in memory, in first-use order.
/// A single delete-on-close scratch file is reused across worksheets and created lazily.
/// </summary>
internal sealed class ExcelDrawingIndex : IDisposable
{
    private readonly Dictionary<int, int>? _memory;
    private readonly HashSet<int> _mediaSet = [];
    private readonly List<int> _mediaIds = [];
    private FileStream? _file;
    private BinaryWriter? _writer;
    private int _lastRow = -1;
    private bool _disposed;
    private bool _reading;

    internal ExcelDrawingIndex(bool memory = false)
    {
        if (memory) _memory = [];
    }

    internal int Count { get; private set; }
    internal IReadOnlyList<int> MediaIds => _mediaIds;
    internal long LogicalSpoolBytes => _memory == null ? 8L * Count : 0;

    internal void Append(int row, int media)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_reading || row <= _lastRow || media <= 0)
            throw new InvalidOperationException("Drawing records must have increasing nonnegative row indexes and positive media IDs.");
        if (_memory != null)
            _memory.Add(row, media);
        else
        {
            if (_file == null)
            {
                string path = Path.Combine(Path.GetTempPath(), $"box-report-drawing-{Guid.NewGuid():N}.tmp");
                _file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite,
                    FileShare.None, 64 * 1024, FileOptions.DeleteOnClose);
                _writer = new BinaryWriter(_file, System.Text.Encoding.UTF8, leaveOpen: true);
            }
            _writer!.Write(row);
            _writer.Write(media);
        }
        if (_mediaSet.Add(media)) _mediaIds.Add(media);
        _lastRow = row;
        Count = checked(Count + 1);
    }

    internal IEnumerable<KeyValuePair<int, int>> Read(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_reading) throw new InvalidOperationException("Concurrent drawing index replay is not supported.");
        _reading = true;
        try
        {
            if (_memory != null)
            {
                foreach (var entry in _memory)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    yield return entry;
                }
            }
            else if (_file != null)
            {
                _writer!.Flush();
                if (_file.Length != LogicalSpoolBytes)
                    throw new InvalidDataException("Drawing index length mismatch.");
                _file.Position = 0;
                using var reader = new BinaryReader(_file, System.Text.Encoding.UTF8, leaveOpen: true);
                for (int i = 0; i < Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    yield return new KeyValuePair<int, int>(reader.ReadInt32(), reader.ReadInt32());
                }
            }
        }
        finally
        {
            if (_file != null) _file.Position = _file.Length;
            _reading = false;
        }
    }

    internal void Clear()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_reading) throw new InvalidOperationException("Drawing index is being replayed.");
        _writer?.Flush();
        if (_file != null)
        {
            _file.SetLength(0);
            _file.Position = 0;
        }
        _memory?.Clear();
        _mediaSet.Clear();
        _mediaIds.Clear();
        _lastRow = -1;
        Count = 0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _writer?.Dispose(); }
        finally
        {
            _file?.Dispose();
            _memory?.Clear();
            _mediaSet.Clear();
            _mediaIds.Clear();
        }
    }
}
