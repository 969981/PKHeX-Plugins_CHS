using System.Collections.Generic;

namespace PKHeX.Core.AutoMod;

/// <summary>Internal immutable trainer snapshot. Only field names, not trainer values, enter the diagnostic result.</summary>
internal sealed record RepairTrainerState(uint ID32, string OT, byte OTGender, int Language, string HT, byte Handler)
{
    internal static RepairTrainerState Capture(PKM pk) =>
        new(pk.ID32, pk.OriginalTrainerName, pk.OriginalTrainerGender, pk.Language, pk.HandlingTrainerName, pk.CurrentHandler);

    internal string[] ChangesTo(RepairTrainerState other)
    {
        var fields = new List<string>(6);
        if (ID32 != other.ID32) fields.Add("TrainerID");
        if (OT != other.OT) fields.Add("OT");
        if (OTGender != other.OTGender) fields.Add("OTGender");
        if (Language != other.Language) fields.Add("Language");
        if (HT != other.HT) fields.Add("HT");
        if (Handler != other.Handler) fields.Add("Handler");
        return fields.ToArray();
    }
}

internal sealed record RepairTrainerTransition(string[] GenerationChanges, string[] FinalizationChanges, bool FinalValid)
{
    internal static RepairTrainerTransition Compare(RepairTrainerState source, RepairTrainerState generated,
        RepairTrainerState finalized, bool finalValid) =>
        new(source.ChangesTo(generated), generated.ChangesTo(finalized), finalValid);
}
