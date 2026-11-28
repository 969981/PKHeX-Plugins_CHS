namespace PKHeX.Core.AutoMod;

/// <summary>Single final acceptance rule for regenerated results and storage writes.</summary>
public static class FinalLegalityValidator
{
    // The pre-existing Gen1 tradeback rule is retained for compatibility; do not
    // extend this exception to any other format or bypass ordinary legality checks.
    public static bool IsAccepted(PKM pokemon) =>
        new LegalityAnalysis(pokemon).Valid || pokemon is PK1 pk1 && pk1.TradebackValid();
}
