using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using Xunit;

namespace AutoModTests;

public class BoxReportGeneratorTests_BoundedResourceReferences
{
    [Fact]
    public void ResourceLookup_EvictsOldSpritesWithoutDisposingBorrowedImages()
    {
        using var image = new Bitmap(8, 8);
        int loads = 0;
        var cache = new ReportResourceCache(_ => null, _ => { loads++; return image; }, 2);
        PK9 Pk(ushort species) => new() { Species = species, Version = GameVersion.SL };
        cache.GetSprite(Pk(25)).Should().BeSameAs(image);
        cache.GetSprite(Pk(25)).Should().BeSameAs(image);
        loads.Should().Be(1);
        cache.GetSprite(Pk(133)).Should().BeSameAs(image);
        cache.GetSprite(Pk(1)).Should().BeSameAs(image);
        cache.SpriteCount.Should().Be(2);
        cache.GetSprite(Pk(25)).Should().BeSameAs(image);
        loads.Should().Be(4);
        cache.SpriteCount.Should().Be(2);
        image.Width.Should().Be(8);
    }

    [Fact]
    public void ResourceLookup_ZeroLimitBypassesSpriteCache()
    {
        int loads = 0;
        var cache = new ReportResourceCache(_ => null, _ => { loads++; return null; }, 0);
        var pk = new PK9 { Species = 25, Version = GameVersion.SL };
        cache.GetSprite(pk).Should().BeNull();
        cache.GetSprite(pk).Should().BeNull();
        loads.Should().Be(2);
        cache.SpriteCount.Should().Be(0);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AddTransientImage(ReportImageEncodingCache cache)
    {
        var image = new Bitmap(8, 8);
        cache.GetOrAdd(image).Should().Be(1);
        // Deliberately do not dispose: the test checks that the cache does not
        // keep a borrowed bitmap alive, not that it takes ownership.
        return new WeakReference(image);
    }

    [Fact]
    public void MediaStore_DoesNotRootTransientBitmapButPreservesEncodedContent()
    {
        using var cache = new ReportImageEncodingCache(0);
        var reference = AddTransientImage(cache);
        for (int i = 0; i < 3 && reference.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
        reference.IsAlive.Should().BeFalse();
        cache.Media.Count.Should().Be(1);
        using var next = new Bitmap(8, 8);
        cache.GetOrAdd(next).Should().Be(1);
        cache.GetOrAdd(next).Should().Be(1);
        cache.EncodingCount.Should().Be(2);
        cache.Media.Count.Should().Be(1);
        GC.KeepAlive(next);
    }
}
