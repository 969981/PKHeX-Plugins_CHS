using System;
using System.IO;
using System.Linq;
using System.Reflection;
using FluentAssertions;
using PKHeX.Core;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

/// <summary>
/// Tests for 7-Star Tera Raid Encounters (Mightiest Mark).
/// 7星太晶团体战遭遇 (最强之证) 的测试。
/// dotnet test AutoModTests/AutoModTests.csproj --filter "FullyQualifiedName~MightiestEncounterTests"
/// </summary>
public class MightiestEncounterTests
{
    private readonly ITestOutputHelper _output;

    public MightiestEncounterTests(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>
    /// Retrieves the internal EncounterMight9[] array via reflection.
    /// 通过反射获取内部的 EncounterMight9[] 数组。
    /// </summary>
    private static object[] GetMightiestEncounters()
    {
        // Get the PKHeX.Core assembly
        var assembly = typeof(PK9).Assembly;

        // Get the internal Encounters9 class
        var encountersType = assembly.GetType("PKHeX.Core.Encounters9");
        encountersType.Should().NotBeNull("PKHeX.Core.Encounters9 class should exist");

        // Get the internal 'Might' static field
        var mightField = encountersType!.GetField("Might", BindingFlags.NonPublic | BindingFlags.Static);
        mightField.Should().NotBeNull("Encounters9.Might field should exist");

        // Get the array value
        var encounters = mightField!.GetValue(null) as Array;
        encounters.Should().NotBeNull("Encounters9.Might should return an array");

        return encounters!.Cast<object>().ToArray();
    }

    /// <summary>
    /// Test: Verify all Mightiest encounters can be retrieved and are not empty.
    /// 测试：验证所有最强遭遇可以被获取且不为空。
    /// </summary>
    [Fact]
    public void MightiestEncounters_ShouldExist()
    {
        var encounters = GetMightiestEncounters();
        encounters.Should().NotBeEmpty("there should be at least one 7-Star encounter defined");

        _output.WriteLine($"Found {encounters.Length} Mightiest Encounters.");
    }

    /// <summary>
    /// Test: Verify that all Mightiest encounters have expected Level 100 and RibbonMarkMightiest.
    /// 测试：验证所有最强遭遇的等级为 100 级并带有最强之证。
    /// </summary>
    [Fact]
    public void MightiestEncounters_ShouldHaveCorrectProperties()
    {
        var encounters = GetMightiestEncounters();

        foreach (var enc in encounters)
        {
            var type = enc.GetType();

            // Get Species
            var speciesProp = type.GetProperty("Species");
            speciesProp.Should().NotBeNull();
            var species = (ushort)speciesProp!.GetValue(enc)!;

            // Get Level
            var levelProp = type.GetProperty("Level");
            levelProp.Should().NotBeNull();
            var level = (byte)levelProp!.GetValue(enc)!;

            level.Should().Be(100, $"Species {species} should be Level 100 for 7-Star raids");

            var speciesName = SpeciesName.GetSpeciesName(species, (int)LanguageID.English);
            _output.WriteLine($"Verified: {speciesName} (Level {level})");
        }
    }

    /// <summary>
    /// Test: Generate all Mightiest PK9 files and save them to disk.
    /// 测试：生成所有最强 PK9 文件并保存到磁盘。
    /// </summary>
    [Fact]
    public void GenerateAllMightiestPK9s()
    {
        var encounters = GetMightiestEncounters();

        // Output directory
        var outputDir = Path.Combine(AppContext.BaseDirectory, "TestResults", "Mightiest");
        Directory.CreateDirectory(outputDir);

        // Create a simple trainer info for SV
        var trainerInfo = new SimpleTrainerInfo(GameVersion.SV)
        {
            OT = "Mightiest",
            Gender = 0,
            Language = (byte)LanguageID.English,
            TID16 = 12345,
            SID16 = 54321,
        };

        int count = 0;
        foreach (var enc in encounters)
        {
            var type = enc.GetType();

            // Get Species for naming
            var speciesProp = type.GetProperty("Species");
            var species = (ushort)speciesProp!.GetValue(enc)!;
            var speciesName = SpeciesName.GetSpeciesName(species, (int)LanguageID.English);

            // Get Form for naming
            var formProp = type.GetProperty("Form");
            var form = formProp != null ? (byte)formProp.GetValue(enc)! : (byte)0;

            // Call ConvertToPKM method
            var convertMethod = type.GetMethod("ConvertToPKM", new[] { typeof(ITrainerInfo), typeof(EncounterCriteria) });
            convertMethod.Should().NotBeNull($"ConvertToPKM should exist on {type.Name}");

            var pk = convertMethod!.Invoke(enc, new object[] { trainerInfo, EncounterCriteria.Unrestricted }) as PK9;
            pk.Should().NotBeNull($"ConvertToPKM should return a PK9 for {speciesName}");

            // Validate key properties
            pk!.Species.Should().Be(species);
            pk.CurrentLevel.Should().Be(100);
            pk.RibbonMarkMightiest.Should().BeTrue($"{speciesName} should have Mightiest Mark");

            // File name: Species_Form.pk9
            var formSuffix = form > 0 ? $"_{form}" : "";
            var fileName = $"{species:000}_{speciesName}{formSuffix}.pk9";
            var filePath = Path.Combine(outputDir, fileName);

            // Save to file
            File.WriteAllBytes(filePath, pk.DecryptedPartyData);

            _output.WriteLine($"Generated: {fileName}");
            count++;
        }

        _output.WriteLine($"\n=== Total: {count} Mightiest PK9 files generated ===");
        _output.WriteLine($"Output directory: {outputDir}");

        count.Should().BeGreaterThan(0, "at least one PK9 should be generated");
    }
}
