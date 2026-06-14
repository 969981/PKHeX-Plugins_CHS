namespace PKHeX.Core.AutoMod;

public enum CorrelationConstrainedIVStrategy
{
    StrictRequestedIVs = 0,
    PreferHighestLegalIVs = 1,
    PreferHighestLegalIVsPreserveCompetitiveZeroes = 2,
}
