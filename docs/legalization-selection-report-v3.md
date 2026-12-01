# LEG-V2-034C / 033 — pinned Core compatibility, final report and candidate search

Run 46636675540 failed at CS0117: the pinned Core bfe89c74a3f5265805e364b79bc04ad38ebbc5ea exposes EntityImportSettings.None (all three conditional updates disabled), not Verbatim. Use None in production and fixtures, plus single-slot readback. The pinned SaveFile.SetBoxSlot invokes SetPartyValues(false), a no-op in the base implementation; exact readback remains necessary for derived implementations.

Report schema 3 retains the initial scan and adds explicit selection result with verified/uncertain/not-written status, target value, preflight delta when available, verified total. The export button captures the updated report after commit. No raw snapshots exported. Initial and manual writes remain distinct; no rollback claimed.

Candidate dialog uses active Core language for balls, versions and location names, preserves numeric IDs, and filters displayed rows by name/ID/encounter/version, clearing selection on changes. No change to the candidate decision or legal validation. Manual WinForms verification remains outstanding. New CI pending.
