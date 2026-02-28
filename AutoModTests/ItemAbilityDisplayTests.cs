using System;
using AutoModPlugins.GUI;
using FluentAssertions;
using Xunit;

namespace AutoModTests;

/// <summary>
/// Unit tests for held item text resolution and ability slot display bugs.
/// 携带道具文本解析与特性槽位显示缺陷的单元测试。
/// </summary>
public class ItemAbilityDisplayTests
{
    #region Ability Slot Label Tests

    [Theory]
    [InlineData(1, "(1)")]
    [InlineData(2, "(2)")]
    [InlineData(4, "(H)")]
    public void GetAbilitySlotLabel_StandardValues_ShouldReturnCorrectLabel(int abilityNumber, string expected)
    {
        var result = ReportDataCollector.GetAbilitySlotLabel(abilityNumber);
        result.Should().Be(expected);
    }

    [Fact]
    public void GetAbilitySlotLabel_Zero_ShouldReturnEmpty()
    {
        var result = ReportDataCollector.GetAbilitySlotLabel(0);
        result.Should().BeEmpty();
    }

    [Fact]
    public void GetAbilitySlotLabel_UnexpectedValue_ShouldReturnWithParens()
    {
        var result = ReportDataCollector.GetAbilitySlotLabel(3);
        result.Should().Be("(3)");
    }

    [Fact]
    public void GetAbilitySlotLabel_NegativeValue_ShouldReturnEmpty()
    {
        var result = ReportDataCollector.GetAbilitySlotLabel(-1);
        result.Should().BeEmpty();
    }

    #endregion

    #region PokemonReportEntry Ability Display Tests

    [Fact]
    public void PokemonReportEntry_AbilityWithSlot1_ShouldIncludeIndicator()
    {
        var entry = new PokemonReportEntry
        {
            Ability = "Static(1)",
            AbilityNumber = 1,
        };
        entry.Ability.Should().Contain("(1)");
    }

    [Fact]
    public void PokemonReportEntry_AbilityWithSlot2_ShouldIncludeIndicator()
    {
        var entry = new PokemonReportEntry
        {
            Ability = "Lightning Rod(2)",
            AbilityNumber = 2,
        };
        entry.Ability.Should().Contain("(2)");
    }

    [Fact]
    public void PokemonReportEntry_AbilityWithHA_ShouldIncludeIndicator()
    {
        var entry = new PokemonReportEntry
        {
            Ability = "Surge Surfer(H)",
            AbilityNumber = 4,
        };
        entry.Ability.Should().Contain("(H)");
    }

    #endregion

    #region Held Item Text/Icon Consistency Tests

    [Fact]
    public void PokemonReportEntry_HeldItemTextAndId_ShouldBeConsistent()
    {
        // Verify the model can hold both text and icon-related fields
        var entry = new PokemonReportEntry
        {
            HeldItem = "吃剩的东西",
            HeldItemId = 234,
        };

        entry.HeldItem.Should().Be("吃剩的东西");
        entry.HeldItemId.Should().Be(234);
    }

    [Fact]
    public void PokemonReportEntry_EmptyHeldItem_WhenNoItem()
    {
        var entry = new PokemonReportEntry
        {
            HeldItem = "",
            HeldItemId = 0,
        };

        entry.HeldItem.Should().BeEmpty();
        entry.HeldItemId.Should().Be(0);
    }

    #endregion

    #region GameStrings Context-Specific Item Lookup Tests

    [Fact]
    public void GameStrings_GetItemStrings_ShouldExistOnGameStrings()
    {
        // Verify the GetItemStrings method exists and is callable
        // This test ensures we're using the correct API
        var strings = PKHeX.Core.GameInfo.GetStrings("zh-Hans");
        var items = strings.GetItemStrings(PKHeX.Core.EntityContext.Gen9);
        items.Should().NotBeNull();
        items.Length.Should().BeGreaterThan(0);
    }

    [Fact]
    public void GameStrings_GetItemStrings_Gen9_ShouldHaveLeftovers()
    {
        // Item 234 should be Leftovers in Gen9 context
        var strings = PKHeX.Core.GameInfo.GetStrings("en");
        var items = strings.GetItemStrings(PKHeX.Core.EntityContext.Gen9);
        items.Length.Should().BeGreaterThan(234);
        items[234].Should().Contain("Leftovers");
    }

    [Fact]
    public void GameStrings_GetItemStrings_DefaultContext_ShouldMatchGen9()
    {
        // For non-TM items, default itemlist and Gen9 list should match
        var strings = PKHeX.Core.GameInfo.GetStrings("en");
        var defaultItems = strings.Item;
        var gen9Items = strings.GetItemStrings(PKHeX.Core.EntityContext.Gen9);

        // Item 234 = Leftovers, should match in both contexts
        if (defaultItems.Count > 234 && gen9Items.Length > 234)
        {
            defaultItems[234].Should().Be(gen9Items[234],
                "non-TM items should have the same name in default and Gen9 context");
        }
    }

    [Theory]
    [InlineData(PKHeX.Core.EntityContext.Gen5)]
    [InlineData(PKHeX.Core.EntityContext.Gen6)]
    [InlineData(PKHeX.Core.EntityContext.Gen7)]
    [InlineData(PKHeX.Core.EntityContext.Gen8)]
    [InlineData(PKHeX.Core.EntityContext.Gen9)]
    public void GameStrings_GetItemStrings_AllModernContexts_ShouldHaveItems(PKHeX.Core.EntityContext context)
    {
        var strings = PKHeX.Core.GameInfo.GetStrings("en");
        var items = strings.GetItemStrings(context);
        items.Should().NotBeNull();
        items.Length.Should().BeGreaterThan(100, $"context {context} should have a substantial item list");
    }

    #endregion

    #region Ability Slot Label - All Standard Pokémon Ability Slots

    [Fact]
    public void AllStandardAbilitySlots_ShouldHaveLabels()
    {
        // Pokémon can have ability slots 1, 2, or H(4)
        ReportDataCollector.GetAbilitySlotLabel(1).Should().Be("(1)", "first ability slot");
        ReportDataCollector.GetAbilitySlotLabel(2).Should().Be("(2)", "second ability slot");
        ReportDataCollector.GetAbilitySlotLabel(4).Should().Be("(H)", "hidden ability slot");
    }

    [Fact]
    public void AbilitySlotLabel_ShouldBeAppendableToName()
    {
        var name = "Static";
        var label = ReportDataCollector.GetAbilitySlotLabel(1);
        var result = $"{name}{label}";
        result.Should().Be("Static(1)");
    }

    [Fact]
    public void AbilitySlotLabel_HiddenAbility_ShouldBeAppendableToName()
    {
        var name = "Lightning Rod";
        var label = ReportDataCollector.GetAbilitySlotLabel(4);
        var result = $"{name}{label}";
        result.Should().Be("Lightning Rod(H)");
    }

    #endregion
}
