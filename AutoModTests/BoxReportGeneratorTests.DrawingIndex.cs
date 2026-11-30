using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using AutoModPlugins.GUI;
using FluentAssertions;
using Xunit;

namespace AutoModTests;

public class BoxReportGeneratorTests_DrawingIndex
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Index_PreservesSparseRowsAndFirstUseMediaOrder(bool memory)
    {
        using var index = new ExcelDrawingIndex(memory);
        index.Read().Should().BeEmpty();
        index.Append(0, 8);
        index.Append(2, 3);
        index.Append(12, 8);
        index.Append(13, 5);
        var expected = new[] { new KeyValuePair<int, int>(0, 8), new(2, 3), new(12, 8), new(13, 5) };
        index.Count.Should().Be(4);
        index.MediaIds.Should().Equal(8, 3, 5);
        index.LogicalSpoolBytes.Should().Be(memory ? 0 : 32);
        index.Read().Should().Equal(expected);
        index.Read().Should().Equal(expected);
        Action duplicate = () => index.Append(13, 1);
        duplicate.Should().Throw<InvalidOperationException>();
        using (var reader = index.Read().GetEnumerator())
            reader.MoveNext().Should().BeTrue();
        index.Append(20, 3);
        index.Count.Should().Be(5);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Action read = () => index.Read(cancel.Token).ToArray();
        read.Should().Throw<OperationCanceledException>();
        index.Clear();
        index.Count.Should().Be(0);
        index.MediaIds.Should().BeEmpty();
        index.Read().Should().BeEmpty();
        index.Append(0, 9);
        index.Read().Single().Should().Be(new KeyValuePair<int, int>(0, 9));
    }

    [Fact]
    public void DiskIndex_OneMillionAnchorsRequiresEightMillionRecordBytes()
    {
        using var index = new ExcelDrawingIndex();
        for (int i = 0; i < 1_000_000; i++) index.Append(i, 1 + i % 151);
        index.LogicalSpoolBytes.Should().Be(8_000_000);
        index.MediaIds.Should().Equal(Enumerable.Range(1, 151));
        int seen = 0;
        foreach (var entry in index.Read())
        {
            if (entry.Key != seen || entry.Value != 1 + seen % 151)
                throw new InvalidOperationException("Drawing replay mismatch.");
            seen++;
        }
        seen.Should().Be(1_000_000);
    }
}
