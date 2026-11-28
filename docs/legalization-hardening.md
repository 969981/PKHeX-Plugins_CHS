# Phase 2 — Legalization Hardening (draft)

Stacked on Phase 1 candidate b10f3080fa0d0187040109961ff865f29381bb9f, pending Phase 1 full acceptance. Do not merge this branch into develop before PR #4 is accepted and merged. No DLL changes.

- LEG-001/004: shared sync and async template dispatch, including ordinary/egg requests; original public overloads preserved.
- LEG-002/003/010: final validation at template boundary, after trainer handler updates (on clone), and after box normalization before storage writes. Preserve the existing Gen1 tradeback exception explicitly; no new exception. Invalid results are not reported as regenerated.
- LEG-005/006: per-invocation budget with AsyncLocal lifetime, cooperative checks in encounter and egg search loops and entry/exit. Explicit CancellationToken overloads, cancelled calls throw OperationCanceledException; no abandoned background Task. This is not a hard realtime timeout. Individual expensive RNG/native enumerator calls may overrun the budget and still need LEG-007. Direct calls to the legacy core generation primitives outside the wrapper retain existing behavior. Full settings isolation LEG-008 is pending.
- LEG-011: five test cases: normal/egg dispatch parity, pre-cancellation and next invocation, zero-budget normal/egg. Tests not yet executed.
- No Phase 1 code changes or real-device verification; Phase 2 is independently reviewable through stacked PR and push CI.
