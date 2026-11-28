using System.Reflection;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

public static class SmogonUpstreamRegressionTests
{
    private static string[] Parse(string input, bool iv)
    {
        var method = typeof(SmogonSetGenerator).GetMethod("ParseEVIVs", BindingFlags.Static | BindingFlags.NonPublic)!;
        return (string[])method.Invoke(null, [input, iv])!;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public static void LastStatDoesNotIncludeClosingBrace(bool iv)
    {
        var values = Parse("{\"hp\":1,\"atk\":2,\"def\":3,\"spa\":4,\"spd\":5,\"spe\":6}", iv);
        Assert.Equal(new[] { "1", "2", "3", "4", "5", "6" }, values);
        Assert.Equal(new[] { iv ? "31" : "0", iv ? "31" : "0", iv ? "31" : "0", iv ? "31" : "0", iv ? "31" : "0", iv ? "31" : "0" }, Parse("", iv));
    }

    [Fact]
    public static void InheritanceIsExcluded()
    {
        Assert.Contains("Inheritance", SmogonSetGenerator.IllegalFormats);
    }
}
