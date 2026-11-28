using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using PKHeX.Core.Enhancements;
using Xunit;

namespace AutoModTests;

public static class ShowdownImportRegressionTests
{
    static ShowdownImportRegressionTests() => TestUtil.InitializePKHeXEnvironment();

    [Fact]
    public static void ImportSupport_ShouldIgnoreLeadingBlankLines()
    {
        const string source = @"
Tinkaton @ Leftovers
Ability: Mold Breaker
Adamant Nature
- Gigaton Hammer";

        var spanSet = ShowdownImportSupport.ParseSet(source);
        spanSet.Species.Should().Be((ushort)Species.Tinkaton);
        spanSet.InvalidLines.Should().BeEmpty();

        var lineSet = ShowdownImportSupport.ParseSet(source.Replace("\r\n", "\n").Split('\n'));
        lineSet.Species.Should().Be((ushort)Species.Tinkaton);
        lineSet.InvalidLines.Should().BeEmpty();

        var sets = ShowdownUtil.ShowdownSets(source);
        sets.Should().ContainSingle().Which.Species.Should().Be((ushort)Species.Tinkaton);
    }

    // The immutable fallback Core does not recognize Jumbo in old contexts.
    // Assert the CHS import boundary, which must recover the intended form.
    [Theory]
    [InlineData("Pumpkaboo", "Medium", 7, 0)]
    [InlineData("Pumpkaboo", "Average", 7, 0)]
    [InlineData("Pumpkaboo", "Small", 7, 1)]
    [InlineData("Pumpkaboo", "Large", 7, 2)]
    [InlineData("Pumpkaboo", "Jumbo", 7, 3)]
    [InlineData("Gourgeist", "Jumbo", 6, 3)]
    [InlineData("Gourgeist", "Super", 6, 3)]
    public static void RegenTemplate_ShouldParseModernPumpkabooSizeNamesInLegacyContexts(string species, string size, byte generation, byte expected)
    {
        var set = new ShowdownSet($"{species}-{size}\nDynamax Level: 10");
        var regen = new RegenTemplate(set, generation);
        regen.Species.Should().Be((ushort)System.Enum.Parse<Species>(species));
        regen.Form.Should().Be(expected);
    }

