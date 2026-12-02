namespace PKHeX.Core.AutoMod;

/// <summary>Invocation-local policy for the full encounter regeneration fallback.</summary>
public enum RepairRegenerationPolicy
{
    /// <summary>Keep the existing repair behavior, including regeneration as a last resort.</summary>
    ExistingFallback = 0,

    /// <summary>Return the original input if existing local repair paths cannot produce a legal result.</summary>
    LocalOnly = 1,

    /// <summary>Defer regeneration when compatible local candidates exist or their search is incomplete.</summary>
    PreferIdentity = 2,
}
