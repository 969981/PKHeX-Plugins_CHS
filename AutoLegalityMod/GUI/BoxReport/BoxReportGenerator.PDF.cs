using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace AutoModPlugins.GUI;

public partial class BoxReportGenerator
{
    /// <summary>
    /// Generates a PDF report using QuestPDF only.
    /// 使用 QuestPDF 生成 PDF 报告。
    /// </summary>
    private void GeneratePDF(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        if (!QuestPdfHelper.IsAvailable)
        {
            var reason = QuestPdfHelper.UnavailableReason ?? "native library load failure";
            throw new InvalidOperationException(
                $"QuestPDF 引擎不可用，无法导出 PDF。原因: {reason}");
        }

        try
        {
            GenerateQuestPDF(entries, path, summary);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("QuestPDF 导出失败，请查看详细异常信息。", ex);
        }
    }

    // Publish the entire PDF set by renaming a same-volume staging directory.
    // A separate global summary is rendered only after the input is exhausted.
    private void GenerateStreamingPdfVolumes(IEnumerable<PokemonReportEntry> entries, string stem,
        ReportSummary? summary, Action collectionCompleted, List<string> generatedFiles,
        CancellationToken cancellationToken)
    {
        int limit = _options.PdfVolumeEntryLimit;
        if (limit <= 0) throw new ArgumentOutOfRangeException(nameof(limit));
        var destination = Path.Combine(_outputFolder, stem + "_pdf");
        var staging = Path.Combine(_outputFolder, $".{stem}.{Guid.NewGuid():N}.tmp");
        Directory.CreateDirectory(staging);
        var names = new List<string>();
        var batch = new List<PokemonReportEntry>(Math.Min(limit, 1024));
        int first = 1, part = 0;
        try
        {
            void Flush()
            {
                cancellationToken.ThrowIfCancellationRequested();
                int last = checked(first + batch.Count - 1);
                string name = $"part{++part:D3}.pdf";
                string range = batch.Count == 0 ? $"[{part:D3}]" : $"[{part:D3}] {first}-{last}";
                GenerateQuestPdfWithLayoutCore(batch, Path.Combine(staging, name), null,
                    ResolveQuestPdfLayout(batch.Count), range);
                cancellationToken.ThrowIfCancellationRequested();
                names.Add(name);
                first = checked(last + 1);
                batch.Clear();
            }

            foreach (var entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                batch.Add(entry);
                if (batch.Count == limit) Flush();
            }
            if (batch.Count != 0 || part == 0) Flush();
            collectionCompleted();
            cancellationToken.ThrowIfCancellationRequested();

            if ((summary != null && _options.IncludeSummary) || _pdfTrainerSnapshot != null)
            {
                const string name = "summary.pdf";
                GenerateQuestPdfWithLayoutCore([], Path.Combine(staging, name), summary,
                    QuestPdfLayoutMode.Normal, ReportText.SaveSummary, includeTrainer: true);
                cancellationToken.ThrowIfCancellationRequested();
                names.Insert(0, name);
            }
            cancellationToken.ThrowIfCancellationRequested();
            Directory.Move(staging, destination);
            generatedFiles.AddRange(names.Select(name => Path.Combine(destination, name)));
        }
        finally
        {
            // Do not remove any published destination; staging no longer exists after rename.
            if (Directory.Exists(staging))
            {
                try { Directory.Delete(staging, recursive: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
