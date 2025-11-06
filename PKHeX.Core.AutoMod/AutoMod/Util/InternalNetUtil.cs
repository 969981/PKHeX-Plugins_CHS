using System.IO;
using System.Net.Http;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// 提供内部网络访问的简易工具函数，用于同步地获取指定地址的响应文本或流。
/// 注意：实现使用了阻塞的同步等待（.Result），在 UI 或异步上下文中调用时可能导致阻塞或死锁，应谨慎使用或改为异步实现。
/// </summary>
public static class InternalNetUtil
{
    /// <summary>
    /// Gets the html string from the requested <see cref="address"/>.
    /// </summary>
    /// <param name="address">Address to fetch from</param>
    /// <returns>Page response</returns>
    
    /// <summary>
    /// 从指定的 <paramref name="address"/> 获取 HTML/文本内容。
    /// 该方法内部调用 <see cref="GetStreamFromURL(string)"/> 获取响应流并将其转换为字符串。
    /// </summary>
    /// <param name="address">要请求的完整 URL 地址。</param>
    /// <returns>返回请求响应的文本内容；在发生错误或无内容时可能返回空字符串。</returns>
    public static string GetPageText(string address)
    {
        var stream = GetStreamFromURL(address);
        return GetStringResponse(stream);
    }

    
    /// <summary>
    /// 使用 <see cref="HttpClient"/> 发送 GET 请求并同步获取响应流。
    /// 方法会设置一个模拟浏览器的 User-Agent 头以降低被服务器拒绝的概率。
    /// </summary>
    /// <param name="url">要请求的 URL。</param>
    /// <returns>返回来自响应的 <see cref="Stream"/>；如果请求失败则可能抛出异常或返回空流。</returns>
    /// <remarks>
    /// 该方法为私有实现，使用了同步等待 (.Result) 来获取异步调用的结果；在高并发或 UI 线程中可能导致阻塞问题。
    /// HttpClient 在方法体内被立即释放（<c>using</c>），并非用于重用连接的长期实例。
    /// </remarks>
    private static Stream GetStreamFromURL(string url)
    {
        using var client = new HttpClient();
        const string agent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/60.0.3112.113 Safari/537.36";
        client.DefaultRequestHeaders.Add("User-Agent", agent);
        var response = client.GetAsync(url).Result;
        return response.Content.ReadAsStreamAsync().Result;
    }

    /// <summary>
    /// Downloads a string response with hard-coded address parameters.
    /// </summary>
    /// <param name="address">Address to fetch from</param>
    /// <returns>Page response</returns>
    
    /// <summary>
    /// 使用硬编码的请求头下载指定地址的字符串响应，适用于获取 JSON 或文本内容。
    /// </summary>
    /// <param name="address">要请求的完整 URL 地址。</param>
    /// <returns>返回响应的字符串内容；在发生错误或无内容时返回空字符串。</returns>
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
    /// 将给定的响应流读取为完整字符串。
    /// </summary>
    /// <param name="dataStream">要读取的响应流；若为 <c>null</c> 则返回空字符串。</param>
    /// <returns>返回从流中读取的完整字符串；若流为 <c>null</c> 则返回空字符串。</returns>
    private static string GetStringResponse(Stream? dataStream)
    {
        if (dataStream == null)
            return string.Empty;

        using var reader = new StreamReader(dataStream);
        return reader.ReadToEnd();
    }
}
