namespace PKHeX.Core.AutoMod;

/// <summary>Final acceptance rule; the original Gen1 tradeback repair remains in the generator.</summary>
public static class FinalLegalityValidator
{
    public static bool IsAccepted(PKM pokemon) => new LegalityAnalysis(pokemon).Valid;
}
