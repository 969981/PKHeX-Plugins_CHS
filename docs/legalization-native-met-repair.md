# Native encounter metadata repair V1

Baseline after local EV/PP repair: fallback 72/107, source 70/105, both 35 unrepaired. All nine ordinary EV overflow cases repaired. Before that, 62/106 per Core. Non-paired synthetic fixtures, no universal success-rate claim. PR #151 merged at 9d8aab2.

This patch prioritizes the original encounter and Core's suggested location/level, then a bounded set of native encounter candidates. It edits only met location and level on a clone; a fresh Core analysis must accept the whole candidate. At most 256 unique pairs and a cooperative 1.5-second budget (external Core calls may overrun). Native ordinary non-egg, non-fateful only; no transfers or tracker creation. A suggestion does not establish historical provenance. If local repair fails, the repair-only RegenSet omits the two invalid metadata write-backs while retaining date, version filter, trainer and other requested properties. It rejects a different source version. Public RegenSet(PKM) and Showdown semantics remain unchanged. The existing regeneration budget remains separate. Correct ZA PP model detection to use destination context, not origin version.

Tests cover legacy template preservation and known native Gen3 static corruption with no RNG generation budget; full dual-Core characterization rerun. No claim of repair success until CI, no guarantee of HOME transfer eligibility.
