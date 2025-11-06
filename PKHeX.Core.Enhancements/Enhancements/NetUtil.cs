using System.IO;
using System.Net;
using System.Net.Http;

namespace PKHeX.Core.Enhancements;

/// <summary>
/// Internet web request Utility
/// 网络请求工具类。
/// 提供用于从指定地址同步获取响应文本或流的简单方法。内部使用 HttpClient 以同步方式获取响应流，适用于小型请求场景。
/// </summary>
public static class NetUtil
{
    /// <summary>
    /// Gets the html string from the requested <see cref="address"/>.
    /// </summary>
    /// <param name="address">Address to fetch from</param>
    /// <returns>Page response</returns>
    
    /// <summary>
    /// 从指定的 <see cref="address"/> 获取 HTML/文本响应并返回字符串。
    /// </summary>
    /// <param name="address">要请求的完整 URL 地址。</param>
    /// <returns>返回响应的文本内容；在发生错误时可能抛出异常或返回空字符串（视内部实现）。</returns>
    public static string GetPageText(string address)
    {
        var stream = GetStreamFromURL(address);
        return GetStringResponse(stream);
    }

    /// <summary>
    /// 使用 <see cref="HttpClient"/> 对指定 <paramref name="url"/> 发起 GET 请求并返回响应的 <see cref="Stream"/>。
    /// 注意：此方法以同步方式使用异步 API（调用 .Result），会阻塞调用线程。
    /// </summary>
    /// <param name="url">要请求的 URL 地址。</param>
    /// <returns>返回响应的内容流。若请求失败可能抛出异常。</returns>
    private static Stream GetStreamFromURL(string url)
    {
        using var client = new HttpClient();
        const string agent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/60.0.3112.113 Safari/537.36";
        client.DefaultRequestHeaders.Add("User-Agent", agent);
        var response = client.GetAsync(url).Result;
        return response.Content.ReadAsStreamAsync().Result;
    }

    /// <summary>
    /// Downloads a string response with hard-coded <see cref="HttpWebRequest"/> parameters.
    /// </summary>
    /// <param name="address">Address to fetch from</param>
    /// <returns>Page response</returns>
    /// <summary>
    /// 使用带有固定请求头的 <see cref="HttpClient"/> 下载字符串响应（主要用于获取 JSON 等文本数据）。
    /// </summary>
    /// <param name="address">要请求的完整 URL 地址。</param>
    /// <returns>返回响应的文本内容；当响应为空或失败时返回空字符串或抛出异常（视内部行为）。</returns>
    public static string DownloadString(string address)
    {
        using var client = new HttpClient();
        client.DefaultRequestHeaders.Add("User-Agent", "PKHeX-Auto-Legality-Mod");
        client.DefaultRequestHeaders.Add("Accept", "application/json");
        var response = client.GetAsync(address).Result;
        var stream = response.Content.ReadAsStreamAsync().Result;
        return GetStringResponse(stream);
    }
    
    /// <summary>
    /// 从给定的 <paramref name="dataStream"/> 读取所有文本并返回字符串。
    /// </summary>
    /// <param name="dataStream">输入数据流，可能为 null。</param>
    /// <returns>返回读取到的字符串；当 <paramref name="dataStream"/> 为 null 时返回空字符串。</returns>
    private static string GetStringResponse(Stream? dataStream)
    {
        if (dataStream == null)
            return string.Empty;

        using var reader = new StreamReader(dataStream);
        return reader.ReadToEnd();
    }
}
