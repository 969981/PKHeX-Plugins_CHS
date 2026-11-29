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
