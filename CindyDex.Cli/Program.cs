using System;
using System.IO;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

if (args.Length != 2 || !int.TryParse(args[0], out var generation) || generation < 3 || generation > 7)
{
    Console.Error.WriteLine("Usage: CindyDex.Cli <generation 3-7> <new output directory>");
    return 2;
}
if (Directory.Exists(args[1]) && Directory.GetFileSystemEntries(args[1]).Length != 0)
{
    Console.Error.WriteLine("Output directory must be empty.");
    return 2;
}
EncounterEvent.RefreshMGDB();
RibbonStrings.ResetDictionary(GameInfo.Strings.ribbons);
CindyDexExporter.Run(args[1], generation);
Console.WriteLine("Export ended; inspect manifest.tsv for gaps and fallback entries.");
return 0;
