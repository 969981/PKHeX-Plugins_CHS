using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PKHeX.Core;

namespace AutoModPlugins;

internal sealed record EncounterCatalogCandidate(EncounterTypeGroup Group, GameVersion QueryVersion,
    string EncounterType, string Name, ushort Species, byte Form, GameVersion Version,
    byte LevelMin, byte LevelMax, ushort Location, ushort EggLocation, bool IsEgg,
    Shiny ShinyPolicy, bool IsShiny, Ball FixedBall, bool? FixedTrainer, bool? Alpha, string? GiftTemplateId = null);
internal sealed record EncounterCatalogResult(CollectionKey Target, GameVersion QueryVersion,
    IReadOnlyList<EncounterCatalogCandidate> Candidates, bool Truncated)
{
    public int Count => Candidates.Count;
}

// Weak-match native database query. Rows are templates, not verified PKM,
// and can refer to pre-evolutions, alternate forms or fixed PID gifts.
// No candidate is promoted into the verified-sample catalog.
internal static class EncounterCatalogCore
{
    internal const int MaxCandidates = 2048;
    // Explicit offline export limit; interactive queries retain the default.
    internal const int MaxExportCandidates = 32768;
    internal static GameVersion ResolveQueryVersion(SaveFile save, GameVersion? requested = null)
    {
        ArgumentNullException.ThrowIfNull(save);
        if (requested is null)
            return save.Version.IsValidSavedVersion() ? save.Version : save.Version.GetSingleVersion();
        var version = requested.Value;
        if (!version.IsValidSavedVersion() ||
            (save.Version != version && !(save is SAV4DP && save.Version == GameVersion.DP && version is GameVersion.D or GameVersion.P)))
            throw new ArgumentException("Requested query version is incompatible with the save context.", nameof(requested));
        return version;
    }

    internal static EncounterCatalogResult Query(SaveFile save, CollectionKey target,
        CancellationToken token, int limit = MaxCandidates, GameVersion? queryVersion = null)
    {
        ArgumentNullException.ThrowIfNull(save);
        ArgumentNullException.ThrowIfNull(target);
        token.ThrowIfCancellationRequested();
        if (limit < 1 || limit > MaxExportCandidates)
            throw new ArgumentOutOfRangeException(nameof(limit));
        if (target.Species == 0 || target.Species > save.Personal.MaxSpeciesID ||
            !save.Personal.IsPresentInGame(target.Species, target.Form))
            throw new ArgumentException("Target is not present in the current game.", nameof(target));
        var version = ResolveQueryVersion(save, queryVersion);
        var rows = new List<EncounterCatalogCandidate>();
        // PriorityList is global in pinned Core. Query synchronously alongside
        // existing editor operations, restoring the previous selection even
        // on cancellation, truncation or exceptions.
        var previous = EncounterMovesetGenerator.PriorityList;
        try
        {
            foreach (var group in new[] { EncounterTypeGroup.Egg, EncounterTypeGroup.Mystery,
                EncounterTypeGroup.Static, EncounterTypeGroup.Trade, EncounterTypeGroup.Slot })
            {
                token.ThrowIfCancellationRequested();
                EncounterMovesetGenerator.PriorityList = new[] { group };
                var pk = EntityBlank.GetBlank(save);
                pk.Species = target.Species;
                pk.Form = target.Form;
                pk.Version = version;
                pk.CurrentLevel = 100;
                foreach (var enc in EncounterMovesetGenerator.GenerateEncounters(pk, save,
                    ReadOnlyMemory<ushort>.Empty, version))
                {
                    token.ThrowIfCancellationRequested();
                    if (rows.Count == limit)
                        return new(target, version, rows.AsReadOnly(), true);
                    rows.Add(new(group, version, enc.GetType().Name, enc.Name, enc.Species,
                        enc.Form, enc.Version, enc.LevelMin, enc.LevelMax, enc.Location,
                        enc.EggLocation, enc.IsEgg, enc.Shiny, enc.IsShiny, enc.FixedBall,
                        EventGiftCatalogCore.GetFixedTrainer(enc),
                        enc is IAlphaReadOnly alpha ? alpha.IsAlpha : null,
                        enc is DataMysteryGift gift ? EventGiftCatalogCore.GetTemplateId(gift) : null));
                }
            }
            return new(target, version, rows.AsReadOnly(), false);
        }
        finally
        {
            EncounterMovesetGenerator.PriorityList = previous;
        }
    }
}
