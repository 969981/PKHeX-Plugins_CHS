using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace PKHeX.Core.AutoMod;

public enum SmogonPageSource
{
    Unavailable,
    Network,
    FreshCache,
    StaleCache,
}

/// <summary>Versioned, disk-backed cache for successfully parsed Smogon pages.</summary>
internal sealed record SmogonCachedSet(string Format, string Name, string Config, string Text);
internal sealed record SmogonStructuredEntry(int Schema, string Key, SmogonCachedSet[] Sets);

internal sealed class SmogonPageCache(string directory, Func<DateTime>? utcNow = null)
{
    private static readonly object[] Gates = CreateGates();
    private static readonly TimeSpan FreshAge = TimeSpan.FromDays(7);
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);
    private const int MaxPageBytes = 8 * 1024 * 1024;
    private static readonly HttpClient Client = CreateClient();

    internal static SmogonPageCache Shared { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PKHeX-Auto-Legality-Mod", "SmogonCache", "v1"));

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PKHeX-Auto-Legality-Mod");
        return client;
    }

    private static object[] CreateGates()
    {
        var gates = new object[32];
        for (int i = 0; i < gates.Length; i++)
            gates[i] = new object();
        return gates;
    }

    internal static string Download(string url) =>
        Client.GetStringAsync(url).GetAwaiter().GetResult();

    internal (string Page, SmogonPageSource Source, DateTime FetchedUtc) GetCached(string key, Func<string, bool> validate)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        string path = Path.Combine(directory, Convert.ToHexString(hash) + ".html");
        lock (Gates[hash[0] % Gates.Length])
        {
            DateTime now = utcNow?.Invoke() ?? DateTime.UtcNow;
            string? cached = Read(path, now, out TimeSpan age);
            if (cached is null || !validate(cached))
                return (string.Empty, SmogonPageSource.Unavailable, default);
            return (cached, age <= FreshAge ? SmogonPageSource.FreshCache : SmogonPageSource.StaleCache, now - age);
        }
    }

    internal (string Page, SmogonPageSource Source, DateTime FetchedUtc) GetOrFetch(string key, Func<string> fetch, Func<string, bool> validate)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        string path = Path.Combine(directory, Convert.ToHexString(hash) + ".html");
        lock (Gates[hash[0] % Gates.Length])
        {
            DateTime now = utcNow?.Invoke() ?? DateTime.UtcNow;
            string? cached = Read(path, now, out TimeSpan age);
            if (cached is not null && age <= FreshAge && validate(cached))
                return (cached, SmogonPageSource.FreshCache, now - age);

            string page;
            try
            {
                page = fetch();
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
            {
                if (cached is not null && validate(cached))
                    return (cached, SmogonPageSource.StaleCache, now - age);
                throw;
            }

            if (IsSizedPage(page) && validate(page))
            {
                Write(path, page, now);
                return (page, SmogonPageSource.Network, now);
            }

            if (cached is not null && validate(cached))
                return (cached, SmogonPageSource.StaleCache, now - age);
            return (string.Empty, SmogonPageSource.Unavailable, default);
        }
    }

    // Structured rows are a derived cache, not an independent source of
    // freshness. Retain the original HTML fetch timestamp when migrating.
    internal SmogonPageSource GetStructured(string key, Func<SmogonCachedSet[], bool> validate)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        string path = Path.Combine(directory, Convert.ToHexString(hash) + ".sets.json");
        lock (Gates[hash[0] % Gates.Length])
        {
            string? data = Read(path, utcNow?.Invoke() ?? DateTime.UtcNow, out TimeSpan age);
            if (data is null)
                return SmogonPageSource.Unavailable;
            try
            {
                var entry = JsonSerializer.Deserialize<SmogonStructuredEntry>(data);
                if (entry is not { Schema: 1 } || entry.Key != key ||
                    entry.Sets is not { Length: > 0 and <= 512 } ||
                    !validate(entry.Sets))
                    return SmogonPageSource.Unavailable;
                return age <= FreshAge ? SmogonPageSource.FreshCache : SmogonPageSource.StaleCache;
            }
            catch (JsonException)
            {
                return SmogonPageSource.Unavailable;
            }
        }
    }

    internal void StoreStructured(string key, SmogonCachedSet[] sets, DateTime fetchedUtc)
    {
        if (sets.Length is 0 or > 512 || fetchedUtc == default)
            return;
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        string path = Path.Combine(directory, Convert.ToHexString(hash) + ".sets.json");
        lock (Gates[hash[0] % Gates.Length])
        {
            try
            {
                if (File.Exists(path) && File.GetLastWriteTimeUtc(path) > fetchedUtc)
                    return; // an older migration must not overwrite a newer refresh
                string data = JsonSerializer.Serialize(new SmogonStructuredEntry(1, key, sets));
                if (IsSizedPage(data))
                    Write(path, data, fetchedUtc);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                // Derived cache failures are not fatal to valid parsed results.
            }
        }
    }

    private static bool IsSizedPage(string page) => !string.IsNullOrWhiteSpace(page) &&
        page.Length <= MaxPageBytes && Encoding.UTF8.GetByteCount(page) <= MaxPageBytes;

    private static string? Read(string path, DateTime now, out TimeSpan age)
    {
        age = TimeSpan.MaxValue;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length <= 0 || info.Length > MaxPageBytes)
                return null;
            age = now - info.LastWriteTimeUtc;
            if (age < TimeSpan.Zero || age > MaxAge)
                return null;
            return File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void Write(string path, string page, DateTime now)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(temporary, page);
            File.SetLastWriteTimeUtc(temporary, now);
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A read-only or unavailable cache must not block a valid network result.
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
