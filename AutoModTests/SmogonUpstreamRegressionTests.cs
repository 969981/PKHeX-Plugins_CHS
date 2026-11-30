using System;
using System.IO;
using System.Net.Http;
using System.Reflection;
using PKHeX.Core;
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
    [Fact]
    public static void LocalPageCacheReusesRefreshesAndFallsBack()
    {
        string dir = Path.Combine(Path.GetTempPath(), "alm-smogon-" + Guid.NewGuid().ToString("N"));
        try
        {
            DateTime now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var cache = new SmogonPageCache(dir, () => now);
            const string key = "PK9|https://www.smogon.com/dex/sv/pokemon/pikachu/";
            int downloads = 0;
            string Fetch() { downloads++; return "valid-page-v1"; }
            bool Validate(string page) => page.StartsWith("valid-page-", StringComparison.Ordinal);

            Assert.Equal(SmogonPageSource.Unavailable, cache.GetCached(key, Validate).Source);
            var initial = cache.GetOrFetch(key, Fetch, Validate);
            Assert.Equal(SmogonPageSource.Network, initial.Source);
            Assert.Equal(1, downloads);

            // A new cache instance demonstrates persistence beyond one generator.
            var restarted = new SmogonPageCache(dir, () => now);
            var warm = restarted.GetOrFetch(key, Fetch, Validate);
            Assert.Equal(SmogonPageSource.FreshCache, warm.Source);
            Assert.Equal(initial.Page, warm.Page);
            Assert.Equal(1, downloads);

            Assert.Equal(SmogonPageSource.FreshCache, restarted.GetCached(key, Validate).Source);
            Assert.Equal(1, downloads);
            now = now.AddDays(8);
            Assert.Equal(SmogonPageSource.StaleCache, restarted.GetCached(key, Validate).Source);
            var offline = restarted.GetOrFetch(key, () => throw new HttpRequestException(), Validate);
            Assert.Equal(SmogonPageSource.StaleCache, offline.Source);
            Assert.Equal(initial.Page, offline.Page);
            var malformed = restarted.GetOrFetch(key, () => "<html>error</html>", Validate);
            Assert.Equal(SmogonPageSource.StaleCache, malformed.Source);
            Assert.Equal(initial.Page, malformed.Page);

            var refreshed = restarted.GetOrFetch(key, () => "valid-page-v2", Validate);
            Assert.Equal(SmogonPageSource.Network, refreshed.Source);
            Assert.Equal("valid-page-v2", refreshed.Page);

            var other = restarted.GetOrFetch(key + "|other-format", () => "invalid", Validate);
            Assert.Equal(SmogonPageSource.Unavailable, other.Source);
            Assert.Single(Directory.GetFiles(dir));

            now = now.AddDays(31);
            Assert.Equal(SmogonPageSource.Unavailable, restarted.GetCached(key, Validate).Source);
            Assert.Throws<HttpRequestException>(() => restarted.GetOrFetch(key,
                () => throw new HttpRequestException(), Validate));
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public static void CorruptCacheDoesNotBlockValidNetworkPage()
    {
        string dir = Path.Combine(Path.GetTempPath(), "alm-smogon-" + Guid.NewGuid().ToString("N"));
        try
        {
            var cache = new SmogonPageCache(dir);
            bool Validate(string page) => page == "valid";
            Assert.Equal(SmogonPageSource.Network, cache.GetOrFetch("key", () => "valid", Validate).Source);
            File.WriteAllText(Assert.Single(Directory.GetFiles(dir)), "corrupt");
            Assert.Equal(SmogonPageSource.Network, cache.GetOrFetch("key", () => "valid", Validate).Source);
            Assert.Equal(SmogonPageSource.FreshCache, cache.GetOrFetch("key",
                () => throw new InvalidOperationException("warm cache must not fetch"), Validate).Source);
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }
    [Fact]
    public static void StructuredCacheRetainsFetchAgeAndSupportsOfflineGenerator()
    {
        string dir = Path.Combine(Path.GetTempPath(), "alm-smogon-structured-" + Guid.NewGuid().ToString("N"));
        try
        {
            DateTime now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var cache = new SmogonPageCache(dir, () => now);
            var source = new PK9 { Species = 25 };
            const string key = "PK9|https://www.smogon.com/dex/sv/pokemon/pikachu/";
            var row = new SmogonCachedSet("OU", "Example", "raw config",
                "Pikachu\nAbility: Static\nEVs: 252 HP / 252 Def / 4 SpD\nBold Nature\n- Thunderbolt");
            cache.StoreStructured(key, [row], now);
            var initial = new SmogonSetGenerator(source, true, cache);
            Assert.True(initial.UsedStructuredCache);
            Assert.Equal(SmogonPageSource.FreshCache, initial.PageSource);
            Assert.Empty(initial.Page);
            Assert.Equal(row.Format, Assert.Single(initial.SetFormat));
            Assert.Equal(row.Name, Assert.Single(initial.SetName));
            Assert.Equal(row.Text, Assert.Single(initial.SetText));
            Assert.Equal(row.Config, Assert.Single(initial.SetConfig));
            Assert.Equal((ushort)25, Assert.Single(initial.Sets).Species);
            Assert.Equal(Nature.Bold, initial.Sets[0].Nature);
            Assert.Single(initial.SelectSets("OU"));
            Assert.Empty(initial.SelectSets("VGC"));
            Assert.Single(initial.SelectSets(null));

            now = now.AddDays(8);
            var stale = new SmogonSetGenerator(source, true, cache);
            Assert.True(stale.UsedStructuredCache);
            Assert.Equal(SmogonPageSource.StaleCache, stale.PageSource);
            Assert.Equal(SmogonPageSource.Unavailable, cache.GetStructured(key + "|other", _ => true));

            // A late migration of old HTML cannot replace newer rows.
            var newer = row with { Name = "Updated" };
            cache.StoreStructured(key, [newer], now);
            cache.StoreStructured(key, [row], now.AddDays(-8));
            Assert.Equal("Updated", Assert.Single(new SmogonSetGenerator(source, true, cache).SetName));

            var file = Assert.Single(Directory.GetFiles(dir));
            File.WriteAllText(file, "{broken json");
            File.SetLastWriteTimeUtc(file, now);
            Assert.Equal(SmogonPageSource.Unavailable, new SmogonSetGenerator(source, true, cache).PageSource);
            cache.StoreStructured(key, [row], now);
            Assert.True(new SmogonSetGenerator(source, true, cache).UsedStructuredCache);
            now = now.AddDays(31);
            Assert.Equal(SmogonPageSource.Unavailable, new SmogonSetGenerator(source, true, cache).PageSource);
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }
    [Theory]
    [InlineData("OU", "OU", true)]
    [InlineData("OU", "ou", true)]
    [InlineData("Doubles OU", "OU", false)]
    [InlineData("Ubers", "UU", false)]
    [InlineData("VGC 2025 Regulation G", "VGC", true)]
    [InlineData("VGC-2025", "VGC", true)]
    [InlineData("VGCX", "VGC", false)]
    [InlineData("OU", null, true)]
    [InlineData("Inheritance", null, false)]
    [InlineData("BH", "BH", false)]
    [InlineData("", null, false)]
    public static void BattleFormatSelectionRespectsBoundaries(string format, string? preference, bool expected)
        => Assert.Equal(expected, SmogonSetGenerator.MatchesFormat(format, preference));

}
