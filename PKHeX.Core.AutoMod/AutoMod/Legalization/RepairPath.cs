namespace PKHeX.Core.AutoMod;

/// <summary>Terminal branch selected by one-click repair; invocation-local and not inferred from field changes.</summary>
internal enum RepairPath
{
    Unrepaired, AlreadyLegal, NativeString, LegacyString, IndependentStats,
    MatchedGiftAbility, CorrelatedAbility, NativeAbility, CombinedLocal,
    ZaMoveGap, MoveSlots, FixedBall, HatchedMetLevel, EncounterMetadata, Regeneration, OriginVersion, MatchedGiftIV
}
