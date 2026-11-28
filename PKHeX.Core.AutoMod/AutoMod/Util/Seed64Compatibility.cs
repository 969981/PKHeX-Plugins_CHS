using System;
using System.Reflection;

namespace PKHeX.Core.AutoMod;

/// <summary>Supports the July fallback DLL and newer trainer-aware PKHeX.Core without changing their ABI.</summary>
public static class Seed64Compatibility
{
    private const string MethodName = "GenerateSeed64";
    private static readonly MethodInfo? TrainerAware = typeof(IGenerateSeed64).GetMethod(MethodName, [typeof(PKM), typeof(ITrainerInfo), typeof(ulong)]);
    private static readonly MethodInfo? Legacy = typeof(IGenerateSeed64).GetMethod(MethodName, [typeof(PKM), typeof(ulong)]);

    public static bool IsSupported => TrainerAware is not null || Legacy is not null;

    public static void Generate(IGenerateSeed64 encounter, PKM pokemon, ITrainerInfo trainer, ulong seed)
    {
        if (TrainerAware is not null)
        {
            TrainerAware.CreateDelegate<Action<PKM, ITrainerInfo, ulong>>(encounter)(pokemon, trainer, seed);
            return;
        }

        if (Legacy is not null)
        {
            Legacy.CreateDelegate<Action<PKM, ulong>>(encounter)(pokemon, seed);
            return;
        }

        throw new NotSupportedException("The installed PKHeX.Core has no supported GenerateSeed64 signature.");
    }
}
