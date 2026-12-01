# Native ability metadata repair V1

A detached local repair precedes move correction and encounter regeneration. It restores the ability ID from the existing slot via Core RefreshAbility, preserving the slot, PID, encryption constant, and all unrelated data. The whole candidate must pass fresh legality analysis. Only ordinary native Gen6+ entities with an existing matched encounter are attempted; eggs, fateful encounters, transferred contexts, Let's Go, PLA, ZA, and unknown slots are excluded. Legacy PID-correlated ability repair remains a separate task. A valid source is unchanged. No claim of capture history or HOME transfer eligibility.

The SV zero-budget regression corrupts the ability ID of a valid generated fixture, then invokes the production repair entry point and checks source bytes and identity. Both Core variants are included in the existing characterization workflow. Results pending CI.
