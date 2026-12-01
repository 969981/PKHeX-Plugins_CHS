using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PKHeX.Core;

namespace AutoModTests;

internal sealed record RepairFieldChange(string Name, string Before, string After);
internal sealed record RepairBufferChange(string Name, int BeforeLength, int AfterLength, int[] ChangedOffsets);
internal sealed record RepairDelta(RepairFieldChange[] Fields, string[] IdentityFields, RepairBufferChange[] Buffers);

/// <summary>Attribute-level comparison to observed injected changes, not an assertion of historical provenance.</summary>
internal sealed record RepairCollateral(string[] TargetFields, string[] NonTargetFields, string[] NonTargetIdentityFields)
{
    internal static RepairCollateral Compare(RepairDelta injected, RepairDelta actual)
    {
        var target = injected.Fields.Where(z => z.Name != "ChecksumValid")
            .Select(z => z.Name).ToHashSet(StringComparer.Ordinal);
        // Checksum refresh is expected maintenance, not a semantic change.
        var collateral = actual.Fields.Where(z => z.Name != "ChecksumValid" && !target.Contains(z.Name))
            .Select(z => z.Name).ToArray();
        return new(target.OrderBy(z => z, StringComparer.Ordinal).ToArray(), collateral,
            actual.IdentityFields.Where(z => !target.Contains(z)).ToArray());
    }
}

/// <summary>Read-only audit of synthetic fixture repair. Field changes and raw changes are independent evidence.</summary>
internal sealed class RepairSnapshot
{
    private readonly Dictionary<string, string> fields = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> buffers = new(StringComparer.Ordinal);
    private static readonly HashSet<string> Identity = new(StringComparer.Ordinal)
    {
        "Type", "Species", "Form", "Version", "PID", "EC", "TrainerID", "OT", "OTGender",
        "Language", "Shiny", "Egg", "WasEgg", "Fateful", "Gender", "MetLocation", "MetLevel",
        "MetDate", "EggLocation", "EggMetDate", "Tracker", "Ball"
    };

    internal static RepairSnapshot Capture(PKM pk)
    {
        var result = new RepairSnapshot();
        void Add(string name, object? value) => result.fields.Add(name, Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
        Add("Type", pk.GetType().Name); Add("Species", pk.Species); Add("Form", pk.Form);
        Add("Version", pk.Version); Add("PID", pk.PID); Add("EC", pk.EncryptionConstant);
        Add("TrainerID", pk.ID32); Add("OT", pk.OriginalTrainerName); Add("OTGender", pk.OriginalTrainerGender);
        Add("HT", pk.HandlingTrainerName); Add("Handler", pk.CurrentHandler);
        Add("Language", pk.Language); Add("Nickname", pk.Nickname); Add("IsNicknamed", pk.IsNicknamed);
        Add("Shiny", pk.IsShiny); Add("Egg", pk.IsEgg); Add("WasEgg", pk.WasEgg);
        Add("Fateful", pk.FatefulEncounter); Add("Gender", pk.Gender); Add("Nature", pk.Nature);
        Add("Ability", pk.Ability); Add("AbilityNumber", pk.AbilityNumber); Add("Ball", pk.Ball);
        Add("Level", pk.CurrentLevel); Add("EXP", pk.EXP); Add("HeldItem", pk.HeldItem);
        Add("MetLocation", pk.MetLocation); Add("MetLevel", pk.MetLevel); Add("MetDate", pk.MetDate);
        Add("EggLocation", pk.EggLocation); Add("EggMetDate", pk.EggMetDate);
        Add("Tracker", pk is IHomeTrack track ? track.Tracker : null);
        Add("IVs", string.Join(",", new[] { pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPE, pk.IV_SPA, pk.IV_SPD }));
        Add("EVs", string.Join(",", new[] { pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPE, pk.EV_SPA, pk.EV_SPD }));
        Add("Moves", string.Join(",", new[] { pk.Move1, pk.Move2, pk.Move3, pk.Move4 }));
        Add("PP", string.Join(",", new[] { pk.Move1_PP, pk.Move2_PP, pk.Move3_PP, pk.Move4_PP }));
        Add("PPUps", string.Join(",", new[] { pk.Move1_PPUps, pk.Move2_PPUps, pk.Move3_PPUps, pk.Move4_PPUps }));
        Add("RelearnMoves", string.Join(",", new[] { pk.RelearnMove1, pk.RelearnMove2, pk.RelearnMove3, pk.RelearnMove4 }));
        Add("ChecksumValid", pk.ChecksumValid);
        result.buffers.Add("Data", pk.Data.ToArray());
        result.buffers.Add("NicknameTrash", pk.NicknameTrash.ToArray());
        result.buffers.Add("OriginalTrainerTrash", pk.OriginalTrainerTrash.ToArray());
        result.buffers.Add("HandlingTrainerTrash", pk.HandlingTrainerTrash.ToArray());
        return result;
    }

    internal RepairDelta Diff(RepairSnapshot other)
    {
        var changed = fields.Where(pair => pair.Value != other.fields[pair.Key])
            .Select(pair => new RepairFieldChange(pair.Key, pair.Value, other.fields[pair.Key])).ToArray();
        var raw = new List<RepairBufferChange>();
        foreach (var (name, before) in buffers)
        {
            var after = other.buffers[name];
            var offsets = new List<int>();
            for (int i = 0; i < Math.Max(before.Length, after.Length); i++)
                if (i >= before.Length || i >= after.Length || before[i] != after[i])
                    offsets.Add(i);
            if (offsets.Count != 0)
                raw.Add(new(name, before.Length, after.Length, offsets.ToArray()));
        }
        return new(changed, changed.Where(z => Identity.Contains(z.Name)).Select(z => z.Name).ToArray(), raw.ToArray());
    }
}
