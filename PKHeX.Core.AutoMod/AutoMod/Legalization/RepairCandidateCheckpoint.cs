using System.Threading;

namespace PKHeX.Core.AutoMod;

/// <summary>Invocation-local snapshot of a candidate explicitly accepted by the existing search policy.</summary>
internal sealed class RepairCandidateCheckpoint(PKM source)
{
    private readonly ushort species = source.Species;
    private readonly byte form = source.Form;
    private readonly bool shiny = source.IsShiny;
    private readonly bool egg = source.IsEgg;
    private readonly GameVersion version = source.Version;
    private PKM? best;

    // Call only at a proven generator acceptance site. Never pass a fallback template.
    internal void Capture(PKM candidate)
    {
        if (candidate.Species != species || candidate.Form != form || candidate.IsShiny != shiny ||
            candidate.IsEgg != egg || candidate.Version != version || !FinalLegalityValidator.IsAccepted(candidate))
            return;
        best = RepairEntityClone.CopyDecoded(candidate);
    }

    internal PKM? TryGet(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (best is null || !FinalLegalityValidator.IsAccepted(best))
            return null;
        var result = RepairEntityClone.CopyDecoded(best);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }
}
