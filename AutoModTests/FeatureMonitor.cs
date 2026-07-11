using System;
using FluentAssertions;
using PKHeX.Core.Enhancements;
using Xunit;

namespace AutoModTests;

[Trait("Category", "LongRunning")]
public static class FeatureMonitor
{
    [Fact]
    /// <summary>
    /// Verifies that the Mystery Gift Database (MGDB) download URL exists and is valid.
    /// 验证神秘礼物数据库 (MGDB) 下载 URL 是否存在且有效。
    /// </summary>
    public static void EventsGalleryExists()
    {
        var url = EventsGallery.GetMGDBDownloadURL();
        string.IsNullOrWhiteSpace(url).Should().BeFalse("Download URL should exist");

        var isUri = Uri.IsWellFormedUriString(url, UriKind.RelativeOrAbsolute);
        isUri.Should().BeTrue("Download URL should be valid");
    }
}
