# PDF streaming volumes

`BoxReportOptions.PdfVolumeEntryLimit = 0` (default) retains the existing single-PDF behavior. A positive value opts into a folder of numbered PDFs, each containing at most that many successfully collected entries. Page numbers are local to the volume; headers identify the global range. The optional `summary.pdf` is global and rendered only after input enumeration completes.

Standalone PDF supports `GenerateReportFromSequence` and buffers only one volume of report entries. A joint export still materializes its entries, then uses the same volume renderer. A temporary sibling directory is renamed only after every volume succeeds; cancellation removes staging when possible. Cancellation is checked between entries and before/after rendering, not inside QuestPDF native rendering. The existing PDF strategy selects the layout separately for each volume. Start with 1000 entries per volume for large reports; no hard total-memory guarantee is made.

The API is opt-in; existing UI settings are unchanged. CI validates per-volume entry order, exact boundaries, empty input, summary separation and cancellation, plus 25k/50k full lazy-input reports.
