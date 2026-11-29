# Develop performance audit — Phase 1 (2026-11-29)

Baseline: 4c553edadd1bddeda019a74ff04e4e6a82ec7e77.

- PERF-001: list and count overloads skip unused diagnostic records and extra success LegalityAnalysis/Report. Summary overload retains diagnostics, and candidate acceptance/validation are unchanged.
- PERF-002: per-run species/form index for normal and transfer dex; first valid duplicate wins. Read-only during parallel generation.
- PERF-003: constant fallback stage spans, retaining original order.
- PERF-004: split each custom build once instead of four times.
- PERF-006: remove redundant merge lock and atomic counters; all MergeResult calls hold resultOrderSync and final reads follow Parallel.For. Callback synchronization/cancellation unchanged.
- Regression: limited Pikachu list/count/summary parity, duplicate precedence, validity and diagnostic preservation. Both Core filters include the new test.
- Deferred: PERF-005 async/legalizer duplication and LiveHex work (open PR #4), PERF-007 minimum-level search profiling, PERF-008 historical worker settings compatibility audit.
- No measured speedup yet. Both Core builds and regression tests required before merging; full matrix not automatically enabled. No change to RNG, encounter priority, shiny constraints, Gen7 serialization or DLL.

## Phase 2 — USUM reported failure
- User screenshot: US, 20 streamed, 23 processed, cancelled, Raticate form 2 NoEncounter, all forms/shiny/Alpha/recommended settings. 807 is species progress, not form count.
- Pinned Core Encounters7USUM.StaticUM contains the locked-shiny Raticate form 2 gift, level 20, location 202, Poké Ball, hidden ability, 3 flawless IVs. Direct exact gift path uses Core encounters first and that explicit record only as fallback; requires legal exact form, no shiny. All Gen7 Totem forms treated as locked. Skip duplicate Alpha retry in Gen7. Preserve explicit custom/version/minimum-level settings by avoiding the direct shortcut there.
- UI distinguishes cancellation, missing targets and complete runs, and no longer suggests stale binaries solely from a cancelled count. Updated build marker.
- Add US and UM three-form Raticate regressions and existing first-50 USUM performance regression to both Core CI modes. No benchmark results yet. Full USUM all-form coverage and generic shiny fallback behavior still require validation.

## Phase 3 — strict Gen7 shiny boundary and full runtime acceptance
- CI 46214155069: both Core jobs succeeded; source 35 directed tests, US Raticate 3 entries/3ms, UM 3/68ms, first 50 species 66/66 in 118ms. These are observed single-run measurements, not whole-dex speedups.
- Reject Gen7 unexpected non-shiny fallbacks at the shared generation boundary; existing target-specific shiny-lock policy remains explicit. No extra retry yet: surface actual missing targets instead of repeatedly searching without evidence. Other contexts unchanged.
- Record per-target elapsed ms, actual shiny and policy-applied flag, slowest 20 in diagnostic log. JSON audit records per-target summaries and slowest targets.
- Add full US and UM runtime acceptance on both Core modes using screenshot-like flags, language and encounter priority, synthetic trainer (not actual user save). Assert independent existing form oracle, legal results and expected shiny exceptions. Upload JSON/TRX even if test fails. 8-minute cancellation per game, not a claimed performance target.
- Remaining: inspect full-run failures and build deviations; implement targeted retry and additional game contexts after evidence. No merge until CI validated.

## Phase 4 — historical shiny source recovery
- CI 46216760204: both builds and directed regressions passed; full-runtime tests failed. Expected 1035 targets: fallback US 1022/2.729s and UM 1022/5.257s; source US 1027/19.045s and UM 1027/21.953s. No cancellations. All missing were ShinyRequirementFailed: Celebi, Deoxys x4, Darkrai, Shaymin x2; fallback also Genesect x5. Unknown forms of Unown dominate source timing.
- Add scoped Gen7 historical-source fast path for shiny requests without custom/minimum-level/explicit source override. Core static records: Crystal VC Celebi (30/location14), FR Birth Island Deoxys (30/location187/form1/fateful), Platinum Darkrai (50/location79/grass), Platinum Shaymin (30/location63/fateful). Genesect uses shiny MysteryGift records from Core. Preserve correlated PID/IV and event OT; final exact-form and shiny legality gate. Unsupported old trainer names/languages use compatible source trainer, not fabricated fixed OT. No new shiny lock exceptions.
- Add per-species historical shiny regression tests; full acceptance retained. Runtime performance and availability pending CI; not merged. Unown RNG optimization deferred pending verified source behavior.

## Phase 5 — remaining VC/Sky form candidates
- CI 46217258446: both Core builds and directed tests pass; full runtime US/UM 1033/1035 on both modes. Fallback US 1.982s/UM 4.154s; source US 5.639s/UM 6.092s. Missing 251:0 and 492:1. Other historical shiny sources now covered. Timing is observed, not a controlled benchmark.
- Sky Shaymin refreshes form-specific ability after changing form. Crystal VC Celebi corrects incompatible transfer locale to a valid English VC console region without modifying shared trainer cache. Source-language/region mismatch is a candidate cause, not confirmed until CI. Added historical conversion/legality failure detail to report and assertions to expose remaining causes. Strict shiny gate retained. No new lock exceptions or merge.

## Phase 6 — Gen2 shiny DV criteria
- CI 46217663391: both Core builds and directed regressions passed; full US and UM both modes 1034/1035. Old US 1.978s, UM 3.324s; pinned source US 5.708s, UM 7.732s. Sky Shaymin recovered. Sole remaining failure 251:0, historical C source not shiny.
- Root cause found in pinned Core EncounterUtil.GetRandomDVs: attempts shiny DV 0x2AAA then unconditionally calls HiddenPower.SetTypeGB(-1, dv16) for unrestricted criteria; -1 sets the low ATK/DEF bits to 3, invalidating shiny. Core then falls back to random DVs. No upstream Core/DLL modification: scoped Crystal static path supplies a randomly selected one of the eight valid shiny DV tuples as encounter criteria, including derived HP and matching Hidden Power. Existing exact form/shiny/final legality gates remain.
- Added 8 repeated Crystal VC Celebi generations in each US/UM save, verifying origin C, PK7 format, transfer location, fateful flag, shiny and legality. Both Core CI modes run this alongside full runtime acceptance. Pending actual results. No Unown RNG changes or merge.

## Phase 7 — bounded shiny Unown seed reversal
- CI 46218205623 passed both Core modes. All four US/UM full-runtime tests generated 1035/1035, no failed targets, full legality and shiny exception checks passed. Fallback US 2.322s, UM 3.242s; source US 10.228s, UM 13.699s. 32 repeated Celebi transfers passed. Gen4 Unown remains dominant runtime variance.
- Add a scoped fixed-level Unown Method J/K candidate generator: choose shiny PID matching trainer and requested nature, reverse its two RNG calls, verify exact ruins form and Core's wild frame, derive IVs from the next two calls, then validate PK4 and existing PK7 acceptance. Bound reversal to 8192 candidate PIDs per attempted slot, preserve existing Core path if no candidate. Does not change native nature requirements or invent arbitrary PID/IV correlations. This candidate is not yet benchmarked; total fallback runtime is not bounded by the new search.
- Add repeated 28-form shiny Unown tests (3 runs per US/UM per Core); assert exact forms, serious nature, Gen4 origin and final legality. Full 1035-target acceptance remains enabled. No merge; all-generation matrix still separate.

## Phase 8 — repair dual-Core test compilation
- CI 46218918323 failed in both Core builds with CS9296 at LivingDexPerformanceRegressionTests.cs:953: GameVersion.Generation extension property cannot be represented in FluentAssertions' expression tree.
- Project origin generations with LINQ before assertion; preserve shiny, nature, exact-form, origin-generation and legality checks. No changes to the reverse RNG algorithm in this compile fix; actual speed and fast-path coverage still unmeasured. Last accepted full USUM run remains 46218205623 (1035/1035 on both Core modes and games).

## Phase 9 — reverse RNG acceptance and path telemetry
- CI 46219281529 passed both Core builds and all 11 focused tests per Core. Four full-runtime tests 1035/1035, zero failures and valid shiny policy. Old US 1.663s/UM 1.852s, pinned source US 0.650s/UM 1.286s. Shiny Unown 336/336, old UM 536/21/20ms, old US 20/20/19ms, pinned UM 12/11/8ms and US 8/7/7ms. Observed times vary with warmup and runner; not controlled benchmark.
- Add per-target reverse slots, searched PID candidates, random fallback calls and accepted reverse result to diagnostic records and JSON. Counters are local to each target, no shared state or RNG modification. Repeat tests now assert actual reverse use and bounded candidate count, and print hit/fallback statistics. Keep fixed-level scope: variable-level support is not needed until measurements prove a gap; do not change level legality semantics without evidence.
- New telemetry is pending CI; no merge or release.

## Phase 10 — classic Method 1 and generation-sharded performance matrix
- CI 46220307716 fallback job passed: 168/168 accepted reverse Unown, zero random fallback calls, candidate counts 15740/15036/14458 (UM), 12086/13343/11748 (US); full 1035/1035 US 886ms and UM 1437ms. Source job pending when checked.
- Add bounded PID reversal helper for genderless non-roaming Gen3/4 random-shiny static encounters only (8192 candidates, original Method 1 next-two IV frames, final Core legality). Exclude eggs, fixed gifts, locked/chain shiny and special Pichu. Reuse in Gen7 historical static transfer; native Gen3/4 limited to base form known legendary/mythical targets with native encounter, no custom/min-level/explicit origin. Keep existing fallback and correlated IV policy. Native path uses native source preference and level100 for ordinary Living Dex; recommended IVs can be relaxed when correlation conflicts. New focused regression samples repeat three times per game/species, but fast-path hit rate for classic static is not yet instrumented.
- New generation-sharded matrix runs both Core modes, Gen1–9, 39 listed mainline versions, normal and shiny all-form existing independent coverage assertions. 18 jobs, 156 planned version/mode/Core cases, max parallel 4; TRX/JSON artifacts and per-job summary. Trigger first run via workflow-path push, later via dispatch. Recommended/alpha matrix remains existing separate workflow. No assumption all versions pass; use failure reports for next iteration. No merge.

- CI 46220307716 later completed successfully on source Core: 168/168 additional reverse hits, zero random fallback calls; US 963ms, UM 1580ms, both 1035/1035. Overall telemetry 336/336 reverse accepted.
- Correct format-specific IV32 assignment (PK3/PK4, not PKM). Matrix initial PR path trigger plus manual dispatch; cancel superseded matrix runs for the same PR. No measured classic static speedup or all-version pass claim yet.

## Phase 12 — native Gen3 Method H and Gen4 Unown reversal
- Baseline 46220720202: all 18 matrix jobs completed successfully (Gen1–9, both Core modes, normal and shiny all forms). Develop validation 46220720228 also passed. Preserve that run as baseline, not a benchmark for the new commit.
- Gen3 native FR/LG Unown uses high-first PID halves and PID-derived form, unlike Gen4. New bounded reverse search enumerates shiny PID candidates with the exact original form, reverses high then low RNG output, verifies Method H encounter frame, reconstructs next-two IV outputs, validates PK3. Fixed-level native slots only; up to 32768 candidates/slot. Gen4 native uses previously accepted Method J/K helper. Native combined cap four attempted slots, preserve generic fallback for unsupported configurations or failed candidates. No new shiny-lock exception.
- Add native FR/LG/Pt/HG/SS repeated 28-form tests with regular shiny and recommended-nature settings; require final legality, correct forms and shiny, and prove some accepted reverse hits. Per-target diagnostics expose candidates and fallback path entry. Representative CI logs include timings. Exact recommended IVs remain subject to historical correlation constraints. Pending CI, no merge.

## Phase 13 — classic breeding PID candidate
- Develop validation 46221417566 passed both Core modes. Native Unown reversal 560/560 accepted, zero fallback, all 28 forms in each run. Old Core FR 11/15ms, LG 76/18ms, Pt 64/15ms, HG 45/55ms, SS 31/58ms; source FR 6/10ms, LG 61/12ms, Pt 51/10ms, HG 33/54ms, SS 22/38ms. Full USUM still 1035/1035 each (source US1049ms UM1523ms; fallback US1525ms UM2216ms).
- Inspect actual baseline JSON archives 15293512772, 15293592825, 15293837409, 15293553169. Of 523 non-Unown entries in the slowest-30 lists across twenty shiny Gen3/4 runs, 514 accepted EncounterEgg3/4 and nine EncounterGift3. These are top-list entries, not a whole-dex distribution. Their cumulative target times are not wall time under parallel generation.
- Core EncounterEgg3/4 permits independent PID and IVs, checks gender/nature/ability/breeding species bits and Gen3 daycare PID. Candidate shortcut retains original hatch template and IVs, enumerates bounded shiny PIDs with those checks, validates native result, then lets existing legalization/evolution/transfer pipeline finish. Only ordinary Shiny.Always criteria; Wurmple excluded; no Method1 alteration. Test twelve starter/fossil/Nidoran cases with three generations each; still need actual fast-path telemetry and dual-Core CI.
- Isolate next code on perf/classic-egg-pid until in-flight matrix 46221417574 completes, avoiding cancellation of current PR matrix. Candidate not merged or validated.

## Phase 14 — independent egg candidate validation
- Matrix 46221417574: at last query 13/18 jobs passed; no completed failures. Gen3/4 both modes all passed (40 reports). Compare actual JSON from baseline and current runs: old FR shiny 2927.3 -> 2664.5ms, LG 3056.3 -> 1801.0ms, E 3088.2 -> 1775.9ms; source FR 2495.0 -> 2449.9ms, LG 1826.4 -> 1960.4ms, E 1513.1 -> 2153.4ms. Overall wall time varies; no uniform speedup claim. Gen4 source times also rose in these samples; isolate egg bottleneck before further tuning.
- Enable independent branch push validation for perf/classic-egg-pid, without changing PR #6 head or cancelling its in-flight matrix. Candidate remains unmerged; verify its new build, focused tests and USUM acceptance before promotion.

## Phase 15 — promote egg candidate for real PR validation
- Matrix 46221417574 finished all 18 jobs successfully. This validates native Gen3/4 Unown changes across all 39 versions, ordinary and shiny modes, both cores. Preserve this complete run as the pre-egg baseline.
- Independent push workflow for f2d6336 did not expose a run; promote its descendant to PR #6 only after the previous matrix finished. Restore ordinary develop-validation trigger to avoid permanent scratch-branch rules.
- Add internal direct egg candidate seam with per-call candidate count, friend access restricted to AutoModTests, and seven targeted direct tests (16 calls per case/core). Validate actual fast-path return, candidate bounds, shiny, requested nature, six IVs and final legality, separately from the 72 public Living Dex sample generations. Direct tests prove candidate use but not whole-dex hit rate. Pending new CI.

## Phase 16 — split-breed shiny PID search coverage
- 46222157460 all 18 matrix jobs passed (156 cases); 46222157470 compiled both Core modes, public egg sample tests 72/72 passed, 160 direct ordinary egg generations passed; both Core modes failed direct Nidoran F/M tests (null). USUM remained 1035/1035: fallback US780ms UM1418ms; source US878ms UM1717ms.
- Core Breeding.IsValidSpeciesBit34 requires PID bit 15 opposite the gender code for Nidoran F/M and Volbeat/Illumise. Contiguous 8192 keys span only ~1024 consecutive PID low halves, usually one bit-15 region. Change to odd stride 0x1E377 over 19-bit key space to sample both regions and avoid repetition. Existing criteria, IVs, final legality and fallback unchanged. This is a source-supported candidate fix, not yet a passed regression.
- Expand direct cases to all four split-breed species in Gen3 and Gen4 (64 repeats each); five ordinary cases retain 16 repeats. 592 direct calls per Core, 1184 total, plus 72 public integration samples. Verify species bit explicitly. No merge until new CI passes.

## Phase 17 — Wurmple branch and full-dex egg diagnostics
- 46223043642 both Core modes green: 1184/1184 direct candidate tests (1024 split-breed + 160 ordinary), 72/72 public samples. Gen7 full 1035/1035 fallback US499ms UM663ms; source US999ms UM1365ms. Matrix 46223043634 still running (11/18 successful at last check).
- Core WurmpleUtil: branch = (PID high16 % 10) / 5 for classic formats; require that branch within bounded classic egg PID search. Keep ordinary fallback and existing generic Wurmple loop unchanged for other encounter types. New direct tests 512 planned candidates across Gen3/4, two branches, both cores; public dex five evolutionary species each game/core (20 planned). Verify exact branch and final legality.
- Add optional diagnostic-only per-target AsyncLocal scope, counters for raw candidate calls/hits/PIDs/fallback calls; no global cumulative counter, nested context restored. Export per-target and aggregate JSON/log. Assert attempts=hits+fallbacks and candidate bound in full shiny tests; require actual hit for Gen3/4. Raw hits are not proof the same candidate was accepted as final output. No speed claim until CI.
- Stage on perf/classic-egg-telemetry to avoid cancelling in-flight matrix; promote after baseline finishes.

## Phase 18 — promote Wurmple and classic egg telemetry
- Fourth complete matrix 46223043634 finished all 18 jobs successfully. Keep the accepted baa05c4 baseline (156 version/mode/Core combinations and 1184 direct egg calls).
- Promote staged c237c6b descendant into PR #6 now that the previous matrix is complete. Require both focused validation and fresh full matrix, including Wurmple branch tests and actual per-target egg candidate hit counters. No merge into develop until new candidate passes.

## Phase 19 — Channel candidate and full classic egg telemetry
- CI 46223765905 both Core modes passed: 512 direct Wurmple PID/branch checks and 20 public dex outputs, each public target 1/1 raw hit. USUM fallback US754ms UM1026ms; source US1278ms UM2295ms, all 1035/1035.
- Matrix 46223765904 Gen3 and Gen4 both Core modes: 5*363*2 + (465+465+470+470+470)*2 = 8310/8310 raw classic egg candidate hits, zero fallback. This counts raw candidate calls, not final provenance. All four classic jobs passed; other matrix jobs still running at time of query.
- Upstream pinned EncountersWC3.Common CHANNEL gift uses XDRNG, fixed TID 40122, generated SID/PID, held item, version, OT gender, IVs. ChannelJirachi.IsPossible validates menu/accept history. Unlike ordinary Method1 and eggs, do not choose recipient IDs or independently assign IVs. New bounded candidate scans three RNG outputs cheaply, applies exact PID correction, checks shiny/nature before history, then uses original SetValuesFromSeedChannel and final legality. Only unrestricted IV/Hidden Power requests; constrained criteria remain on original generator. Add all 25 natures direct tests per Core; preserve WISHMKR and other distributions. Candidate scan is forward filtering, not a complete mathematical inverse. No measured speedup yet.
- Stage candidate on perf/classic-channel-rng until fifth matrix finishes; no merge. 
