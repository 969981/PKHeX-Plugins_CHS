using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PKHeX.Core.Enhancements;

/// <summary>
/// Interactions with ProjectPokémon's Event Gallery (hosted on GitHub)
/// 与 ProjectPokémon 的 EventsGallery 仓库交互的辅助类（托管在 GitHub 上）。
/// 提供下载仓库压缩包、获取最新 Release 下载地址并将内容解压到指定目录的功能。
/// </summary>
public static class EventsGallery
{
    /// <summary>
    /// 仓库 master 分支的压缩包下载地址（静态常量）。
    /// </summary>
    private const string RepoURL = "https://github.com/projectpokemon/EventsGallery/archive/master.zip";
    
    /// <summary>
    /// 获取仓库最新 Release 元数据的 GitHub API 地址（用于解析最新发布的下载链接）。
    /// </summary>
    private const string RepoReleaseURL = "https://api.github.com/repos/projectpokemon/EventsGallery/releases/latest";
    private const string RepoReleasePageURL = "https://github.com/projectpokemon/EventsGallery/releases/latest";

    /// <summary>
    /// 使用 GitHub Release API 获取最新 Release 中的第一个 browser_download_url。
    /// </summary>
    /// <returns>返回解析出的下载 URL 字符串。如果解析失败可能抛出异常或返回错误字符串。</returns>
    public static string GetMGDBDownloadURL()
    {
        try
        {
            var json = NetUtil.DownloadString(RepoReleaseURL);
            var downloadURL = GetReleaseAssetURL(json);
            if (!string.IsNullOrWhiteSpace(downloadURL))
                return downloadURL;
        }
        catch (Exception)
        {
            // GitHub can rate-limit API requests while the public release page remains available.
        }

        return GetReleaseAssetURLFromPage();
    }

    private static string? GetReleaseAssetURL(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var asset in assets.EnumerateArray())
        {
            if (!asset.TryGetProperty("name", out var name) || name.GetString()?.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) != true)
                continue;
            if (asset.TryGetProperty("browser_download_url", out var url) && Uri.TryCreate(url.GetString(), UriKind.Absolute, out _))
                return url.GetString();
        }
        return null;
    }

    private static string GetReleaseAssetURLFromPage()
    {
        var releasePage = NetUtil.GetPageText(RepoReleasePageURL);
        var expandedAssets = Regex.Match(releasePage, @"/projectpokemon/EventsGallery/releases/expanded_assets/(?<tag>[^""'?#]+)");
        if (!expandedAssets.Success)
            throw new InvalidDataException("Unable to find the latest EventsGallery release assets page.");

        var tag = Uri.EscapeDataString(expandedAssets.Groups["tag"].Value);
        var assetsURL = $"https://github.com/projectpokemon/EventsGallery/releases/expanded_assets/{tag}";
        var assetsPage = NetUtil.GetPageText(assetsURL);
        var zipAsset = Regex.Match(assetsPage, @"href=""(?<url>/projectpokemon/EventsGallery/releases/download/[^""?#]+\.zip(?:\?[^""]*)?)""", RegexOptions.IgnoreCase);
        if (!zipAsset.Success)
            throw new InvalidDataException("Unable to find a ZIP asset in the latest EventsGallery release.");

        var assetPath = Uri.UnescapeDataString(zipAsset.Groups["url"].Value);
        return new Uri(new Uri("https://github.com"), assetPath).ToString();
    }

    /// <summary>
    /// Downloads the entire repository from GitHub and extracts the contents to the <see cref="dest"/>.
    /// </summary>
    /// <param name="dest">Location to extract the repository to</param>
    /// <param name="entire">True to Download the current repository, false to only download the latest release.</param>
    /// <summary>
    /// 将 EventsGallery 仓库下载并解压到目标目录。
    /// 根据 <paramref name="entire"/> 决定是下载整个仓库（master 分支）还是仅下载最新 Release。
    /// </summary>
    /// <param name="dest">要将仓库内容解压到的目标路径（目录）。</param>
    /// <param name="entire">为 true 时下载 master 分支压缩包并解压；为 false 时下载最新 Release。</param>
    public static void DownloadMGDBFromGitHub(string dest, bool entire)
    {
        if (entire)
        {
            DownloadEntireRepo(dest);
        }
        else
        {
            DownloadRelease(dest);
        }
    }

    /// <summary>
    /// 下载最新 Release 并将其解压到指定目录。
    /// </summary>
    /// <param name="dest">要解压到的目标目录。</param>
    private static void DownloadRelease(string dest)
    {
        var downloadURL = GetMGDBDownloadURL();
        DownloadAndExtractZip(downloadURL, dest);
    }

    /// <summary>
    /// 下载整个仓库（master 分支的 zip）并解压，同时清理不需要的文件/目录（如 Unreleased、Extras、README 等）。
    /// </summary>
    /// <param name="dest">要解压到的目标目录。</param>
    private static void DownloadEntireRepo(string dest)
    {
        DownloadAndExtractZip(RepoURL, dest);

        // clean up; delete unneeded files
        var path = Path.Combine(dest, "EventsGallery-master");
        string getPath(string s) => Path.Combine(path, s);
        Directory.Delete(getPath("Unreleased"), true);
        Directory.Delete(getPath("Extras"), true);
        File.Delete(getPath(".gitignore"));
        File.Delete(getPath("README.md"));
    }

    /// <summary>
    /// 根据指定 URL 下载 zip 文件到临时文件并将其解压到目标目录，最后删除临时文件。
    /// </summary>
    /// <param name="url">zip 文件的下载地址（可以是 Release 的 browser_download_url 或 master.zip）。</param>
    /// <param name="dest">解压目标目录。</param>
    private static void DownloadAndExtractZip(string url, string dest)
    {
        const string temp = "temp.zip";
#pragma warning disable SYSLIB0014 // Type or member is obsolete
        using (WebClient client = new())
        {
            client.DownloadFile(new Uri(url), temp);
        }
#pragma warning restore SYSLIB0014 // Type or member is obsolete

        ZipFile.ExtractToDirectory(temp, dest);
        File.Delete(temp);
    }
}
