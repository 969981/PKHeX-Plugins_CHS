# Cindy Living Dex candidate exporter

Uses the repository's PKHeX.Core 24.7.27 and AutoMod implementation.
Run `dotnet run --project CindyDex.Cli -c Release -- 3 output-gen3` (3 through 7).
Each generation exports three independent .pk file collections and one Events directory.
The WinForms plugin exposes the same exporter. It does not modify an opened save.

Profiles: E 386/55555; DP 493/52006; BW 649/10011; XY 720/04288; SM 807/109866.
Same-generation origin is preferred; sibling versions are permitted. Gen 7 uses a six-digit display ID.
For earlier generations, SID 12345 is a chosen default. Ordinary language is English or Japanese for older games; simplified Chinese is preferred for Gen 7.
Event OT/ID and legal shiny restrictions take precedence. The event loop covers templates in the bundled database, not an independently verified exhaustive historical distribution list.
Appropriate nature is prioritized, followed by legal 6V and useful IVs, using a bounded search across candidates; this is not a globally optimal RNG search. The generator is bounded and can leave gaps; nonshiny fallback is not proof of shiny lock. It does not optimize competitive moves/EVs yet.
Review manifest.tsv and candidate status before import. No invalid entity is intentionally exported; this is not evidence of official provenance. A failed coverage check means the candidate is not complete.

## Original-save copies
Pass a third argument with an original save file (not the archive):
```powershell
dotnet run --project CindyDex.Cli -c Release -- 3 output-gen3 'Pack/Gen3/JPN/POKEMON_EMER_BPEJ00.sav'
```
The source is never overwritten. The export clones the original, replaces its boxes in separate copies for each mode, and preserves the source save's trainer and progression rather than changing story data. Overflow is split into Part01, Part02, etc. Only forms supported by the selected target save are included; unsupported forms are listed in the manifest and still available as independent PKM files. The save is reloaded and checked for checksum and per-entity identity and legality. The event save copy excludes unhatched event eggs (the PKM export retains them). Candidate coverage, event match completeness, nature quality and actual save loadability still require successful CI and real template tests.
