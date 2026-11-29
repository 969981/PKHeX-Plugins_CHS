using System;
using System.IO;

namespace PKHeX.Core.Injection;

// Existing ZA layout constants; flag semantics still require device verification.
public static class GameSlotLayout
{
    public const int ZAPokemonSize = 344;
    public const int ZAWritePayloadSize = 345;
    public const int ZARamStride = 408;
    public static bool IsZA(LiveHeXVersion version) => version is >= LiveHeXVersion.ZA_v101 and <= LiveHeXVersion.ZA_v202;
    public static int GetWritePayloadSize(LiveHeXVersion version) => IsZA(version) ? ZAWritePayloadSize : RamOffsets.GetSlotSize(version);
    public static void ValidateBoxPayload(LiveHeXVersion version, int length)
    {
        int expected = checked(RamOffsets.GetSlotCount(version) * RamOffsets.GetSlotSize(version));
        if (length != expected) throw new InvalidDataException($"Box payload length {length}; expected {expected}.");
    }
}
