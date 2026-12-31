// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Client.Examine;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using Offset = Robust.Client.GameObjects.SpriteComponent.DirectionOffset;
using Robust.Shared.Prototypes;

namespace Content.Client.DeadSpace._Soyuz.Fusion;

// Like the TEG circulator, show the connections only to the player examining the machine.
public sealed partial class FusionPortSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly EntProtoId Chamber = "SoyuzFusionChamberPorts";
    private static readonly EntProtoId Converter = "SoyuzNeutronConverterPorts";

    public override void Initialize()
    {
        SubscribeLocalEvent<FusionStructureComponent, ClientExaminedEvent>(OnExamined);
        SubscribeLocalEvent<FusionStructureComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<FusionStructureComponent, MoveEvent>(OnMove);
    }

    private static bool HasPorts(FusionStructureComponent component) =>
        !component.Frame && component.Kind is FusionStructureKind.Chamber or FusionStructureKind.Converter;

    private void OnStartup(EntityUid uid, FusionStructureComponent component, ComponentStartup args)
    {
        if (!HasPorts(component) || !TryComp<SpriteComponent>(uid, out var sprite))
            return;

        // As on ordinary pipes, select the directional frame instead of rotating the
        // five-pixel connector around the centre of an even-sized tile.
        if (component.Kind == FusionStructureKind.Chamber)
        {
            _sprite.LayerSetDirOffset((uid, sprite), "deuteriumPort", Offset.Clockwise);
            _sprite.LayerSetDirOffset((uid, sprite), "tritiumPort", Offset.CounterClockwise);
            _sprite.LayerSetDirOffset((uid, sprite), "heliumPort", Offset.CounterClockwise);
        }
        else
        {
            _sprite.LayerSetDirOffset((uid, sprite), "inletPort", Offset.Flip);
            _sprite.LayerSetDirOffset((uid, sprite), "outletPort", Offset.Flip);
        }

        AlignCable(uid, sprite, component.Kind, Transform(uid).LocalRotation);
    }

    private void OnMove(EntityUid uid, FusionStructureComponent component, ref MoveEvent args)
    {
        if (args.OldRotation != args.NewRotation && HasPorts(component) &&
            TryComp<SpriteComponent>(uid, out var sprite))
            AlignCable(uid, sprite, component.Kind, args.NewRotation);
    }

    private void AlignCable(EntityUid uid, SpriteComponent sprite, FusionStructureKind kind, Angle rotation)
    {
        // HV cables are drawn in grid space. Keep the port position on the machine,
        // but draw its off-centre terminal in the same orientation as the cable.
        var facing = kind == FusionStructureKind.Chamber ? Direction.West : Direction.North;
        var state = (rotation + facing.ToAngle()).GetCardinalDir() switch
        {
            Direction.North => "hvcable_1",
            Direction.South => "hvcable_2",
            Direction.East => "hvcable_4",
            _ => "hvcable_8",
        };
        _sprite.LayerSetRotation((uid, sprite), "powerPort", -rotation);
        _sprite.LayerSetRsiState((uid, sprite), "powerPort", state);
    }

    private void OnExamined(EntityUid uid, FusionStructureComponent component, ClientExaminedEvent args)
    {
        if (!HasPorts(component))
            return;

        SpawnAttachedTo(component.Kind == FusionStructureKind.Chamber ? Chamber : Converter, new EntityCoordinates(uid, 0, 0));
    }
}
