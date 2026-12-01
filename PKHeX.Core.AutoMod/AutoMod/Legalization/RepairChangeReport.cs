using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PKHeX.Core.AutoMod;

public sealed record RepairChange(string Field, string Before, string After, bool Identity);
public sealed record RepairByteChange(string Buffer, int BeforeLength, int AfterLength, int ChangedByteCount);

/// <summary>Observed differences only; not proof of which input field was historically wrong.</summary>
public sealed record RepairChangeReport(RepairChange[] Fields, RepairByteChange[] Buffers)
{
    public bool IdentityChanged => Fields.Any(z => z.Identity);

    public static RepairChangeReport Compare(PKM before, PKM after)
    {
        var left = Capture(before);
        var right = Capture(after);
        var changes = new List<RepairChange>();
        foreach (var (name, value) in left)
        {
            var next = right[name];
            if (value.Text != next.Text)
                changes.Add(new(name, value.Text, next.Text, value.Identity));
        }
        var buffers = new List<RepairByteChange>();
        void CompareBuffer(string name, ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
        {
            int count = Math.Abs(a.Length - b.Length);
            for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
                if (a[i] != b[i]) count++;
            if (count != 0) buffers.Add(new(name, a.Length, b.Length, count));
        }
        CompareBuffer("Data", before.Data, after.Data);
        CompareBuffer("NicknameTrash", before.NicknameTrash, after.NicknameTrash);
        CompareBuffer("OriginalTrainerTrash", before.OriginalTrainerTrash, after.OriginalTrainerTrash);
        CompareBuffer("HandlingTrainerTrash", before.HandlingTrainerTrash, after.HandlingTrainerTrash);
        return new(changes.ToArray(), buffers.ToArray());
    }

    private static Dictionary<string, (string Text, bool Identity)> Capture(PKM pk)
    {
        var fields = new Dictionary<string, (string, bool)>(StringComparer.Ordinal);
        void Add(string name, object? value, bool identity = false) =>
            fields.Add(name, (Convert.ToString(value, CultureInfo.InvariantCulture) ?? "", identity));
        Add("Type", pk.GetType().Name, true);
        Add("Species", pk.Species, true); Add("Form", pk.Form, true);
        Add("Version", pk.Version, true);
        Add("PID", pk.PID.ToString("X8"), true); Add("EC", pk.EncryptionConstant.ToString("X8"), true);
        Add("TrainerID", pk.ID32, true); Add("OT", pk.OriginalTrainerName, true); Add("OTGender", pk.OriginalTrainerGender, true);
        Add("HT", pk.HandlingTrainerName); Add("Handler", pk.CurrentHandler);
        Add("Language", pk.Language, true); Add("Nickname", pk.Nickname); Add("IsNicknamed", pk.IsNicknamed);
        Add("Shiny", pk.IsShiny, true); Add("Egg", pk.IsEgg, true); Add("WasEgg", pk.WasEgg, true);
        Add("Fateful", pk.FatefulEncounter, true); Add("Gender", pk.Gender, true); Add("Nature", pk.Nature);
        Add("Ability", pk.Ability); Add("AbilityNumber", pk.AbilityNumber); Add("Ball", pk.Ball, true);
        Add("Level", pk.CurrentLevel); Add("EXP", pk.EXP); Add("HeldItem", pk.HeldItem);
        Add("MetLocation", pk.MetLocation, true); Add("MetLevel", pk.MetLevel, true); Add("MetDate", pk.MetDate, true);
        Add("EggLocation", pk.EggLocation, true); Add("EggMetDate", pk.EggMetDate, true);
        Add("Tracker", pk is IHomeTrack track ? track.Tracker : null, true);
        Add("IVs", string.Join(",", new[] { pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPE, pk.IV_SPA, pk.IV_SPD }));
        Add("EVs", string.Join(",", new[] { pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPE, pk.EV_SPA, pk.EV_SPD }));
        Add("Moves", string.Join(",", new[] { pk.Move1, pk.Move2, pk.Move3, pk.Move4 }));
        Add("PP", string.Join(",", new[] { pk.Move1_PP, pk.Move2_PP, pk.Move3_PP, pk.Move4_PP }));
        Add("PPUps", string.Join(",", new[] { pk.Move1_PPUps, pk.Move2_PPUps, pk.Move3_PPUps, pk.Move4_PPUps }));
        Add("RelearnMoves", string.Join(",", new[] { pk.RelearnMove1, pk.RelearnMove2, pk.RelearnMove3, pk.RelearnMove4 }));
        Add("ChecksumValid", pk.ChecksumValid);
        return fields;
    }
}
