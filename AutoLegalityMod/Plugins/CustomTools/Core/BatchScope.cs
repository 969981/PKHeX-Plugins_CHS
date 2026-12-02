using System;
using PKHeX.Core;

namespace AutoModPlugins;

internal enum BatchShinyFilter { Any, Shiny, NonShiny }

internal sealed record BatchScope(int FirstBox, int LastBox, int SlotsPerBox,
    BatchShinyFilter Shiny = BatchShinyFilter.Any, int Species = 0, bool SkipEggs = false)
{
    internal bool Includes(int index, PKM pk)
    {
        if (SlotsPerBox <= 0 || index < 0)
            return false;
        int box = index / SlotsPerBox;
        return box >= FirstBox && box <= LastBox &&
            (Species == 0 || pk.Species == Species) &&
            (!SkipEggs || !pk.IsEgg) &&
            (Shiny == BatchShinyFilter.Any || pk.IsShiny == (Shiny == BatchShinyFilter.Shiny));
    }
}
