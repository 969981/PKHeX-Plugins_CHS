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

## Phase 5: bounded native historical identity solver
- Add a shared strict native PK3/PK4 identity repair entry using existing Gen4 static Method 1 exact IV reversal and bounded classic shiny egg search.
- Only native, non-fateful, originally legal, non-fixed-trainer sources qualify; preserve origin version and exact IVs, nature, shiny, gender, ability. Copy only solved PID into the detached identity candidate and require the same original encounter and final local legality.
- Call from OT replacement when the direct path fails; do not fall through to generic PID adjustment for native PK3/PK4. No alternate encounter, IV relaxation, transferred RNG edits or fixed-event identity changes.
- Test exact native Gen4 source and changed identity, six-state bound, immutable source and zero-budget behavior. Broader successful fallback cases with different trainer XOR, Gen3 egg success-rate, Gen3 wild/static coverage and timing matrix still pending.

## Phase 6: Gen3 ordinary correlation reversal and XOR audit
- Native PK3 ordinary static and wild encounters now enter an exact Method 1/2/4 correlation search with adjacent/skip IV reversals. Preserve the existing method and exact source encounter, reject Unown/roamers/egg/fateful/fixed identity and all unsupported methods; final Core validation remains authoritative. Wild lead/slot compatibility is checked by Core, not bypassed.
- Add 128 different-target-identity cases on two original static encounter definitions (Rayquaza and Mewtwo), printing accepted/rejected, XOR counts, search-state maxima and elapsed time. These are generated native fixtures, not user real-save samples. No measured results until CI returns.
- Wild Method 2/4 fixtures, shiny different-XOR coverage, Gen4 different-XOR oracle and Method 3/Unown remain open.

## Phase 7: deterministic end-to-end identity XOR audit
- Add six reproducible static fixture rows (Emerald Rayquaza, FireRed Mewtwo, HeartGold Mewtwo; shiny/nonshiny) from seed 0x12345678. Test 16 bucket-neighbor XORs plus 64 dispersed XORs, deduplicated.
- Exercise the real CustomTools.TryReplaceOT entry rather than just the standalone RNG helper. Distinguish unchanged PID/direct identity, changed PID/solver, and rejection; verify identity, exact IVs, gender, ability, nature, shiny, moves, same original encounter, source immutability.
- Use xUnit test output and a separate detailed logger on both Core jobs, so success counts and elapsed time are inspectable. These are synthetic native fixtures; not real user save or all wild methods.
- Previous 91b3fac dual-Core regression passed; fallback log shows 106 base, 100 encounter, 11 USUM tests, but no internal CT-006 counts.

## Phase 8: original wild fixture audit and Method 3/Unown
- 62ff8a5 deterministic matrix: both Core jobs passed with identical 240/480 accepted; nonshiny 216/240, shiny 24/240; all accepted retained original PID and zero extra solved. The sampled XOR buckets are intentionally stratified, not population estimates.
- Source Core timings per 80 cases: Emerald nonshiny 33.892 ms / shiny 3.476 ms; FireRed 6.723 / 3.375 ms; HeartGold 11.034 / 4.738 ms. Earlier separate 128 nonshiny exact solver tests passed.
- Extend exact native Gen3 reversal to Method 3 (skip between PID halves) and the four reversed-half Unown methods. Validate final form, source method and encounter. No IV relaxation.
- Add four unchanged upstream native PK3 legality fixtures (Houndoom and Quagsire Method 2, Masquerain Method 4, Spinda Method 3), from pinned PKHeX bfe89c74 Tests/PKHeX.Core.Tests/Legality/Legal/Generation 3. Independent LCRNG frame inspection identified the methods; dedicated Core fixture checks pending.
- Unown runtime form coverage and optional best-IV search remain pending; exact-IV behavior stays default.

## Phase 9: merge develop and diagnose native Method 4 mismatch
- 7d1bb87 both Core jobs failed only the Masquerain Method 4 fixture in the identity audit; Houndoom, Quagsire and Spinda each passed 8/8. Do not claim Method 4 acceptance.
- Merge develop 20d51f9f (8d66889) without dropping its new Gen4 grass Method J/K solvers or CI coverage.
- Independent arithmetic on the original Masquerain PK3 yielded IV32=1B54ED80, PID=324DA947 and four Method 4 PID candidates; the original PID is one of them.
- Use the same species-gender ratio API as native G3PKM.Gender. Introduce an independent exhaustive two-half IV reversal oracle in the fixture tests, comparing strict legal candidate sets (same encounter, PID method, exact IVs, attributes) rather than assuming every target identity must succeed. Emit direct legality, encounter equality, oracle candidate count and native gender diagnostics per case. An implementation miss when the oracle has a solution must still fail CI.
- Connect the existing develop Gen4 grass exact solver as a strict PK4 wild candidate path; no automatic IV changes. Dedicated end-to-end grass and relaxed-IV tests still outstanding.

