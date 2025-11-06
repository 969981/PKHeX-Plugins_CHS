using System;

namespace PKHeX.Core.Enhancements;

/// <summary>
/// Paste Details originating from a common pasting website URL.
/// </summary>
/// <summary>
/// 表示来源于常见粘贴网站（如 Pastebin、PokePaste）的队伍粘贴信息。
/// 负责下载并解析粘贴内容与元数据（作者、标题、描述），并保存原始的 sets 文本。
/// </summary>
public sealed class TeamPasteInfo
{
    /// <summary>
    /// 指示解析结果是否有效（已成功识别来源并获取内容）。
    /// </summary>
    public readonly bool Valid;
    
    /// <summary>
    /// 粘贴来源类型（Pastebin / PokePaste / None）。
    /// </summary>
    public readonly PasteSource Source;
    
    /// <summary>
    /// 原始输入的 URL（可能已被转换为 raw 形式以获取纯文本）。
    /// </summary>
    public readonly string URL;
    
    /// <summary>
    /// 从粘贴页面获取到的队伍数据文本（通常为 Showdown/Smogon 格式的多行文本）。
    /// 初始为空字符串，若成功下载则保存为 Trim() 后的文本。
    /// </summary>
    public readonly string Sets = string.Empty;

    /// <summary>
    /// 一个简要的摘要字符串，用于显示已解析的元数据信息（来源、标题、作者、描述）。
    /// </summary>
    public string Summary => $"{Source} data:\nTitle: {Title}\nAuthor: {Author}\nDescription: {Description}";

    /// <summary>
    /// 粘贴的作者（若解析失败则为默认值 "Showdown Paste"）。
    /// </summary>
    public string Author { get; private set; } = "Showdown Paste";
    
    /// <summary>
    /// 粘贴的标题（若解析失败则为默认值 "Pokémon Trainer"）。
    /// </summary>
    public string Title { get; private set; } = "Pokémon Trainer";
    
    /// <summary>
    /// 粘贴的描述（若解析失败则为默认值 "A Mysterious Paste"）。
    /// </summary>
    public string Description { get; private set; } = "A Mysterious Paste";

    /// <summary>
    /// 支持的粘贴来源枚举。
    /// </summary>
    public enum PasteSource
    {
        /// <summary>未知或不支持的来源</summary>
        None,
        /// <summary>Pastebin 平台</summary>
        Pastebin,
        /// <summary>PokePaste 平台（pokepast.es）</summary>
        PokePaste,
    }

    /// <summary>
    /// 从 PokePaste 页面解析元数据（标题、作者、描述）。
    /// 该方法使用简单的字符串分割来提取 &lt;aside&gt; 中的内容并解析部分标签文本。
    /// </summary>
    /// <param name="url">非 raw 的 PokePaste 页面 URL（方法内部会根据需要移除 /raw）。</param>
    private void GetFromPokePaste(string url)
    {
        var htmldoc = NetUtil.GetPageText(url);
        var pastedata = htmldoc.Split("<aside>")[1].Split("</aside>")[0];

        var title = pastedata.Split("<h1>");
        if (title.Length > 1)
            Title = GetVal(title[1]);

        var auth = pastedata.Split("<h2>&nbsp;by");
        if (auth.Length > 1)
            Author = GetVal(auth[1]);

        var desc = pastedata.Split("<p>");
        if (desc.Length > 1)
            Description = GetVal(desc[1]);
    }
    
    /// <summary>
    /// 从 Pastebin 页面解析元数据（标题、作者、创建日期 -> 描述字段）。
    /// 使用字符串分割提取特定 HTML 片段。
    /// </summary>
    /// <param name="url">非 raw 的 Pastebin 页面 URL（方法内部会根据需要调整 /raw 路径）。</param>
    private void GetFromPasteBin(string url)
    {
        var page = NetUtil.GetPageText(url);

        var title = page.Split("<h1>")[1];
        Title = GetVal(title);

        var auth = page.Split("<div class=\"username\">")[1].Split('>');
        Author = GetVal(auth[0]);

        var datestr = auth[3];
        var date = GetVal(datestr);
        Description = $"Pastebin created on: {date}";
    }

    /// <summary>
    /// 根据 URL 字符串判断粘贴来源类型。
    /// </summary>
    /// <param name="url">待识别的 URL。</param>
    /// <returns>返回对应的 <see cref="PasteSource"/> 枚举值。</returns>
    private static PasteSource GetSource(string url)
    {
        if (url.Contains("pokepast.es/"))
            return PasteSource.PokePaste;

        return url.Contains("pastebin.com/") ? PasteSource.Pastebin : PasteSource.None;
    }

    /// <summary>
    /// 将常见的粘贴页面 URL 转换为 raw 文本的 URL 形式，以便直接下载纯文本内容。
    /// </summary>
    /// <param name="url">原始/可能的 raw URL。</param>
    /// <returns>返回用于获取纯文本的 raw URL。</returns>
    private string GetRawURL(string url)
    {
        return Source switch
        {
            PasteSource.PokePaste => url.EndsWith("/raw") ? url : url + "/raw",
            PasteSource.Pastebin => url.Contains("/raw/") ? url : url.Replace("pastebin.com/", "pastebin.com/raw/"),
            _ => url, // This should never happen
        };
    }

    /// <summary>
    /// 根据当前 <see cref="Source"/> 加载并解析页面元数据（调用具体平台的解析器）。
    /// 传入的 URL 应为非 raw 页面地址以便提取标题/作者等 HTML 片段。
    /// </summary>
    private void LoadMetadata()
    {
        // Passed URL must be non raw
        switch (Source)
        {
            case PasteSource.PokePaste:
                {
                    var url = URL.Replace("/raw", "");
                    GetFromPokePaste(url);
                    return;
                }
            case PasteSource.Pastebin:
                {
                    var url = URL.Replace("/raw/", "/");
                    GetFromPasteBin(url);
                    return;
                }
            default:
                return; // This should never happen
        }
    }

    /// <summary>
    /// 从包含 HTML 标记的片段中提取第一个指定分隔符（默认为 '&lt;'）前的值并去除首尾空白。
    /// </summary>
    /// <param name="s">待提取的字符串片段。</param>
    /// <param name="c">分隔符字符，默认为 '&lt;'（用于去掉后续 HTML 标签）。</param>
    /// <returns>返回提取并 Trim 后的文本。</returns>
    private static string GetVal(string s, char c = '<') => s.Split(c)[0].Trim();

    /// <summary>
    /// 使用给定 URL 初始化 <see cref="TeamPasteInfo"/> 实例。
    /// 若 URL 无效或来源不被支持，将导致实例为无效（<see cref="Valid"/> 为 false）。
    /// 构造函数会尝试识别来源、转换为 raw URL、下载 sets 文本并加载页面元数据。
    /// </summary>
    /// <param name="url">输入的粘贴页面 URL（可以是 raw 或普通页面 URL）。</param>
    public TeamPasteInfo(string url)
    {
        URL = url;
        var isUri = Uri.IsWellFormedUriString(url, UriKind.RelativeOrAbsolute);
        if (!isUri)
            return;

        Source = GetSource(url);
        if (Source == PasteSource.None)
            return;

        url = GetRawURL(url);
        Sets = NetUtil.GetPageText(url).Trim();
        LoadMetadata();
        Valid = true;
    }
}
