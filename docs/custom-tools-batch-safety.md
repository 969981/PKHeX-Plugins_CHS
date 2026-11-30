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
