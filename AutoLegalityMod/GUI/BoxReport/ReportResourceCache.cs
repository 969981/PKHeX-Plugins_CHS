using System;
using System.Collections.Generic;
using System.Drawing;
using PKHeX.Core;
using PKHeX.Drawing.Misc;
using PKHeX.Drawing.PokeSprite;

namespace AutoModPlugins.GUI;

internal enum ReportIconKind { Type, SmallType, Ball, Item, Ribbon }
internal readonly record struct ReportIconKey(ReportIconKind Kind, int Id);
internal readonly record struct ReportSpriteKey(ushort Species, byte Form, byte Gender,
    uint FormArgument, int Item, bool IsEgg, Shiny Shiny, EntityContext Context);

/// <summary>
/// Per-export cache for the exact resource lookup parameters. PKHeX may return shared
/// resource bitmaps or dynamically composed images; ownership is not guaranteed.
/// Never dispose or modify these borrowed references. Drop the cache after the report.
/// </summary>
internal sealed class ReportResourceCache
{
    private readonly Dictionary<ReportIconKey, Bitmap?> _icons = [];
    private readonly Dictionary<ReportSpriteKey, Bitmap?> _sprites = [];
    private readonly Queue<ReportSpriteKey> _spriteOrder = new();
    private readonly int _spriteLimit;
    internal const int DefaultSpriteLimit = 4096;
    private readonly Func<ReportIconKey, Bitmap?> _loadIcon;
    private readonly Func<ReportSpriteKey, Bitmap?> _loadSprite;

    internal ReportResourceCache() : this(key => LoadIcon(key.Kind, key.Id),
        key => SpriteUtil.GetSprite(key.Species, key.Form, key.Gender, key.FormArgument,
            key.Item, key.IsEgg, key.Shiny, key.Context)) { }

    internal ReportResourceCache(Func<ReportIconKey, Bitmap?> loadIcon, Func<ReportSpriteKey, Bitmap?> loadSprite,
        int spriteLimit = DefaultSpriteLimit)
    {
        if (spriteLimit < 0) throw new ArgumentOutOfRangeException(nameof(spriteLimit));
        _spriteLimit = spriteLimit;
        _loadIcon = loadIcon;
        _loadSprite = loadSprite;
    }

    internal int IconCount => _icons.Count;
    internal int SpriteCount => _sprites.Count;

    internal Bitmap? GetIcon(ReportIconKind kind, int id)
    {
        var key = new ReportIconKey(kind, id);
        if (!_icons.TryGetValue(key, out var image))
        {
            image = _loadIcon(key);
            _icons.Add(key, image);
        }
        return image;
    }

    internal Bitmap? GetSprite(PKM pk)
    {
        try
        {
            var key = new ReportSpriteKey(pk.Species, pk.Form, pk.Gender,
                pk is IFormArgument form ? form.FormArgument : 0, pk.SpriteItem,
                pk.IsEgg, ShinyExtensions.GetType(pk), pk.Context);
            if (!_sprites.TryGetValue(key, out var image))
            {
                image = _loadSprite(key);
                // FIFO bounds retained lookup references. Borrowed bitmaps must
                // not be disposed here: an active renderer or report entry may use them.
                if (_spriteLimit > 0)
                {
                    if (_sprites.Count == _spriteLimit)
                        _sprites.Remove(_spriteOrder.Dequeue());
                    _sprites.Add(key, image);
                    _spriteOrder.Enqueue(key);
                }
            }
            return image;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[BoxReport] Sprite generation failed for {(Species)pk.Species}: {ex.Message}");
            return null;
        }
    }

    internal static Bitmap? LoadIcon(ReportIconKind kind, int id) => kind switch
    {
        ReportIconKind.Type => TypeSpriteUtil.GetTypeSpriteIcon((byte)id),
        ReportIconKind.SmallType => TypeSpriteUtil.GetTypeSpriteIconSmall((byte)id),
        ReportIconKind.Ball => SpriteUtil.GetBallSprite((byte)id),
        ReportIconKind.Item => SpriteUtil.GetItemSpriteA(id) ?? SpriteUtil.GetItemSprite(id),
        ReportIconKind.Ribbon => RibbonSpriteUtil.GetRibbonSprite((RibbonIndex)id),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
