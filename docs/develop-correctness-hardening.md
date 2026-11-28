# Phase 1 — Correctness & Write Safety
Baseline: 4c553edadd1bddeda019a74ff04e4e6a82ec7e77.
- TCP framing, send completion, disconnect invalidation, strict hex decode and loopback regression.
- USB strict header/payload length and no fabricated zero response. Hardware and injected endpoint tests pending.
- Pointer null/overflow guards and slot/box payload checks; legacy single-main-offset convention retained. Full pointer/address and per-version validation remains pending.
- Showdown batch import skips protected slots and refreshes after partial failure; protected-slot fixture pending.
- ZA existing 344/345/408 sizes centralized; single-slot buffer initialized. Empty marker explicitly zeroed; existing box occupancy heuristic retained. Neither has hardware confirmation. No claim of native layout correctness or safe real-device release.
- develop push CI enabled, dual-Core targeted tests; no dependency DLL changes. Phase 2–5 not implemented in this commit.

Follow-up: distinguish decoded LGPE box length from raw length with gaps; USB failures invalidate the connection and require reconnect; USB heap query uses USB command framing; TCP negative fixture accepts actual transport/protocol exception types.

## Second round
- b8852a6 failed both Core builds solely due to ambiguous Decoder type in tests (CS0104); qualify it.
- Production USB frame reader extracted with endpoint delegate; tests cover fragmented payload, invalid lengths, short header, zero progress, oversized transfers and endpoint failure. No USB hardware confirmation.
- Real SAV8SWSH fixture locks a battle-team slot and checks byte preservation plus legal import into next slot, both overwrite modes.
- Shared write validation before protocol dispatch, host box index/version/protection checks, BDSP pointer table validation, FRLG slot box-offset bug and pointer underflow guards. No claim that every raw RAM/block editing entry is covered.
- ZA hardware acceptance checklist added, no device results available. No new inferred layout field semantics.

## Third round
- f3e867c fallback build failed CS1061: PKM.DecryptedBoxData unavailable. Use first complete serialized slot from SaveFile.GetBoxBinary, verified in both upstream tags; preserve byte-for-byte assertion.
- Add protocol tests using a synthetic ICommunicatorNX capturing actual writes: common invalid payload/index/disconnect, fixed slot address, LGPE split and gap, pointer null/underflow/repeated offset, ZA synthetic slot payload, BDSP null/duplicate object table and FRLG box index/underflow. No hardware claims. New tests run under both Core CI modes.

## Fourth round — dual-Core safety gate passed
- 6be9648: push CI 46118751827 and PR CI 46118757075 completed successfully. Both fallback 26.7.7 and pinned source 26.10.18: 0 build warnings/errors, 71/71 targeted regressions (31 existing + 40 safety), 14/14 representative Living Dex. All 40 safety cases per Core passed, including real SaveFile protected-slot fixtures, USB frame faults, loopback TCP and five synthetic protocol implementations. Four CI jobs green.
- This commit changes documentation only and explicitly triggers the existing full-living-dex push gate. Expected matrix: 87 version cases per Core, 174 total, plus four exact build/alpha sample cases across both Core modes. No business code changed. Actual full matrix results pending.
- Phase 1 is not hardware-certified: USB physical endpoint behavior, ZA occupancy byte and trailing RAM semantics, save/reload and adjacent-slot verification remain untested. Raw block/memory write paths and exhaustive version/address guards are not fully covered. Do not conflate synthetic tests with device acceptance.
- Keep develop and bundled DLL unchanged until review and acceptance.