## Phase 10: explicit closest-IV candidate research
- Add a separate, non-default native shiny Method 1 static solver (Gen3/4), not yet exposed in the bulk UI. Enumerate the full 19-bit target shiny PID domain and reverse matching RNG states. Keep zero IVs, nature, gender, ability, same original encounter, same identity, and original metadata; only PID and IVs change, with native party stat refresh.
- Score candidates by minimum sum of absolute differences from all six original IVs, then maximum sum of resulting IVs. Only accept candidates passing Core legality and same encounter/method. Return null on budget expiry; never advertise partial search as optimal.
- Test three deterministic shiny static sources whose exact identity repair rejects, verify target ID, encounter, attribute preservation and zero-budget rejection; log before/after IVs, distance, searched state count and time. A separate mathematical optimality oracle and UI opt-in still pending.
- Keep strict mode as the sole menu behavior until this candidate and pending Method 4 oracle are verified.

## Phase 11: explicit UI opt-in for closest IV
- 8b9d6b0 dual Core validation passed. Fallback closest-IV tests found all three legal results, exact path rejected all three. Shared seed produced 10,12,22,0,7,29 -> 13,14,19,0,5,30 (HP/Atk/Def/Spe/SpA/SpD), distance 11, 524288 PID keys and 10475 correlated states. Fallback durations FR 25.913 ms, HG 17.258 ms, E 18.259 ms.
- Native Gen3/4 saves now offer a separate Yes/No/Cancel prompt with No as default. Only Yes permits the closest-IV fallback after the exact solver fails; other saves and existing callers stay strict. Batch report counts actual IV adjustments separately.
- Extend three fixture tests through real TryReplaceOT and save slot write/readback, proving default rejection, explicit opt-in success and adjustment counts. No UI automation performed; native WinForms manual interaction and independent optimality oracle remain pending.

## Phase 12: one-XOR immutable closest-IV frame index
- Enumerate 524288 shiny PID keys only on a cold exact-XOR lookup. Cache raw PID/IV frame pairs partitioned into 50 nature/parity buckets. Subsequent requests scan only the relevant bucket and still apply species gender, zero IV, distance, encounter and complete legality checks. No PKM, identity record or legality result is cached.
- Preserve original candidate order within each bucket and scoring tie behavior. Publish only a completely built index after checking the cooperative deadline; retain at most one index in the static cache. Concurrent builds can transiently hold extra arrays, so this is a retention bound, not a strict process memory bound.
- pidKeys now measures actual newly enumerated keys (0 on hit); correlatedStates counts inspected gender-compatible frames. Tests compare cold/warm and rebuild bytes, assert changed XOR misses and report timing. A cold full-index build can cost more than the previous one-nature scan; measure both before claiming a speedup.
- Full independent closest-IV optimality oracle, large box workload benchmark and actual WinForms interaction remain open.

## Phase 13: bulk throughput matrix
- e36ab29 fallback tests measured cold/warm queries: FR 21.596/0.850 ms, HG 6.773/0.457 ms, E 6.389/0.929 ms. All cold/warm/rebuild bytes match; cold/warm comparison is not end-to-end speedup.
- Add deterministic pool of 64 native shiny HG static sources, alternating Mewtwo/Ho-Oh and varied PID/IV seeds. Execute logical batches of 30/386/493/960 through real TryReplaceOT with fixed target XOR and cold start; report successes, adjusted IVs, rejections and time, validate against per-source baseline and original source bytes.
- Separate 960-slot save-write/readback audit across native-capacity chunks, with cache reuse and actual batch counts. These are repeated fixture workloads, not 960 unique species or a full Pokédex generation benchmark. Timing excludes fixture preparation and separate readback assertions; batch timer includes actual writes. No absolute wall-clock gate.
- Async/cancel UI work deferred pending matrix; no background mutation introduced.

## Phase 14: staged WinForms self-ID computation
- Add modal progress/cancel dialog and run candidate planning on a SaveFile.Clone via Task.Run. No background writes to active save. Progress counts scanned slots, including empty and protected slots. Cancellation is cooperative at slot boundaries (not immediate during an individual RNG invocation).
- Commit on UI thread only after the active save reference, save identity/dimensions and all planned slot bytes/protection flags pass preflight. A stale slot rejects the whole planned batch before writes. This is preflight safety, not transactional rollback on unexpected writer exceptions.
- Keep legacy synchronous batch API for existing callers and benchmarks. New staged tests cover cancellation before planning, detached planning, stale-slot rejection without partial write, and successful commit/readback. Actual WinForms interaction, cancellation during long single candidate, and parallel execution remain unverified.

