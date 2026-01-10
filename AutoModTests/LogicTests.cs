using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;
using static PKHeX.Core.Species;

namespace AutoModTests;

public static class LogicTests
{
    [Theory]
    [InlineData(Pikachu, 1)]
    /// <summary>
    /// Tests if a specific Pokémon species and form is shiny locked.
    /// 测试特定的宝可梦种类和形态是否被锁闪。
    /// </summary>
    /// <param name="species">The species to check. / 要检查的宝可梦种类。</param>
    /// <param name="form">The form to check. / 要检查的形态。</param>
    /// <param name="locked">Expected result (true if locked, false otherwise). / 预期结果（如果被锁则为 true，否则为 false）。</param>
    public static void TestShinyLockInfo(Species species, byte form, bool locked = true)
    {
        var result = SimpleEdits.IsShinyLockedSpeciesForm((ushort)species, form);
        result.Should().Be(locked);
    }
}
