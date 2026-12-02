# LEG-V2-032 — remaining fixed-corpus metadata failures

Baseline source job [142487971109](https://github.com/969981/PKHeX-Plugins_CHS/actions/runs/46602793910/job/142487971109), commit dd75339493764edf397053486625a5e7b3136878: 15 failures, 8 location / 5 level / 2 origin version.

| Fixture | Faults | Original origin classification |
|---|---|---|
| Pt, B, BD | met-location | native hatched |
| X, US | met-location, met-level, origin-version | gift/fateful |
| GP, SW, SL | met-location, met-level | gift/fateful |

Ordinary EncounterMetadataRepair excludes hatched and fateful sources by design. Do not remove these gates. Test-only experiment enumerates the Core met-location display domain (not an exhaustive raw location domain), levels 1..100, and representable saved same-context versions; validates detached one-field candidates, checks PID/EC, trainer and audited semantic fields. The baseline original value is consulted only as an oracle and never added to the candidate domain. Time budget 20s per fixture, soft; partial enumeration cannot prove uniqueness. Log METADATA_CANDIDATES records coverage and candidate counts. This does not change production selection or claim any new repair success. A passing oracle is synthetic ground truth, not evidence of historical provenance for arbitrary user entities.

Next gate: inspect source and fallback candidate logs, separate unique compatible gift metadata from ambiguous hatch locations, and implement only independently constrained production repairs.
