# LEG-V2-031O/P — Batch repair report v1

The box and all-box UI uses a single repair/write traversal; old integer APIs remain. Each slot has a terminal outcome, zero-based coordinates, species, actual repair path, and for written candidates the audited field/raw-buffer delta after Heal and before save serialization. Protected/empty/already legal slots remain untouched. Candidate rejection is separate from a successful write.

Unrepaired and rejected slots receive read-only Ball/OriginVersion/MetLocation diagnostics. No candidate is selected in batch, including unique results. Only completed candidate lists count as confirmed ambiguity. The aggregate optional diagnostic budget is 30s (soft; an individual Core call may exceed it); incomplete coverage is explicit. This is not a full repair timeout implementation (LEG-V2-017).

JSON export is opt-in and may contain trainer names/IDs in audited field changes. The dialog is post-write, not a preview or rollback. Counts include actual successful write calls, local/regenerated, PID/EC, identity changes, and failed/protected/already legal/empty. No guarantee of historical provenance or comprehensive format-specific fields. No repair retry is performed to generate the report. Existing exception/partial-write behavior is unchanged; a thrown exception may prevent a final report.

CI: tests added to existing LegalizationRepairPathTests filter. Windows manual interaction and fixed-corpus remaining failure analysis remain open.