    [Fact]
    public static void MutateLanguage_ShouldKeepJapaneseGen1TrainerDataValid()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.BU) { OT = "ALM" };

        var mutated = trainer.MutateLanguage(LanguageID.Japanese, GameVersion.BU);

        mutated.Version.Should().Be(GameVersion.BU);
        mutated.OT.Should().Be(TrainerName.GameFreakJPN);
    }

    [Fact]
    public static void GetLegalFromSet_ShouldClearInvalidSuggestedMovesWhenSomeMovesAreRequested()
    {
        const string source = """
Metapod (F)
Ability: Shed Skin
Level: 10
Modest Nature
IVs: 28 HP / 21 Atk / 15 Def / 1 SpA / 1 SpD / 29 Spe
Ball: Master Ball
.Version=44
~=Location=122
~=Version=SWSH
- Harden
""";

        var sav = BlankSaveFile.Get(GameVersion.SW, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        var result = sav.GetLegalFromSet(new RegenTemplate(new ShowdownSet(source), sav.Generation));
        result.Status.Should().Be(LegalizationResult.Regenerated);
        new LegalityAnalysis(result.Created).Valid.Should().BeTrue();
        result.Created.Move1.Should().Be((ushort)Move.Harden);
    }

    [Fact]
    public static void GetLegalFromSet_ShouldExpandCombinedHGSSVersionFilter()
    {
        const string source = """
Charmander (M)
Ability: Blaze
Level: 40
Hardy Nature
~=Version=HGSS
.Version=7
""";

        var sav = BlankSaveFile.Get(GameVersion.US, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        var result = sav.GetLegalFromSet(new RegenTemplate(new ShowdownSet(source), sav.Generation));

        result.Status.Should().Be(LegalizationResult.Regenerated);
        new LegalityAnalysis(result.Created).Valid.Should().BeTrue();
        result.Created.Species.Should().Be((ushort)Species.Charmander);
        result.Created.Version.Should().BeOneOf(GameVersion.HG, GameVersion.SS);
    }

    [Fact]
    public static void RegenTemplate_ShouldConsumeSupportedBatchExtensionLines()
    {
        const string source = """
Aerodactyl (M)
Ball: Dream Ball
Language: ChineseT
.MetDate=20180322
.RibbonMarkRare=true
IVs: 10 HP / 25 Atk / 16 Def / 12 SpA / 7 SpD / 29 Spe
Adamant Nature
.Moves=$suggest
""";

        var set = new ShowdownSet(source);
        set.InvalidLines.Should().NotBeEmpty("ShowdownSet initially treats PKHeX extension lines as unknown tokens");

        var regen = new RegenTemplate(set, 8);

        GetBlockingInvalidLines(set).Should().BeEmpty("RegenTemplate should consume supported PKHeX batch extension lines");
        regen.Regen.TryGetBatchValue("MetDate", out var metDate).Should().BeTrue();
        metDate.Should().Be("20180322");
        regen.Regen.TryGetBatchValue("RibbonMarkRare", out var rareMark).Should().BeTrue();
        rareMark.Should().Be("true");
        regen.Regen.TryGetBatchValue("Moves", out var moves).Should().BeTrue();
        moves.Should().Be("$suggest");
    }

    [Fact]
    public static void ImportToExisting_ShouldAcceptMultipleShowdownSetsWithBatchExtensions()
    {
        const string source = """
Pikachu (M)
Language: ChineseT
.MetDate=20240118
.CurrentFriendship=200
.Moves=$suggest

Eevee (F)
Language: ChineseT
.Scale=0
.Moves=$suggest
""";

        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        TrainerSettings.Register(sav);
        RecentTrainerCache.SetRecentTrainer(sav);

        var sets = ShowdownUtil.ShowdownSets(source);
        sets.Should().HaveCount(2);

        var result = sav.ImportToExisting(sets, sav.BoxData, out var invalid, out var timeout, overwrite: true);

        result.Should().Be(AutoModErrorCode.None);
        invalid.Should().BeEmpty();
        timeout.Should().BeEmpty();
    }

    [Fact]
    public static void ImportToExisting_ShouldSkipFailedSetsInsteadOfWritingIllegalPokemon()
    {
        const string source = """
Pikachu (M)
Language: ChineseT
.Moves=$suggest

Furret (F)
Language: ChineseT
.Moves=$suggest
""";

        var sav = BlankSaveFile.Get(GameVersion.SW, "ALM");
        TrainerSettings.Register(sav);
        RecentTrainerCache.SetRecentTrainer(sav);
        var originalPriority = APILegality.GameVersionPriority;
        var originalOrder = APILegality.PriorityOrder.ToArray();

        try
        {
            APILegality.GameVersionPriority = GameVersionPriorityType.NativeOnly;

            var sets = ShowdownUtil.ShowdownSets(source);
            sets.Should().HaveCount(2);

            var result = sav.ImportToExisting(sets, sav.BoxData, out var invalid, out var timeout, overwrite: true);

            result.Should().Be(AutoModErrorCode.None);
            invalid.Should().HaveCount(1);
            timeout.Should().BeEmpty();
            sav.BoxData[0].Species.Should().Be((ushort)Species.Pikachu);
            sav.BoxData[1].Species.Should().Be(0, "failed sets should be skipped instead of being written as illegal placeholders");
        }
        finally
        {
            APILegality.GameVersionPriority = originalPriority;
            APILegality.PriorityOrder = [.. originalOrder];
        }
    }

    [Fact]
    public static void Prepare_ShouldReportRemainingUnsupportedLinesPerSet()
    {
        const string source = """
Pikachu
This line is not valid showdown or batch syntax
""";

        var sets = ShowdownUtil.ShowdownSets(source);
        var preparation = ShowdownImportSupport.Prepare(sets, 9);

        preparation.Regens.Should().HaveCount(1);
        preparation.Issues.Should().ContainSingle();
        preparation.Issues[0].Summary.Should().Contain("Pikachu");
        preparation.Issues[0].Errors.Should().ContainSingle(x => x.Value == "This line is not valid showdown or batch syntax");
    }

    private static BattleTemplateParseError[] GetBlockingInvalidLines(ShowdownSet set) =>
        [.. set.InvalidLines.Where(z => z.Type != BattleTemplateParseErrorType.HiddenPowerIncompatibleIVs)];
}
