using System;
using System.Reflection;
using PKHeX.Core;

namespace AutoModPlugins;

// Pinned Core Gen5 blocks decrypt lazily in place. The raw byte array alone
// cannot distinguish encrypted bytes from an open editor's plaintext.
internal static class Gen5SnapshotCore
{
    internal readonly record struct AccessState(bool Entree, bool Mystery);

    private static FieldInfo GetStateField(Type type)
    {
        var field = type.GetField("IsDecrypted", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
        if (field is null || field.FieldType != typeof(bool) || field.IsInitOnly)
            throw new NotSupportedException($"Unsupported Gen5 encryption-state layout: {type.FullName}");
        return field;
    }

    private static readonly FieldInfo EntreeState = GetStateField(typeof(EntreeForest));
    private static readonly FieldInfo MysteryState = GetStateField(typeof(MysteryBlock5));

    internal static AccessState ReadState(SAV5 save)
        => new((bool)EntreeState.GetValue(save.EntreeForest)!, (bool)MysteryState.GetValue(save.Mystery)!);

    private static void WriteState(SAV5 save, AccessState state)
    {
        // Synchronize the flags only AFTER copying the matching raw bytes.
        // Calling StartAccess/EndAccess here would transform already-copied data.
        EntreeState.SetValue(save.EntreeForest, state.Entree);
        MysteryState.SetValue(save.Mystery, state.Mystery);
    }

    internal static SAV5 Create(SAV5 active)
    {
        var state = ReadState(active);
        var raw = active.Data.ToArray();
        SAV5 snapshot = active switch
        {
            SAV5BW => active.State.Exportable ? new SAV5BW(raw) : new SAV5BW(),
            SAV5B2W2 => active.State.Exportable ? new SAV5B2W2(raw) : new SAV5B2W2(),
            _ => throw new NotSupportedException("Unsupported Gen5 save format.")
        };
        raw.AsSpan().CopyTo(snapshot.Data);
        WriteState(snapshot, state);
        active.Metadata.ShareExtraInfo(snapshot.Metadata);
        snapshot.State.Edited = active.State.Edited;
        if (!snapshot.Data.SequenceEqual(active.Data) || ReadState(snapshot) != state ||
            snapshot.State.Exportable != active.State.Exportable)
            throw new InvalidOperationException("Gen5 snapshot state mismatch.");
        return snapshot;
    }

    internal static bool Restore(SAV5 active, SAV5 snapshot)
    {
        if (active.GetType() != snapshot.GetType() || active.Data.Length != snapshot.Data.Length ||
            active.State.Exportable != snapshot.State.Exportable)
            return false;
        var expected = ReadState(snapshot);
        // Validate both runtime fields before any live mutation.
        _ = ReadState(active);
        snapshot.Data.CopyTo(active.Data);
        WriteState(active, expected);
        return active.Data.SequenceEqual(snapshot.Data) && ReadState(active) == expected;
    }
}
