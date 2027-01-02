using Content.Shared.DeadSpace._Soyuz.Berserk;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client.DeadSpace._Soyuz.Berserk;

public sealed partial class BerserkBodyVisualSystem : EntitySystem
{

    private static readonly ResPath SpritePath =
        new("/Textures/_DeadSpace/_Soyuz/Objects/Specific/Medical/berserk/back.rsi");

    private const string SpriteState = "body";
    private const string OuterClothingSlot = "outerClothing";

    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BerserkBodyVisualComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<BerserkBodyVisualComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(Entity<BerserkBodyVisualComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite) ||
            _sprite.LayerMapTryGet((ent.Owner, sprite), BerserkBodyVisualLayers.Body, out _, false) ||
            !_sprite.LayerMapTryGet((ent.Owner, sprite), OuterClothingSlot, out var outerClothingLayer, false))
        {
            return;
        }

        var layer = _sprite.AddLayer(
            (ent.Owner, sprite),
            new SpriteSpecifier.Rsi(SpritePath, SpriteState),
            outerClothingLayer);

        _sprite.LayerMapSet((ent.Owner, sprite), BerserkBodyVisualLayers.Body, layer);
        sprite.LayerSetShader(layer, "unshaded");
    }

    private void OnShutdown(Entity<BerserkBodyVisualComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite) &&
            _sprite.LayerMapTryGet((ent.Owner, sprite), BerserkBodyVisualLayers.Body, out _, false))
        {
            _sprite.RemoveLayer((ent.Owner, sprite), BerserkBodyVisualLayers.Body);
        }
    }

    private enum BerserkBodyVisualLayers : byte
    {
        Body,
    }
}
