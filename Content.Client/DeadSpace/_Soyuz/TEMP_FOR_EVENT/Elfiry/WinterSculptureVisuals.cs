// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;

public sealed partial class WinterSculptureVisuals : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private IClyde _clyde = default!;

    private readonly Dictionary<int, WinterRelief> _projections = new();
    private readonly Dictionary<EntityUid, (int Revision, byte Facing, OwnedTexture Texture)> _textures = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WinterSculptureComponent, ComponentStartup>(Refresh);
        SubscribeLocalEvent<WinterSculptureComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WinterSculptureComponent, ComponentShutdown>(OnRemove);
    }

    private void OnState(Entity<WinterSculptureComponent> ent, ref AfterAutoHandleStateEvent args) => Render(ent);
    private void Refresh(Entity<WinterSculptureComponent> ent, ref ComponentStartup args) => Render(ent);

    private void Render(Entity<WinterSculptureComponent> ent)
    {
        if (IsClientSide(ent.Owner) || !TryComp<SpriteComponent>(ent.Owner, out var sprite) ||
            !_sprites.LayerMapTryGet((ent.Owner, sprite), WinterSculptureLayers.Model, out var layer, false))
            return;

        if (_textures.TryGetValue(ent.Owner, out var old) && old.Revision == ent.Comp.Revision &&
            old.Facing == ent.Comp.Facing)
            return;

        var empty = ent.Comp.Model.Length == 0;
        _sprites.LayerSetVisible((ent.Owner, sprite), WinterSculptureLayers.Blank, empty);
        _sprites.LayerSetVisible((ent.Owner, sprite), layer, !empty);
        if (empty)
        {
            _sprites.LayerSetTexture((ent.Owner, sprite), layer, Texture.Transparent);
            if (_textures.Remove(ent.Owner, out var removed))
                removed.Texture.Dispose();
            return;
        }

        if (!_projections.TryGetValue(ent.Comp.Side, out var projection))
            _projections[ent.Comp.Side] = projection = new WinterRelief(ent.Comp.Side);
        projection.Rotation = ent.Comp.Facing * 90;
        using var image = projection.Render(WinterVoxels.Read(ent.Comp), ent.Comp.Side, false);
        var texture = old.Texture;
        if (texture == null)
        {
            texture = _clyde.LoadTextureFromImage(image, "winter-sculpture");
            _sprites.LayerSetTexture((ent.Owner, sprite), layer, texture);
            _sprites.LayerSetScale((ent.Owner, sprite), layer, new Vector2(32f / projection.Width));
        }
        else
            texture.SetSubImage(Vector2i.Zero, image);
        _textures[ent.Owner] = (ent.Comp.Revision, ent.Comp.Facing, texture);
    }

    private void OnRemove(Entity<WinterSculptureComponent> ent, ref ComponentShutdown args)
    {
        if (!_textures.Remove(ent.Owner, out var cached))
            return;
        if (TryComp<SpriteComponent>(ent.Owner, out var sprite) &&
            _sprites.LayerMapTryGet((ent.Owner, sprite), WinterSculptureLayers.Model, out var layer, false))
            _sprites.LayerSetTexture((ent.Owner, sprite), layer, Texture.Transparent);
        cached.Texture.Dispose();
    }

    public override void Shutdown()
    {
        foreach (var entry in _textures.Values)
            entry.Texture.Dispose();
        _textures.Clear();
        base.Shutdown();
    }
}
