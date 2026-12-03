using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using PKHeX.Core;

namespace AutoModPlugins;

internal sealed record EventGiftRow(string TemplateId, string PayloadSha256, string TemplateType,
    byte Generation, EntityContext Context, GameVersion Version, int CardId, string CardTitle,
    ushort Species, byte Form, Shiny ShinyPolicy, bool IsShiny, bool IsEgg,
    byte Level, ushort Location, ushort EggLocation, Ball FixedBall, bool? FixedTrainer,
    string TemplateOT, ushort TemplateTID16, ushort TemplateSID16, bool Embedded, bool External);
internal sealed record EventGiftCatalog(int SchemaVersion, IReadOnlyList<EventGiftRow> Rows)
{
    public int Count => Rows.Count;
    public int FixedTrainerCount => Rows.Count(z => z.FixedTrainer == true);
}

// Content identity is exact type + raw card bytes, not card number or title.
// Identical embedded/external cards are merged with both source flags;
// distinct language/region/payload variants remain separate.
internal static class EventGiftCatalogCore
{
    internal static string GetTemplateId(DataMysteryGift gift) =>
        gift.GetType().Name + ":" + Convert.ToHexString(SHA256.HashData(gift.Data));

    internal static EventGiftCatalog Build(bool includeExternal, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var rows = new Dictionary<string, EventGiftRow>(StringComparer.Ordinal);
        IReadOnlyList<DataMysteryGift>[] embedded = [
            EncounterEvent.MGDB_G4, EncounterEvent.MGDB_G5, EncounterEvent.MGDB_G6,
            EncounterEvent.MGDB_G7, EncounterEvent.MGDB_G7GG, EncounterEvent.MGDB_G8,
            EncounterEvent.MGDB_G8A, EncounterEvent.MGDB_G8B, EncounterEvent.MGDB_G9, EncounterEvent.MGDB_G9A
        ];
        foreach (var group in embedded)
            Add(group, true);
        if (includeExternal)
        {
            IReadOnlyList<DataMysteryGift>[] external = [
                EncounterEvent.EGDB_G4, EncounterEvent.EGDB_G5, EncounterEvent.EGDB_G6,
                EncounterEvent.EGDB_G7, EncounterEvent.EGDB_G7GG, EncounterEvent.EGDB_G8,
                EncounterEvent.EGDB_G8A, EncounterEvent.EGDB_G8B, EncounterEvent.EGDB_G9, EncounterEvent.EGDB_G9A
            ];
            foreach (var group in external)
                Add(group, false);
        }
        return new(1, Array.AsReadOnly(rows.Values.OrderBy(z => z.Generation).ThenBy(z => z.Species)
            .ThenBy(z => z.TemplateId, StringComparer.Ordinal).ToArray()));

        void Add(IEnumerable<DataMysteryGift> gifts, bool isEmbedded)
        {
            foreach (var gift in gifts)
            {
                token.ThrowIfCancellationRequested();
                if (gift is not { IsItem: false, IsEntity: true, Species: not 0 })
                    continue;
                string id = GetTemplateId(gift);
                if (rows.TryGetValue(id, out var previous))
                {
                    rows[id] = previous with { Embedded = previous.Embedded || isEmbedded,
                        External = previous.External || !isEmbedded };
                    continue;
                }
                rows.Add(id, new(id, id[(id.IndexOf(':') + 1)..], gift.GetType().Name,
                    gift.Generation, gift.Context, gift.Version, gift.CardID, gift.CardTitle,
                    gift.Species, gift.Form, gift.Shiny, gift.IsShiny, gift.IsEgg,
                    gift.Level, gift.Location, gift.EggLocation, gift.FixedBall,
                    gift is IFixedTrainer trainer ? trainer.IsFixedTrainer : null,
                    gift.OriginalTrainerName, gift.TID16, gift.SID16, isEmbedded, !isEmbedded));
            }
        }
    }
}
