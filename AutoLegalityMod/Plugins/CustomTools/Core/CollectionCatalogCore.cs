using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

internal enum CollectionCatalogMode { NonShiny, ShinyPolicyEligible, ShinyWithLockedNonShinyFallback, AllShinyStructuralAudit }
internal sealed record CollectionCatalog(string Game,
    IReadOnlyList<ModLogic.LivingDexStructuralTarget> StructuralTargets,
    CollectionTarget ProjectedTarget, int DecorationVariantsCollapsed, int ShinyPolicyLockedCount);

// Structural targets are not encounter proof. Preserve audited decoration identity;
// alpha is unconstrained until encounter-backed alpha catalog validation exists.
internal static class CollectionCatalogCore
{
    internal static CollectionCatalog Build(SaveFile save, CollectionCatalogMode mode, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(save);
        if (!Enum.IsDefined(mode))
            throw new ArgumentOutOfRangeException(nameof(mode));
        var structural = ModLogic.GetLivingDexStructuralTargets(save, token);
        var keys = new List<CollectionKey>();
        foreach (var row in structural)
        {
            token.ThrowIfCancellationRequested();
            if (mode == CollectionCatalogMode.ShinyPolicyEligible && row.ShinyPolicyLocked)
                continue;
            bool shiny = mode == CollectionCatalogMode.AllShinyStructuralAudit ||
                (mode != CollectionCatalogMode.NonShiny && !row.ShinyPolicyLocked);
            keys.Add(new(row.Species, row.Form, shiny,
                row.Species == (ushort)Species.Alcremie ? row.FormArgument : null));
        }
        int collapsed = keys.Count - keys.Distinct().Count();
        var target = CollectionTargetCore.Normalize(new(2, $"{save.Version} {mode}",
            "PKHeX personal tables + Living Dex structural/shiny policy; Alcremie decorations distinguished; alpha unrestricted; encounter availability not verified.",
            keys));
        return new(save.Version.ToString(), structural, target, collapsed,
            structural.Count(z => z.ShinyPolicyLocked));
    }
}
