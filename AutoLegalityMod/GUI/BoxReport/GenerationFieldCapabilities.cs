using PKHeX.Core;

namespace AutoModPlugins.GUI;

/// <summary>Display applicability based on current storage/game mechanics, not origin generation.</summary>
public readonly record struct GenerationFieldCapabilities(bool Nature, bool Ability, bool Characteristic, bool ModernIV, bool ModernEV)
{
    public static GenerationFieldCapabilities Modern => new(true, true, true, true, true);

    internal static GenerationFieldCapabilities FromPokemon(PKM pk)
    {
        bool legacy = pk is GBPKM;
        // LGPE, PLA and Z-A retain transfer-related ability data but have no active ability mechanic.
        bool activeAbility = !legacy && pk is not (PB7 or PA8 or PA9) && pk.Ability >= 0;
        return new(!legacy, activeAbility, pk.Format >= 4, !legacy,
            !legacy && pk is not IAwakened && pk is not IGanbaru);
    }
}
