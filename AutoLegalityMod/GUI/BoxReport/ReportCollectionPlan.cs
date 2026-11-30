namespace AutoModPlugins.GUI;

/// <summary>Collect only image resources and optional advanced analysis used by selected exporters.
/// Core data and simple legality stay available for Excel and image report layouts.</summary>
internal readonly record struct ReportCollectionPlan(
    bool Sprite, bool TypeIcons, bool ItemIcons, bool BallIcons, bool TeraIcons,
    bool MoveIcons, bool RibbonIcons, bool VerboseLegality, bool Rng, bool Encounter)
{
    internal static ReportCollectionPlan Full => new(true, true, true, true, true, true, true, true, true, true);

    internal static ReportCollectionPlan ForOptions(BoxReportOptions options)
    {
        var visual = options.ExportPDF || options.ExportPNG || options.ExportDOCX;
        var basicVisual = options.ExportPNG || ((options.ExportPDF || options.ExportDOCX) && options.IncludeBasicInfo);
        return new(
            options.IncludeSprite && (visual || options.ExportMarkdown || (options.ExportExcel && options.ExcelIncludeImages)),
            options.ExportPDF || options.ExportPNG,
            basicVisual || (options.ExportMarkdown && options.IncludeBasicInfo),
            basicVisual,
            options.ExportDOCX && options.IncludeGameSpecific,
            (options.ExportPNG || options.ExportDOCX) && options.IncludeMoves,
            (visual || options.ExportMarkdown) && options.IncludeRibbons,
            options.VerboseLegalityReport || (options.AdvancedFields & ReportAdvancedFields.DetailedLegality) != 0,
            (options.AdvancedFields & ReportAdvancedFields.Rng) != 0,
            (options.AdvancedFields & ReportAdvancedFields.Encounter) != 0);
    }
}
