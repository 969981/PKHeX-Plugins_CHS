# Joint report streaming

`BoxReportOptions.StreamJointReports = true` opts into sequential replay of an export-local compressed disk spool when at least two formats are selected. PDF must use a positive `PdfVolumeEntryLimit`; bitmap reports must use `StreamImagePages`. Otherwise the existing materialized path is used with a warning. Default remains false.

The PKM source is enumerated once, legality analysis and summary aggregation happen once, and each collected record is serialized to a private delete-on-close gzip stream. Every renderer reads the records sequentially with independent enumeration; images are stored by borrowed identity in a reference table rather than serialized repeatedly. Original image ownership is unchanged. Existing shared PNG encoding and spill budgets remain in force. No concurrent access to GDI images is introduced.

The spool bounds report-entry residency, not overall process memory: distinct borrowed bitmap references, resource caches, failure/warning lists and per-renderer indexes can grow. Disk I/O and JSON processing may increase runtime. No persistent/reusable file format is promised. Each renderer publishes its own complete output as before; cancellation after a format is published does not roll back prior successful outputs. The option is not exposed in the UI yet.

Regression tests verify rich record replay including image identity, Unicode, dates and 64-bit identifiers; joint Markdown/DOCX/Excel package parity; cancellation before publication.
