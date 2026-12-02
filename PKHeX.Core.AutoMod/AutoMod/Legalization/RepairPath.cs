namespace PKHeX.Core.AutoMod;

/// <summary>Terminal branch selected by one-click repair; invocation-local and not inferred from field changes.</summary>
public enum RepairPath
{
    Unrepaired, AlreadyLegal, NativeString, LegacyString, IndependentStats,
    MatchedGiftAbility, CorrelatedAbility, NativeAbility, CombinedLocal,
    ZaMoveGap, MoveSlots, FixedBall, HatchedMetLevel, EncounterMetadata, Regeneration, OriginVersion, MatchedGiftIV, ExplicitCandidate, GiftMetLevel, GiftMetLocation, CandidateSelectionRequired, CandidateSearchIncomplete, RepairDeadlineExceeded, GiftCombined, MatchedGiftFixedIVs
}
