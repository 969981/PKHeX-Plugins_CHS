using System;
using System.Reflection;
using PKHeX.Core;

namespace AutoModPlugins;

// Gen1/2 unpack lists into an independent 32 KiB live buffer.
// Native Clone() packs lists into the source save and updates checksums.
internal static class GameBoySnapshotCore
{
    internal static bool Supports(SaveFile save) => save is SAV1 or SAV2;

    internal static Memory<byte> GetReserved(SaveFile save)
    {
        var field = save.GetType().GetField("Reserved",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
        if (!Supports(save) || field?.FieldType != typeof(Memory<byte>) ||
            field.GetValue(save) is not Memory<byte> { Length: 0x8000 } data)
            throw new NotSupportedException("Unsupported Game Boy unpacked storage layout.");
        return data;
    }

    private static LanguageID GetRegion(SaveFile save) => save switch
    {
        SAV1 { Japanese: true } or SAV2 { Japanese: true } => LanguageID.Japanese,
        SAV2 { Korean: true } => LanguageID.Korean,
        _ => LanguageID.English
    };

    internal static SaveFile Create(SaveFile active)
    {
        var live = GetReserved(active);
        var raw = active.Data.ToArray();
        var region = GetRegion(active);
        SaveFile copy = active switch
        {
            SAV1 => active.State.Exportable ? new SAV1(raw, region, active.Version) : new SAV1(region, active.Version),
            SAV2 => active.State.Exportable ? new SAV2(raw, region, active.Version) : new SAV2(region, active.Version),
            _ => throw new NotSupportedException()
        };
        if (copy.Data.Length != active.Data.Length || copy.BoxCount != active.BoxCount ||
            copy.BoxSlotCount != active.BoxSlotCount || GetRegion(copy) != region)
            throw new InvalidOperationException("Game Boy snapshot layout mismatch.");
        active.Data.CopyTo(copy.Data);
        live.Span.CopyTo(GetReserved(copy).Span);
        copy.Version = active.Version;
        copy.Language = active.Language;
        active.Metadata.ShareExtraInfo(copy.Metadata);
        copy.State.Edited = active.State.Edited;
        if (!Matches(active, copy))
            throw new InvalidOperationException("Game Boy snapshot state mismatch.");
        return copy;
    }

    internal static bool Matches(SaveFile a, SaveFile b)
        => a.GetType() == b.GetType() && a.State.Exportable == b.State.Exportable &&
            a.Version == b.Version && a.Language == b.Language && GetRegion(a) == GetRegion(b) &&
            a.BoxCount == b.BoxCount && a.BoxSlotCount == b.BoxSlotCount &&
            a.Data.SequenceEqual(b.Data) && GetReserved(a).Span.SequenceEqual(GetReserved(b).Span);

    internal static bool Restore(SaveFile active, SaveFile original)
    {
        if (!Supports(active) || active.GetType() != original.GetType() ||
            active.Data.Length != original.Data.Length || active.State.Exportable != original.State.Exportable ||
            GetRegion(active) != GetRegion(original) || active.BoxCount != original.BoxCount ||
            active.BoxSlotCount != original.BoxSlotCount)
            return false;
        var dest = GetReserved(active);
        var src = GetReserved(original);
        original.Data.CopyTo(active.Data);
        src.Span.CopyTo(dest.Span);
        active.Version = original.Version;
        active.Language = original.Language;
        return Matches(active, original);
    }
}
