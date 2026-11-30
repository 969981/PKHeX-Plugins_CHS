# Box report performance benchmark

Opt-in Windows .NET 10 benchmark, Fallback Core, three formats, four entry counts and two modes (24 cases). Each case runs a fresh testhost after a one-entry warmup. No hard timing gate on shared GitHub runners.

- renderer: synthetic repeated sprite/icon fixture; prebuilt entries; measures renderer only; summary omitted.
- pipeline: distinct synthetic PK9 fixtures (not a legality certification), real collector, summary, actual sprite lookup and atomic publication.
- XLSX: text-only in the original 24-case matrix; separate image-enabled XLSX and bounded PNG profiles now exist.
- Mixed-generation profiles: thirteen storage types, six synthetic species, 1,000/6,000 entries. Results from repetitive sprites do not characterize a collection with thousands of distinct appearances.
- Allocation: process-wide managed allocated bytes during the interval (not retained heap); includes minor test/sampler overhead.
- Working set: start, 20 ms sampled maximum including endpoint, and process lifetime high-water mark including initialization and warmup. The sampled maximum may miss brief spikes.
- Output: per-case CSV and file signature sanity check. No assertion of speedup without a same-fixture baseline. This first run establishes the optimized baseline.

## Mixed PDF layout comparison

The mixed PDF workflow measures the entire collection and export pipeline on one runner, including summary, legality, images and publication. It compares Normal, Lazy and LazyWithCache for 1,000 and 6,000 synthetic entries across thirteen PKM storage types, three independent testhost repeats per combination (18 cases). Layout order rotates for each repeat. Report median elapsed time, allocated bytes, sampled peak and maximum sampled peak; a 300 MiB sampled-peak objective is informational, not a pass/fail gate or a guarantee on arbitrary inputs. No default strategy change is made by this experiment.

## Image phase measurements

Image CSV results additionally distinguish bitmap creation and rendering from image encoding/file writing. Phase timings exclude the collector and publication overhead. Benchmark data is synthetic and may not generalize to unique sprites, highly decorated cards or other hardware.
