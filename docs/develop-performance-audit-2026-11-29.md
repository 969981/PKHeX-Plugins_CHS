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
