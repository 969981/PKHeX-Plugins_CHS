using System.Linq;

namespace PKHeX.Core.AutoMod;

/// <summary>Structured, read-only evidence for repair characterization; not proof of capture history.</summary>
internal sealed record RepairEncounterDiagnostic(
    string OriginClass, string MatchType, string OriginalType, string Version, string Context,
    bool Parsed, bool Fateful, bool IsEgg, bool WasEgg, bool HasTracker,
    ushort MetLocation, byte MetLevel, ushort EggLocation, string[] InvalidCodes,
    bool FixedTrainer = false, string? EncounterVersion = null, ushort EncounterSpecies = 0)
{
    internal static RepairEncounterDiagnostic Capture(PKM source, LegalityAnalysis analysis)
    {
        bool gift = source.FatefulEncounter || analysis.EncounterOriginal is MysteryGift;
        bool native = source.Version.IsValidSavedVersion() && source.Context == source.Version.Context;
        bool tracker = source is IHomeTrack { HasTracker: true };
        string origin = gift ? "GiftOrFateful" : source.IsEgg ? "UnhatchedEgg" :
            !native || tracker ? "NonNativeOrTracked" : source.WasEgg ? "NativeHatched" :
            analysis.EncounterMatch is EncounterInvalid ? "Unmatched" : "NativeOther";
        return new(origin, analysis.EncounterMatch.GetType().Name, analysis.EncounterOriginal.GetType().Name,
            source.Version.ToString(), source.Context.ToString(), analysis.Parsed, source.FatefulEncounter,
            source.IsEgg, source.WasEgg, tracker, source.MetLocation, source.MetLevel, source.EggLocation,
            analysis.Results.Where(z => !z.Valid).Select(z => z.Result.ToString()).Distinct().OrderBy(z => z).ToArray(),
            analysis.EncounterOriginal is IFixedTrainer { IsFixedTrainer: true },
            analysis.EncounterOriginal.Version.ToString(), analysis.EncounterOriginal.Species);
    }
}
