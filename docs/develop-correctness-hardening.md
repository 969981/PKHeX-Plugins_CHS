# Phase 1 — Correctness & Write Safety
Baseline: 4c553edadd1bddeda019a74ff04e4e6a82ec7e77.
- TCP framing, send completion, disconnect invalidation, strict hex decode and loopback regression.
- USB strict header/payload length and no fabricated zero response. Hardware and injected endpoint tests pending.
- Pointer null/overflow guards and slot/box payload checks; legacy single-main-offset convention retained. Full pointer/address and per-version validation remains pending.
- Showdown batch import skips protected slots and refreshes after partial failure; protected-slot fixture pending.
- ZA existing 344/345/408 sizes centralized; single-slot buffer initialized. Empty marker explicitly zeroed; existing box occupancy heuristic retained. Neither has hardware confirmation. No claim of native layout correctness or safe real-device release.
- develop push CI enabled, dual-Core targeted tests; no dependency DLL changes. Phase 2–5 not implemented in this commit.

Follow-up: distinguish decoded LGPE box length from raw length with gaps; USB failures invalidate the connection and require reconnect; USB heap query uses USB command framing; TCP negative fixture accepts actual transport/protocol exception types.
