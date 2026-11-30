using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using AutoModPlugins.GUI;
using FluentAssertions;
using Xunit;

namespace AutoModTests;

public class BoxReportGeneratorTests_Allocation
{
    [Fact]
    public void ReportImageCache_ReusedBufferPreservesExactPngBytesAndContentIdentity()
    {
        using var large = new Bitmap(128, 128);
        using var red = new Bitmap(8, 8);
        using var redCopy = new Bitmap(8, 8);
        using var blue = new Bitmap(8, 8);
        var random = new Random(42);
        for (int y = 0; y < large.Height; y++)
        for (int x = 0; x < large.Width; x++)
            large.SetPixel(x, y, Color.FromArgb(random.Next(256), random.Next(256), random.Next(256)));

        foreach (var bitmap in new[] { red, redCopy, blue })
        {
            using var graphics = Graphics.FromImage(bitmap);
            graphics.Clear(ReferenceEquals(bitmap, blue) ? Color.Blue : Color.Red);
        }

        var expectedLarge = Encode(large);
        var expectedRed = Encode(red);
        var expectedBlue = Encode(blue);
        expectedLarge.Length.Should().BeGreaterThan(expectedRed.Length);
        var cache = new ReportImageCache();
        cache.GetOrAdd(large).Should().Be(1);
        cache.GetOrAdd(red).Should().Be(2);
        cache.GetOrAdd(blue).Should().Be(3);
        cache.GetOrAdd(redCopy).Should().Be(2);
        cache.GetOrAdd(large).Should().Be(1);
        cache.EncodingCount.Should().Be(4);
        cache.Media.Should().HaveCount(3);
        cache.Media[0].Should().Equal(expectedLarge);
        cache.Media[1].Should().Equal(expectedRed);
        cache.Media[2].Should().Equal(expectedBlue);
    }

    [Theory]
    [InlineData(0, "A")]
    [InlineData(25, "Z")]
    [InlineData(26, "AA")]
    [InlineData(127, "DX")]
    [InlineData(128, "DY")]
    [InlineData(701, "ZZ")]
    [InlineData(702, "AAA")]
    [InlineData(16383, "XFD")]
    public void ExcelColumnReference_HandlesCachedAndUncachedColumns(int index, string expected)
    {
        BoxReportGenerator.GetColRef(index).Should().Be(expected);
    }

    [Fact]
    public void ExcelColumnReference_CachesCommonStringsAndRejectsOutOfRange()
    {
        for (int i = 0; i < 128; i++)
            ReferenceEquals(BoxReportGenerator.GetColRef(i), BoxReportGenerator.GetColRef(i)).Should().BeTrue();

        Action negative = () => BoxReportGenerator.GetColRef(-1);
        Action tooLarge = () => BoxReportGenerator.GetColRef(16384);
        negative.Should().Throw<ArgumentOutOfRangeException>();
        tooLarge.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static byte[] Encode(Bitmap bitmap)
    {
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }
}
