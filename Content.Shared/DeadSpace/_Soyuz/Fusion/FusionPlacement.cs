// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Content.Shared.Construction;
using Content.Shared.Construction.Components;
using Content.Shared.Construction.Conditions;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using JetBrains.Annotations;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;

namespace Content.Shared.DeadSpace._Soyuz.Fusion;

public enum FusionStructureKind : byte { Chamber, Converter, Separator, Console }

[RegisterComponent, NetworkedComponent]
public sealed partial class FusionStructureComponent : Component
{
    [DataField(required: true)] public FusionStructureKind Kind;
    [DataField] public bool Frame;
}

[UsedImplicitly, DataDefinition]
public sealed partial class FusionPlacement : IConstructionCondition
{
    [DataField(required: true)] public FusionStructureKind Kind;

    public bool Condition(EntityUid user, EntityCoordinates location, Direction direction) =>
        IoCManager.Resolve<IEntityManager>().System<FusionPlacementSystem>().CanPlace(Kind, location, direction);

    public ConstructionGuideEntry GenerateGuideEntry() => new()
    {
        Localization = FusionPlacementSystem.Reason(Kind),
    };
}

public sealed class FusionPlacementSystem : EntitySystem
{
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly TurfSystem _turf = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<FusionStructureComponent, AnchorAttemptEvent>(OnAnchor);
        SubscribeLocalEvent<FusionStructureComponent, UserAnchoredEvent>(OnAnchored);
    }

    public static string Reason(FusionStructureKind kind) => kind switch
    {
        FusionStructureKind.Chamber => "fusion-frame-area-chamber",
        FusionStructureKind.Converter => "fusion-frame-contact",
        FusionStructureKind.Console => "fusion-frame-area-console",
        _ => "fusion-frame-area-separator",
    };

    private void OnAnchor(EntityUid uid, FusionStructureComponent part, AnchorAttemptEvent args)
    {
        if (ValidPosition(uid, part))
            return;

        args.FailMessage = Reason(part.Kind);
        args.Cancel();
    }

    private void OnAnchored(EntityUid uid, FusionStructureComponent part, UserAnchoredEvent args)
    {
        // The player can rotate or drag the module while the wrench action runs.
        if (part.Kind == FusionStructureKind.Converter && !ValidPosition(uid, part))
            _transform.Unanchor(uid, Transform(uid));
    }

    public bool ValidPosition(EntityUid uid, FusionStructureComponent part)
    {
        var xform = Transform(uid);
        return CanPlace(part.Kind, xform.Coordinates, xform.LocalRotation.GetCardinalDir(), uid);
    }

    // Number of tiles on either side of the central tile, in grid coordinates.
    private static Vector2i HalfTiles(FusionStructureKind kind, Direction direction) => kind switch
    {
        FusionStructureKind.Chamber => new Vector2i(2, 2),
        FusionStructureKind.Console => Vector2i.Zero,
        _ => direction.ToIntVec().Y == 0 ? new Vector2i(0, 1) : new Vector2i(1, 0),
    };

    private static Vector2 HalfSize(Vector2i half, MapGridComponent grid) =>
        ((Vector2) half + new Vector2(0.46f)) * grid.TileSize;

    // A construction ghost has no physics body. Use the same footprint as the solid frame.
    public bool CanReach(EntityUid user, FusionStructureKind kind, EntityCoordinates location, Direction direction)
    {
        if (!_turf.TryGetTileRef(location, out var tile) ||
            !TryComp(tile.Value.GridUid, out MapGridComponent? grid))
            return false;

        var gridId = tile.Value.GridUid;
        var center = ((Vector2) tile.Value.GridIndices + new Vector2(0.5f)) * grid.TileSize;
        var extent = HalfSize(HalfTiles(kind, direction), grid);
        var local = Vector2.Transform(_transform.GetWorldPosition(user), _transform.GetInvWorldMatrix(gridId));
        var nearest = Vector2.Clamp(local, center - extent, center + extent);
        return _interaction.InRangeUnobstructed(user, new EntityCoordinates(gridId, nearest));
    }

    public bool CanPlace(FusionStructureKind kind, EntityCoordinates location, Direction direction,
        EntityUid? existing = null)
    {
        if (!_turf.TryGetTileRef(location, out var tile) ||
            !TryComp(tile.Value.GridUid, out MapGridComponent? grid))
            return false;

        var gridId = tile.Value.GridUid;
        var center = tile.Value.GridIndices;
        var forward = direction.ToIntVec();
        if (Math.Abs(forward.X) + Math.Abs(forward.Y) != 1)
            return false;

        // The unrotated converter's copper contacts face south.
        if (kind == FusionStructureKind.Converter)
        {
            var found = false;
            foreach (var other in _map.GetAnchoredEntities(gridId, grid, center + forward * 3))
            {
                if (!TryComp(other, out FusionStructureComponent? chamber) || chamber.Frame ||
                    chamber.Kind != FusionStructureKind.Chamber || TerminatingOrDeleted(other))
                    continue;

                found = true;
                break;
            }
            if (!found)
                return false;
        }

        var half = HalfTiles(kind, direction);
        for (var x = -half.X; x <= half.X; x++)
        for (var y = -half.Y; y <= half.Y; y++)
        {
            if (!_map.TryGetTileRef(gridId, grid, center + new Vector2i(x, y), out var floor) ||
                floor.Tile.IsEmpty || _turf.IsSpace(floor) || !_turf.GetContentTileDefinition(floor).Sturdy)
                return false;
        }

        // Keep the entire footprint clear from the first solid stage, including during the build delay.
        var (_, rotation, matrix) = _transform.GetWorldPositionRotationMatrix(gridId);
        var pos = Vector2.Transform(((Vector2) center + new Vector2(0.5f)) * grid.TileSize, matrix);
        var extent = HalfSize(half, grid);
        var bounds = new Box2Rotated(new Box2(pos - extent, pos + extent), rotation, pos);
        foreach (var other in _lookup.GetEntitiesIntersecting(gridId, bounds, LookupFlags.Static | LookupFlags.Dynamic | LookupFlags.Sensors))
        {
            if (other == existing || TerminatingOrDeleted(other))
                continue;
            if (HasComp<FusionStructureComponent>(other) || HasComp<MobStateComponent>(other))
                return false;
            if (!TryComp(other, out FixturesComponent? fixtures))
                continue;
            foreach (var fixture in fixtures.Fixtures.Values)
            {
                if (fixture.Hard && (fixture.CollisionLayer & (int) CollisionGroup.MachineMask) != 0)
                    return false;
            }
        }

        return true;
    }
}
