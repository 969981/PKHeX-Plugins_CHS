# Box report performance benchmark

Opt-in Windows .NET 10 benchmark, Fallback Core, three formats, four entry counts and two modes (24 cases). Each case runs a fresh testhost after a one-entry warmup. No hard timing gate on shared GitHub runners.

- renderer: synthetic repeated sprite/icon fixture; prebuilt entries; measures renderer only; summary omitted.
- pipeline: distinct synthetic PK9 fixtures (not a legality certification), real collector, summary, actual sprite lookup and atomic publication.
- XLSX: text-only in the original 24-case matrix; separate image-enabled XLSX and bounded PNG profiles now exist.
- Mixed-generation profiles: thirteen storage types, six synthetic species, 1,000/6,000 entries. Results from repetitive sprites do not characterize a collection with thousands of distinct appearances.
- Allocation: process-wide managed allocated bytes during the interval (not retained heap); includes minor test/sampler overhead.
- Working set: start, 20 ms sampled maximum including endpoint, and process lifetime high-water mark including initialization and warmup. The sampled maximum may miss brief spikes.
- Output: per-case CSV and file signature sanity check. No assertion of speedup without a same-fixture baseline. This first run establishes the optimized baseline.
