# LEG-V2-034E / 017A — cross-generation rollback and cooperative cancellation

Six native fixtures (E/Pt/X/BD/SL/ZA) cover version, hatch met location and ball, with two boxes in the same save, a post-write injected second-box failure, byte-exact compensation, and fresh retry. These are per-game transactions, not cross-save atomic writes. Expected coverage is Gen3/4/6/8/9/9a. New CI pending.

Cancellation audit: APILegality already has an AsyncLocal search budget and token-aware template generation, but Legalizer.TryRegenerateForRepair previously forwarded CancellationToken.None. New public single-entity overload takes CancellationToken, checks before stages and before returning, forwards it into regeneration, and checks each supported ambiguity enumeration candidate. Existing overloads retain default noncancelled behavior. Cancellation throws OperationCanceledException; no save write is performed by the single-entity API. Precancelled and live-token local tests added.

Not hard interruption: individual Core LegalityAnalysis and local repair calls can still finish before the next check; no thread abort or detached background timeout is claimed. Batch orchestration, UI cancellation, parent budget propagation, and inner loops remain separate tasks.
