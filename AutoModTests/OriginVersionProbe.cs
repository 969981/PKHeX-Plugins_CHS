using System;
using System.Collections.Generic;
using System.Linq;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModTests;

/// <summary>Read-only synthetic-fixture audit, restricted to same-context versions.
/// Compatible candidates do not establish the original historical version.</summary>
internal sealed record OriginVersionProbe(int Attempted, string[] CompatibleVersions)
{
    internal static OriginVersionProbe Inspect(PKM source)
    {
        if (source.Version.IsValidSavedVersion() || source.Format < 3 ||
            source.IsEgg || source.Species == 0 || source is IHomeTrack { HasTracker: true })
            return new(0, []);

        var compatible = new List<string>();
        int attempted = 0;
        foreach (var version in Enum.GetValues<GameVersion>().Distinct())
        {
            if (!version.IsValidSavedVersion() || version.Context != source.Context)
                continue;
            var candidate = RepairEntityClone.CopyDecoded(source);
            candidate.Version = version;
            if (candidate.Version != version) continue;
            attempted++;
            candidate.RefreshChecksum();
            if (new LegalityAnalysis(candidate).Valid)
                compatible.Add(version.ToString());
        }
        return new(attempted, compatible.ToArray());
    }
}
