using System;
using System.Linq;
using PKHeX.Core;

namespace AutoModTests;

/// <summary>Independent native controls; do not use the repair generator to select its own test encounters.</summary>
internal static class NativeRepairFixture
{
    internal static PKM Create(SaveFile sav)
    {
        RecentTrainerCache.SetRecentTrainer(sav);
        var template = EntityBlank.GetBlank(sav);
        template.Version = sav.Version;
        template.Species = (ushort)Species.Pikachu;
        template.Form = 0;
        template.SetGender(template.GetSaneGender());
        foreach (var encounter in EncounterMovesetGenerator.GenerateEncounters(template, sav,
                     ReadOnlyMemory<ushort>.Empty, GameVersion.SL).Take(128))
        {
            if (encounter.IsEgg || encounter.Species != template.Species || encounter.Form != 0) continue;
            var pk = encounter.ConvertToPKM(sav, EncounterCriteria.Unrestricted with { Shiny = Shiny.Never });
            if (pk is not PK9 || pk.Version != GameVersion.SL || pk.WasEgg || pk.FatefulEncounter) continue;
            pk.RefreshChecksum();
            if (new LegalityAnalysis(pk).Valid) return pk;
        }
        throw new InvalidOperationException("No valid native Scarlet non-egg Pikachu fixture.");
    }
}
