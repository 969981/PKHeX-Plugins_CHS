# Cindy Living Dex candidate exporter

Uses the repository's PKHeX.Core 24.7.27 and AutoMod implementation.
Run `dotnet run --project CindyDex.Cli -c Release -- 3 output-gen3` (3 through 7).
Each generation exports three independent .pk file collections and one Events directory.
The WinForms plugin exposes the same exporter. It does not modify an opened save.

Profiles: E 386/55555; DP 493/52006; BW 649/10011; XY 720/04288; SM 807/109866.
Same-generation origin is preferred; sibling versions are permitted. Gen 7 uses a six-digit display ID.
For earlier generations, SID 12345 is a chosen default. Ordinary language is English or Japanese for older games; simplified Chinese is preferred for Gen 7.
Event OT/ID and legal shiny restrictions take precedence. The event loop covers templates in the bundled database, not an independently verified exhaustive historical distribution list.
6V is preferred among legal generated candidates, not guaranteed. The generator is bounded and can leave gaps; nonshiny fallback is not proof of shiny lock. It does not optimize competitive moves/EVs or export full save binaries yet.
Review manifest.tsv and candidate status before import. No invalid entity is intentionally exported; this is not evidence of official provenance. A failed coverage check means the candidate is not complete.
