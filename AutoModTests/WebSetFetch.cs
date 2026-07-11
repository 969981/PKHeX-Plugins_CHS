using System;
using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using PKHeX.Core.Enhancements;
using Xunit;

namespace AutoModTests;

[Trait("Category", "LongRunning")]
public static class WebSetFetch
{
    [Theory]
    [InlineData(typeof(PK7), GameVersion.MN, (ushort)Species.Venusaur)]
    [InlineData(typeof(PK1), GameVersion.RD, (ushort)Species.Charizard)]
    [InlineData(typeof(PK3), GameVersion.E, (ushort)Species.Blastoise)]
    [InlineData(typeof(PK6), GameVersion.X, (ushort)Species.Venomoth)]
    /// <summary>
    /// Verifies that Smogon sets exist for the specified Pokémon and game configuration.
    /// 验证指定的宝可梦和游戏配置是否存在 Smogon 配置。
    /// </summary>
    /// <param name="t">The type of the PKM object (e.g., PK7). / PKM 对象的类型（如 PK7）。</param>
    /// <param name="game">The game version. / 游戏版本。</param>
    /// <param name="species">The species ID of the Pokémon. / 宝可梦的种类 ID。</param>
    /// <param name="form">The form ID of the Pokémon (optional). / 宝可梦的形态 ID（可选）。</param>
    public static void HasSmogonSets(Type t, GameVersion game, ushort species, byte form = 0)
    {
        var blank = EntityBlank.GetBlank(t);
        blank.Version = game;
        blank.Species = species;
        blank.Form = form;

        var smogon = new SmogonSetGenerator(blank);
        smogon.Valid.Should().BeTrue("Sets should exist for this setup");
        var count = smogon.Sets.Count;
        count.Should().BeGreaterThan(0, "At least one set should exist");
        smogon.SetConfig.Count.Should().Be(count, "Unparsed text should be captured and match result count");
        smogon.SetText.Count.Should().Be(count, "Reformatted text should be captured and match result count");
    }

    [Theory]
    [InlineData(
        "https://pokepast.es/73c130c81caab03e",
        "STING LIKE A BEE",
        (ushort)Species.Beedrill,
        (ushort)Species.Magearna
    )] // Beedrill, Magearna
    /// <summary>
    /// Verifies that sets can be fetched from a PokéPaste URL.
    /// 验证是否可以从 PokéPaste URL 获取配置。
    /// </summary>
    /// <param name="url">The PokéPaste URL. / PokéPaste URL 地址。</param>
    /// <param name="name">The expected title of the paste. / 期望的粘贴标题。</param>
    /// <param name="speciesPresent">The list of species IDs expected to be in the paste. / 期望在粘贴中出现的宝可梦种类 ID 列表。</param>
    public static void HasPokePasteSets(string url, string name, params ushort[] speciesPresent)
    {
        var tpi = new TeamPasteInfo(url);
        tpi.Source.Should().Be(TeamPasteInfo.PasteSource.PokePaste);
        tpi.VerifyContents(name, speciesPresent);
    }

    [Theory]
    [InlineData(
        "https://pastebin.com/0x7jJvB4",
        "Untitled",
        (ushort)Species.Miltank,
        (ushort)Species.Braviary
    )] // Miltank...Braviary
    /// <summary>
    /// Verifies that sets can be fetched from a Pastebin URL.
    /// 验证是否可以从 Pastebin URL 获取配置。
    /// </summary>
    /// <param name="url">The Pastebin URL. / Pastebin URL 地址。</param>
    /// <param name="name">The expected title of the paste. / 期望的粘贴标题。</param>
    /// <param name="speciesPresent">The list of species IDs expected to be in the paste. / 期望在粘贴中出现的宝可梦种类 ID 列表。</param>
    public static void HasPastebinSets(string url, string name, params ushort[] speciesPresent)
    {
        var tpi = new TeamPasteInfo(url);
        tpi.Source.Should().Be(TeamPasteInfo.PasteSource.Pastebin);
        tpi.VerifyContents(name, speciesPresent);
    }

    /// <summary>
    /// Helper method to verify the contents of a TeamPasteInfo object.
    /// 辅助方法，用于验证 TeamPasteInfo 对象的内容。
    /// </summary>
    /// <param name="tpi">The TeamPasteInfo object to verify. / 要验证的 TeamPasteInfo 对象。</param>
    /// <param name="name">The expected title of the paste. / 期望的粘贴标题。</param>
    /// <param name="speciesPresent">The list of species IDs expected to be in the paste. / 期望在粘贴中出现的宝可梦种类 ID 列表。</param>
    private static void VerifyContents(
        this TeamPasteInfo tpi,
        string name,
        ushort[] speciesPresent
    )
    {
        tpi.Valid.Should().BeTrue("Data should exist for this paste");
        tpi.Title.Should().Be(name, "Data should have a title present");

        var team = ShowdownUtil.ShowdownSets(tpi.Sets);
        var species = team.ConvertAll(s => s.Species);
        var hasAll = speciesPresent.All(species.Contains);
        hasAll.Should().BeTrue("Specific species are expected");
    }
}