## Phase 15: shared staged candidate execution
- b31fe2d fallback staging test failed before cancellation logic: BlankSaveFile SAV3 lacks serialized flash backing and upstream SAV3E.CloneInternal -> WriteSectors throws. Use a 128 KiB two-group sector-layout test fixture and catch clone exceptions in the UI before any planning. This fixture is synthetic, not a dumped user save.
- Extract common candidate planner and modal progress wrapper. Route recommended moves, relearn moves, ribbons, completionist and all-box legality repair through detached planning and same preflight commit. Existing sync methods retained; move/relearn candidate logic shared. All actions skip unchanged bytes, protected slots, and bad checksums. Worker remains sequential.
- New no-op generic planner assertion and existing stale-slot/commit test; actual UI interaction still not automated. Candidate planning does not make commit writes transactional; cancellation remains per-slot. Legality regeneration and ribbon/mark global state need further concurrency audit before parallelism.
- 7e88f17 both Core validations passed; fallback 960 repeated native fixtures took 383.154 ms logical and 350.085 ms save write path. b31fe2d fallback repeat 326.893/307.395 ms, but staging regression prevented full success.

## Phase 16: preview, outcome accounting and verified slot rollback
- Add generic batch outcome counts: invalid checksum skipped, protected, matched, no returned candidate, identical output, planned modification. Do not label null candidates as proven RNG impossibility or timeouts; these require solver-level reason propagation.
- All staged menus display a preview before writing (default No), showing totals and first eight candidate slots, including exact before/after IV values when changed.
- Preflight candidate format and original slots. On writer exceptions attempt reverse-order restoration of every attempted slot using EntityImportSettings.None and verify original entity bytes. Explicitly distinguish conflict, successful application, verified slot restoration and unverified restoration. This is NOT complete save transaction rollback: Dex/records/dirty flags may have side effects.
- Inject a writer failure after the second slot write and assert restoration of both slots; separately verify identical/no-candidate accounting. Full native UI interaction and side-effect-free atomic save commit remain pending.

## Phase 17: smart battle stats and gender safety
- Sync develop 54fb55a (merge 611aee6) preserving latest Gen4 grass audits and historical identity changes.
- Route smart EV/nature and all four gender menus through shared staged computation, preview and protected-slot preflight. Restrict smart EVs to traditional EV formats; skip eggs and invalid sources. Verify EV stage, attempt 0 speed only if legal, prefer mint/stat alignment for modern formats, preserve PID-derived Gen3/4 nature. Final candidate must be legal and different.
- Gender changes use a detached clone; target gender must actually change. Preserve PID/EC, shiny and form; historical PID-derived no-op is rejected rather than reported as success. Random menu uses Random.Shared; 50/50 is target selection, not guaranteed accepted distribution.
- Add native upstream PK3 and modern PK9 candidate regressions; include existing SmartStatTests/GenderEditTests in dual Core workflow. No new shiny/ability menu introduced. Historical gender re-RNG and separate requested stat optimization remain open.

## Phase 18: one shared offline battle profile and opt-in IVs
- 2b495c6 dual Core validation passed; Fallback audit 38/38 (including stat/gender tests), 106 base, 120 representative and 11 USUM tests.
- Expose the existing offline LivingDexRecommendedBuild profile, add explicit Core-order span writers, and remove duplicate archetype classification and EV arrays from Custom Tools. Mixed and Balanced adopt existing Living Dex choices (Mixed Atk128/SpA252/Spe128; Balanced HP252/Def128/Spe128) to establish a single authority. This heuristic is not the online Smogon database.
- Add default-No separate recommended-IV prompt to smart stats. Apply all six recommended IVs as one optional stage only for native non-fateful/non-fixed-trainer entities when final Core legality and original encounter match; retain prior EV/nature candidate if this fails. No PID/EC rewrite or regeneration. Existing strict/default behavior remains except intentional profile unification. Final candidate additionally checks identity, shiny, form, gender, ability, original encounter.
- Add eight shared-profile parity assertions and native/modern candidate regression. Modern tests accept either full recommended IVs or the unchanged default candidate; a positive native modern IV-changing fixture remains to be added. No live Smogon queries, WinForms interaction or new shiny/ability menu in this phase.

## Phase 19: bounded shiny and ability attribute menus
- bff15a4 failed both builds with CS0136 from an overlapping local name in SmartStat. Rename speed backup to originalSpeed; shared profile tests still need their first successful run.
- Add two shiny menus and ability 1/2/hidden menus to the shared staged pipeline. Modern shiny edits restricted to native non-fateful untracked PK6/7/8/PB8/9; deterministic PID high half, exact existing IVs and identity, original encounter and full legality required. No source version conversion or IV relaxation. Native PK3/4 ordinary Method 1 static shiny toggle uses the existing IV-state reversal approach (bounded <=6 candidate states) and preserves nature, ability, gender and encounter. Other historical methods and transferred shiny changes are not supported here.
- Ability slots use native RefreshAbility on PK6/7/8/PB8/9; require distinct actual ability and correct slot, preserve PID/EC/identity/shiny/IVs, same encounter and Core legality. Do not bypass capsule/patch availability. No guarantee all targets are possible.
- Add native exact toggle and modern attribute candidate tests; modern hidden Pikachu must succeed, shiny toggle may safely reject, historical fixture may reject. Positive shiny fixture and wider ability matrix still needed. No UI automation or full-gen result claimed.
