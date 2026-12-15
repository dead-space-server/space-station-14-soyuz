// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using System.Numerics;
using System.Linq;
using Content.Shared.DeadSpace.TEMP_FOR_EVENT.Elfiry;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client.DeadSpace.TEMP_FOR_EVENT.Elfiry;

public sealed class ElfiryPaintingDrawingSystem : EntitySystem
{
    [Dependency] private readonly SpriteSystem _sprite = default!;
    [Dependency] private readonly IClyde _clyde = default!;

    private readonly Dictionary<EntityUid, (int Revision, int Cell, OwnedTexture Texture)> _textures = new();
    private readonly Dictionary<(EntityUid Canvas, EntityUid Artist), (int Revision, uint[] Pixels)> _drafts = new();

    // Forced UI closure (e.g. moving away) can revoke server access before a save can be sent.
    internal void RememberDraft(EntityUid canvas, EntityUid artist, int revision, uint[] pixels)
    {
        if (_drafts.Count >= 32)
            _drafts.Remove(_drafts.Keys.First());
        _drafts[(canvas, artist)] = (revision, pixels);
    }

    internal uint[]? TakeDraft(EntityUid canvas, EntityUid artist, int revision)
    {
        return _drafts.Remove((canvas, artist), out var draft) && draft.Revision == revision
            ? draft.Pixels
            : null;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ElfiryPaintingComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ElfiryPaintingComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<ElfiryPaintingComponent, ComponentShutdown>(OnShutdown);
    }

    public override void Shutdown()
    {
        foreach (var entry in _textures.Values)
            entry.Texture.Dispose();
        _textures.Clear();
        _drafts.Clear();
        base.Shutdown();
    }

    private void OnStartup(Entity<ElfiryPaintingComponent> ent, ref ComponentStartup args) => UpdateDrawing(ent);
    private void OnState(Entity<ElfiryPaintingComponent> ent, ref AfterAutoHandleStateEvent args) => UpdateDrawing(ent);

    private void OnShutdown(Entity<ElfiryPaintingComponent> ent, ref ComponentShutdown args)
    {
        if (!_textures.Remove(ent.Owner, out var old))
            return;

        if (TryComp<SpriteComponent>(ent.Owner, out var sprite) &&
            _sprite.LayerMapTryGet((ent.Owner, sprite), ElfiryPaintingVisualLayers.Drawing, out var layer, false))
        {
            _sprite.LayerSetTexture((ent.Owner, sprite), layer, Texture.Transparent);
            _sprite.LayerSetVisible((ent.Owner, sprite), layer, false);
        }
        old.Texture.Dispose();
    }

    private void UpdateDrawing(Entity<ElfiryPaintingComponent> ent)
    {
        // Construction copies a temporary sprite and deletes its owner. Keep previews on the static paper layer.
        if (IsClientSide(ent.Owner) ||
            !TryComp<SpriteComponent>(ent.Owner, out var sprite) ||
            !_sprite.LayerMapTryGet((ent.Owner, sprite), ElfiryPaintingVisualLayers.Drawing, out var layer, false))
            return;

        if (_textures.TryGetValue(ent.Owner, out var cached) && cached.Revision == ent.Comp.DrawingRevision &&
            cached.Cell == ent.Comp.Cell)
            return;

        if (!ElfiryPaintingDrawing.IsValid(ent.Comp.Pixels) || !ent.Comp.Mural && ent.Comp.Pixels.Length == 0)
        {
            _sprite.LayerSetTexture((ent.Owner, sprite), layer, Texture.Transparent);
            _sprite.LayerSetVisible((ent.Owner, sprite), layer, false);
            if (_textures.Remove(ent.Owner, out var old))
                old.Texture.Dispose();
            return;
        }

        var mural = ent.Comp.Mural;
        var width = ElfiryPaintingDrawing.Width;
        var height = ElfiryPaintingDrawing.Height;
        using var image = new Image<Rgba32>(width, height);
        if (mural && ent.Comp.Pixels.Length == 0)
        {
            // Only empty panels display coordinates. Artwork covers the entire tile.
            DrawCellName(image, ent.Comp.CellName);
        }
        else
        {
            for (var i = 0; i < width * height; i++)
            {
                var pixel = ent.Comp.Pixels[i];
                image[i % width, i / width] = pixel == 0
                    ? new Rgba32(255, 255, 255, 255)
                    : new Rgba32((byte) (pixel >> 24), (byte) (pixel >> 16), (byte) (pixel >> 8), 255);
            }
        }

        var texture = _clyde.LoadTextureFromImage(image, "handmade-poster");
        _sprite.LayerSetTexture((ent.Owner, sprite), layer, texture);
        // The centered paper in blank.png spans 22 x 28 pixels of the 32 x 32 sprite.
        var scale = mural ? new Vector2(0.4f) : new Vector2(22f / width, 28f / height);
        _sprite.LayerSetScale((ent.Owner, sprite), layer, scale);
        _sprite.LayerSetVisible((ent.Owner, sprite), layer, true);
        _textures[ent.Owner] = (ent.Comp.DrawingRevision, ent.Comp.Cell, texture);
        cached.Texture?.Dispose();
    }

    private static void DrawCellName(Image<Rgba32> image, string name)
    {
        // Five columns per glyph, drawn once per blank panel rather than in a per-frame overlay.
        for (var index = 0; index < name.Length; index++)
        {
            var rows = name[index] switch
            {
                'A' => "01110100011000111111100011000110001",
                'B' => "11110100011000111110100011000111110",
                'C' => "01111100001000010000100001000001111",
                'D' => "11110100011000110001100011000111110",
                'E' => "11111100001000011110100001000011111",
                '1' => "00100011000010000100001000010001110",
                '2' => "01110100010000100010001000100011111",
                '3' => "11110000010000101110000010000111110",
                '4' => "00010001100101010010111110001000010",
                '5' => "11111100001000011110000010000111110",
                _ => string.Empty,
            };
            for (var i = 0; i < rows.Length; i++)
            {
                if (rows[i] == '0')
                    continue;
                var x = 16 + index * 28 + i % 5 * 4;
                var y = 38 + i / 5 * 4;
                for (var pixel = 0; pixel < 16; pixel++)
                    image[x + pixel % 4, y + pixel / 4] = new Rgba32(62, 80, 95, 255);
            }
        }
    }
}

internal static class ElfiryPaintingTextures
{
    public static Image<Rgba32> CreateImage(uint[] pixels)
    {
        var scale = Math.Max(1, ElfiryPaintingDrawing.Scale(pixels.Length));
        var image = new Image<Rgba32>(ElfiryPaintingDrawing.Width * scale, ElfiryPaintingDrawing.Height * scale);
        if (pixels.Length != image.Width * image.Height)
            return image;

        for (var y = 0; y < image.Height; y++)
        for (var x = 0; x < image.Width; x++)
        {
            var pixel = pixels[y * image.Width + x];
            image[x, y] = new Rgba32((byte) (pixel >> 24), (byte) (pixel >> 16),
                (byte) (pixel >> 8), (byte) pixel);
        }
        return image;
    }
}
