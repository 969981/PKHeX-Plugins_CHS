# Joint report streaming

`BoxReportOptions.StreamJointReports = true` opts into sequential replay of an export-local compressed disk spool when at least two formats are selected. PDF must use a positive `PdfVolumeEntryLimit`; bitmap reports must use `StreamImagePages`. Otherwise the existing materialized path is used with a warning. Default remains false.

The PKM source is enumerated once, legality analysis and summary aggregation happen once, and each collected record is serialized to a private delete-on-close gzip stream. Every renderer reads the records sequentially with independent enumeration; images are stored by borrowed identity in a reference table rather than serialized repeatedly. Original image ownership is unchanged. Existing shared PNG encoding and spill budgets remain in force. No concurrent access to GDI images is introduced.

The spool bounds report-entry residency, not overall process memory: distinct borrowed bitmap references, resource caches, failure/warning lists and per-renderer indexes can grow. Disk I/O and JSON processing may increase runtime. No persistent/reusable file format is promised. Each renderer publishes its own complete output as before; cancellation after a format is published does not roll back prior successful outputs. The option is not exposed in the UI yet.

Regression tests verify rich record replay including image identity, Unicode, dates and 64-bit identifiers; joint Markdown/DOCX/Excel package parity; cancellation before publication.

## UTF-8 framed spool

The optimized spool stores a little-endian record length followed by JSON UTF-8 bytes in the same gzip stream. A reusable writer buffer and one pooled replay buffer remove intermediate UTF-16 strings, while preserving all JSON fields and bitmap references. The text-line mode is retained only as an internal benchmark baseline. Each record is bounded by the largest serialized record in that export; there is no fixed whole-process memory limit. Tests cover long Unicode values, early iterator disposal, cancellation and replay, plus three-way package parity and repeated performance comparisons.

## Compression comparison

An internal benchmark seam selects GZIP Fastest (production default), Brotli Fastest, or uncompressed framed UTF-8 records. All three share the same serialization and borrowed bitmap references. Production behavior is unchanged until comparison evidence supports a change. The CI matrix compares four strategies at 25k entries and materialized versus GZIP at 100k entries, with two runs per strategy and normalized package hashes. Disk size and end-to-end time must be considered alongside peak working set and managed allocations. Uncompressed spools may be substantially larger.

## Experimental disk-backed image replay

An internal benchmark switch stores shared encoded media IDs in the entry spool instead of borrowed Bitmap objects. On replay, PNGs are decoded lazily with a 256-image strong hot cache and weak references to live decoded images. Original PNG bytes are reused by Office/Markdown/PDF via shared-media aliases. Only reconstructed images are owned and released at the end of the spool; evictions never invalidate in-use report entries. This remains experimental: pixel-format/DPI/alpha and actual renderer parity need validation. Unique media metadata still grows, and GC controls release of unreachable native bitmap objects. Default borrowed reference mode is unchanged. CI compares three modes at 25k/250k and verifies package parity, five-format functional output, alpha pixels and eviction safety.
