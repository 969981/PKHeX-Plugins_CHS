# Custom Tools phase 1: batch safety and candidate reuse

Baseline: 29a32ea816cec8f7acd97c75d9d78ff5bac4cd2d. Candidate branch; no performance numbers until measured.

- Batch legalization writes only changed, unprotected slots; failed repairs operate on detached clones. Strict repair accepts only Regenerated, never Easter egg fallback, and retains species/form/egg/shiny.
- OT replacement skips locked slots and exact identity matches, reports separate counters, avoids duplicate exact-version attempts, shares candidate implementation, and rejects accidental shiny-state changes.
- Historical pair detection includes Gen1/2 base pairs and Gen4–7 pairs; same known version is recognized. Original cross-generation skip remains in this phase; no tracker policy changes.
- Tests are added to ProtectedSlotImportTests (already selected by both fallback and pinned-source CI).
- Follow-ups: capture representative 30/300/960-slot timings and attempt counts; source-aware trainer selection; explicit cross-origin regeneration and preservation policies; native historical RNG dispatch; cancellable UI and per-slot failure reports; audit remaining batch actions for protected slots and native string encoding. Do not claim HOME server acceptance from local legality checks.

## Phase 2: trainer source and direct OT candidates
- Enumerate trainer samples in executable-relative trainers directory; select newest valid exact game before newest valid paired game; ignore unrelated/transfer-format samples and report actual source or explicit fallback.
- Use save context for ambiguous PKM decoding; avoid loading oversized samples; no persistent cache yet (one lookup per operation).
- Remove unconditional cross-generation skip only for the preservation-only direct path: retain source game, tracker, PID and EC, use Core handler updates and final local legality. No historical RNG regeneration yet.
- Native path first tries unchanged PID, then existing shiny correction only if necessary. Native string setters replace hand-written UTF-16 for non-PK3 formats.
- Add tests for trainer sample priority, fallback and historical string encoding. Cross-generation positive/negative real samples and performance timings remain required.

## Phase 3: local move repair before regeneration
- On detached non-egg candidates with a parsed encounter, only enter the move repair stage when Core reports invalid move/relearn slots. Relearn suggestion is tried first, then recommended current moves if still invalid. Every accepted candidate passes full legality; rejected move edits never affect the regeneration input.
- Repair templates keep original level instead of applying ForceLevel100for50.
- Recommended moves now skip unchanged candidates before final analysis; both recommended and relearn batch actions write individual unprotected changed slots only. Relearn action now validates the final result and counts only actual changes.
- Regression: zero generation budget move repair must retain PID, EC, OT and level, leaving the input unchanged; locked slots remain untouched by both move actions.
- This phase does not implement deep historical RNG identity regeneration, or claim measured speedup; add dedicated benchmark and broader real samples next.

## Phase 4: shared ribbon profile
- Route all-ribbon and completionist actions through one changed-slot writer with overwrite protection; skip unchanged results, preserve source on failed final validation.
- Reuse RibbonApplicator.SetAllValidRibbons(LegalityAnalysis) rather than re-parsing the same entity. Skip invalid encounter matches and avoid ShowdownSet creation on unsupported mark formats, eggs and Shedinja.
- Compute prerequisite baseline legality once; skip unsupported contest/super-training formats and avoid analysis of unchanged prerequisite states. Re-check every changed stage when the baseline is legal and retain final full validation.
- Tests cover locked slots and source immutability/legality on failure. Performance figures require dedicated measurements. Existing random-mark and ribbon completeness semantics still need broader real-save verification.
- Historical RNG integration: APILegality already exposes trainerOverride/rejectFixedTrainer in GetLegalFromTemplate and specialized classic/Gen4 solvers, but this branch does not connect those to OT replacement yet. Native vs transferred source identity and budget behavior require a dedicated test matrix.
