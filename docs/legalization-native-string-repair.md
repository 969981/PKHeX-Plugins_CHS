# Native UTF-16 string metadata repair

Before the legacy broad trash cleanup, test detached candidates affecting nickname, original trainer and handling trainer buffers individually, then in combinations (at most seven candidates). Only recognized Core final-terminator or empty-trash errors are considered. Bytes before an existing aligned UTF-16 terminator are never edited. All three decoded names and the nickname flag must remain identical, and fresh Core legality must accept the result. Native Gen8+ ordinary non-egg/non-fateful only. No attempt is made to fabricate historical transfer bytes, recover an unknown name, or implement every TrashBytes code. Legacy behavior remains as a fallback.

The SV regression corrupts the OT tail, verifies the other buffers and original source bytes remain unchanged, and runs with zero encounter RNG budget. Dual-Core results pending.
