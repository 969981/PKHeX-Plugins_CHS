# LEG-V2-034B — batch pending choice session

Previous run 46630936297 passed all 153 tests in source and fallback; fifteen explicit-choice fixtures restore exact source-oracle bytes.

Report schema 2 adds PendingSelection and CanSelect. Scan-time detached snapshots and SaveFile reference are internal, not exported. The manager is modal, staged selections do not mutate the save, explicit candidate choice and change preview are reused. Commit preflights every staged slot against original bytes and protection, recomputes candidate validity and compares exact preview bytes. Writes use Verbatim, read back and validate, and stop on a mismatch/exception. This is sequential, not atomic rollback; errors distinguish verified write count and uncertain slot. Earlier automatic batch writes are not undone; initial JSON report remains historical. Do not share a review across saves/threads. Windows manual interaction remains outstanding.

Regression: explicit choice/unstage/commit, unselected unchanged, invalid candidate rejected, stale slot blocks all writes, save reference mismatch, repeat commit rejected. New CI pending.
