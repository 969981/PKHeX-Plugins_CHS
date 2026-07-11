namespace AutoModPlugins.GUI;

internal static class ReportFieldVisibility
{
    public static bool Has(this BoxReportOptions options, ReportAdvancedFields field) =>
        (options.AdvancedFields & field) != 0;

    public static bool HasAnyAdvanced(this BoxReportOptions options) =>
        options.AdvancedFields != ReportAdvancedFields.None;

    public static bool HasRenderableAdvanced(this BoxReportOptions options, PokemonReportEntry entry)
    {
        var includeDetailed = options.VerboseLegalityReport || options.Has(ReportAdvancedFields.DetailedLegality);
        return options.Has(ReportAdvancedFields.Identity)
            || options.Has(ReportAdvancedFields.Rng) && !string.IsNullOrEmpty(entry.PIDIVMethod)
            || options.Has(ReportAdvancedFields.Encounter) && (!string.IsNullOrEmpty(entry.EncounterName) || !string.IsNullOrEmpty(entry.EncounterType))
            || includeDetailed && !string.IsNullOrEmpty(entry.LegalityReportVerbose);
    }
}
