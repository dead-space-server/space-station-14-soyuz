// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using System.Numerics;
using Robust.Shared.Player;
using Content.Shared.ActionBlocker;
using Content.Shared.Burial.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.StepTrigger.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;

[RegisterComponent, NetworkedComponent]
public sealed partial class WinterSnowblowerComponent : Component
{
    [DataField] public bool Wide = true;
    public TimeSpan NextSpray;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class WinterSnowComponent : Component
{
    [DataField] public int Depth = 1;
    [DataField] public bool Tracks;
}

[RegisterComponent]
public sealed partial class WinterSnowStepComponent : Component
{
    public TimeSpan NextCrunch;
}

[Serializable, NetSerializable]
public enum WinterSnowVisuals : byte { Depth, Tracks, Drift }

[Serializable, NetSerializable]
public sealed class WinterSprayEvent(NetCoordinates start, NetCoordinates[] ends) : EntityEventArgs
{
    public readonly NetCoordinates Start = start;
    public readonly NetCoordinates[] Ends = ends;
}

[Serializable, NetSerializable]
public sealed class WinterRepeatSpray(NetCoordinates target) : EntityEventArgs
{
    public readonly NetCoordinates Target = target;
}

public sealed partial class WinterSnowSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    [Dependency] private SpeedModifierContactsSystem _slows = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private FixtureSystem _fixtures = default!;

    public const int FullCover = 8;
    public const int MaxDepth = FullCover + 7;
    private readonly HashSet<EntityUid> _contacts = new();
    private readonly record struct Drop(EntityUid Grid, Vector2i Tile, TimeSpan Arrival);

    // Robust's queue is a max-heap. Earlier landings have higher priority.
    private readonly Robust.Shared.Utility.PriorityQueue<Drop> _drops =
        new(Comparer<Drop>.Create(static (a, b) => b.Arrival.CompareTo(a.Arrival)));
    private static readonly ProtoId<StackPrototype> SnowStack = "Snow";
    private static readonly SoundSpecifier Scoop =
        new SoundPathSpecifier("/Audio/_DeadSpace/Items/Handing/materials/snow_pickup.ogg");
    private static readonly EntProtoId Snow = "SoyuzWinterSnow";
    private static readonly EntProtoId Block = "BlockSnow1";
    private static readonly SoundSpecifier Footstep = new SoundCollectionSpecifier("FootstepSnow");
    private static readonly SoundSpecifier Dig = new SoundPathSpecifier("/Audio/Items/shovel_dig.ogg");
    private static readonly SoundSpecifier Spray = new SoundPathSpecifier("/Audio/Effects/spray2.ogg");

    public override void Initialize()
    {
        base.Initialize();
        if (_net.IsServer)
            SubscribeNetworkEvent<WinterRepeatSpray>(OnRepeat);
        SubscribeLocalEvent<WinterSnowblowerComponent, UseInHandEvent>(OnMode);
        SubscribeLocalEvent<WinterSnowblowerComponent, AfterInteractEvent>(OnSpray);
        SubscribeLocalEvent<WinterSnowComponent, InteractUsingEvent>(OnShovel);
        SubscribeLocalEvent<WinterSnowComponent, InteractHandEvent>(OnHand);
        SubscribeLocalEvent<WinterSnowComponent, StepTriggerAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WinterSnowComponent, StepTriggeredOnEvent>(OnStep);
    }

    private void OnMode(Entity<WinterSnowblowerComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        if (!_net.IsServer)
            return;
        ent.Comp.Wide = !ent.Comp.Wide;
        _popup.PopupEntity(Loc.GetString(ent.Comp.Wide ? "winter-wide" : "winter-spot"), ent.Owner, args.User);
    }

    private void OnRepeat(WinterRepeatSpray msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user ||
            _hands.GetActiveItem(user) is not { } tool ||
            !TryComp<WinterSnowblowerComponent>(tool, out var blower) ||
            _time.CurTime < blower.NextSpray || !_blocker.CanInteract(user, tool))
            return;

        var target = GetCoordinates(msg.Target);
        if (!target.IsValid(EntityManager) || !float.IsFinite(target.Position.LengthSquared()))
            return;
        var interaction = new AfterInteractEvent(user, tool, null, target, false);
        OnSpray((tool, blower), ref interaction);
    }

    private void OnSpray(Entity<WinterSnowblowerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !_net.IsServer || _time.CurTime < ent.Comp.NextSpray ||
            !args.ClickLocation.IsValid(EntityManager))
            return;

        args.Handled = true;
        ent.Comp.NextSpray = _time.CurTime + TimeSpan.FromSeconds(0.35);
        var origin = _transform.GetMapCoordinates(args.User);
        var aim = _transform.ToMapCoordinates(args.ClickLocation);
        if (aim.MapId != origin.MapId || !_map.TryFindGridAt(origin, out var gridUid, out var grid))
            return;

        var start = _transform.ToCoordinates(gridUid, origin);
        var delta = _transform.ToCoordinates(gridUid, aim).Position - start.Position;
        var length = Math.Min(4f, delta.Length());
        var forward = length < 0.01f ? Vector2.Zero : Vector2.Normalize(delta);
        var across = new Vector2(-forward.Y, forward.X);
        var tiles = new HashSet<Vector2i>();
        var ends = new List<NetCoordinates>();
        // Sample a fan on the local grid. Each tile gets at most one layer per burst.
        var steps = Math.Max(1, (int) MathF.Ceiling(length * 2));
        for (var i = 1; i <= steps; i++)
        {
            var distance = length * i / steps;
            var width = ent.Comp.Wide && distance >= 1.5f ? 1 : 0;
            for (var lane = -width; lane <= width; lane++)
            {
                var point = start.Offset((forward + across * (lane * 0.32f)) * distance);
                var tile = _map.CoordinatesToTile(gridUid, grid, point);
                if (!tiles.Add(tile) || !CanLand(gridUid, grid, tile))
                    continue;

                var end = _map.GridTileToLocal(gridUid, grid, tile);
                if (!_interaction.InRangeUnobstructed(args.User, end, 4.8f))
                    continue;
                ends.Add(GetNetCoordinates(end));
                var travel = Vector2.Distance(start.Position, end.Position);
                if (travel < 0.8f)
                    Cover(end, gridUid, grid, tile);
                else
                    _drops.Add(new Drop(gridUid, tile, _time.CurTime + TimeSpan.FromSeconds(travel / 12f)));
            }
        }

        if (ends.Count == 0)
            return;
        _audio.PlayPvs(Spray, args.User, AudioParams.Default.WithVolume(-1));
        RaiseNetworkEvent(new WinterSprayEvent(GetNetCoordinates(start), ends.ToArray()),
            Filter.Pvs(args.User, entityManager: EntityManager));
    }

    private bool CanLand(EntityUid uid, MapGridComponent grid, Vector2i pos)
        => _map.TryGetTileRef(uid, grid, pos, out var tile) && !tile.Tile.IsEmpty &&
           !_turf.IsTileBlocked(tile, CollisionGroup.Impassable);

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        while (_drops.Count > 0 && _drops.Peek().Arrival <= _time.CurTime)
        {
            var drop = _drops.Take();
            if (TryComp<MapGridComponent>(drop.Grid, out var grid) && CanLand(drop.Grid, grid, drop.Tile))
                Cover(_map.GridTileToLocal(drop.Grid, grid, drop.Tile), drop.Grid, grid, drop.Tile);
        }
    }

    private void Cover(EntityCoordinates coords, EntityUid gridUid, MapGridComponent grid, Vector2i pos)
    {
        foreach (var uid in _map.GetAnchoredEntities(gridUid, grid, pos))
        {
            if (!TryComp<WinterSnowComponent>(uid, out var snow))
                continue;
            if (snow.Depth <= 0 || snow.Depth == MaxDepth && !snow.Tracks)
                return;
            if (snow.Depth == MaxDepth - 1 && Occupied(uid))
                return;
            SetDepth((uid, snow), Math.Min(MaxDepth, snow.Depth + 1));
            snow.Tracks = false;
            _appearance.SetData(uid, WinterSnowVisuals.Tracks, false);
            return;
        }

        SpawnAtPosition(Snow, coords);
    }

    private bool Occupied(EntityUid uid)
    {
        _contacts.Clear();
        _physics.GetContactingEntities((uid, null), _contacts);
        foreach (var other in _contacts)
        {
            if (HasComp<MovementSpeedModifierComponent>(other))
                return true;
        }
        return false;
    }

    private void SetDepth(Entity<WinterSnowComponent> ent, int depth)
    {
        var old = ent.Comp.Depth;
        if (depth == old)
            return;

        ent.Comp.Depth = depth;
        if (depth == 0)
        {
            QueueDel(ent.Owner);
            return;
        }

        _appearance.SetData(ent.Owner, WinterSnowVisuals.Depth, Math.Min(depth, FullCover));
        if (depth <= FullCover && old <= FullCover)
            return;

        var height = depth - FullCover;
        _appearance.SetData(ent.Owner, WinterSnowVisuals.Drift, height);
        if ((old == MaxDepth || depth == MaxDepth) &&
            _fixtures.GetFixtureOrNull(ent.Owner, "snow") is { } fixture)
            _physics.SetHard(ent.Owner, fixture, depth == MaxDepth);

        if (height <= 0)
        {
            RemComp<SpeedModifierContactsComponent>(ent.Owner);
            return;
        }

        // The soft fixture already existed before the drift formed. Include standing occupants.
        if (old == FullCover)
        {
            EnsureComp<SpeedModifierContactsComponent>(ent.Owner);
            _contacts.Clear();
            _physics.GetContactingEntities((ent.Owner, null), _contacts);
            foreach (var other in _contacts)
                _slows.AddModifiedEntity(other);
        }
        var speed = height switch
        {
            <= 2 => 0.95f,
            <= 4 => 0.85f,
            _ => 0.70f,
        };
        _slows.ChangeSpeedModifiers(ent.Owner, speed);
    }

    private void OnAttempt(Entity<WinterSnowComponent> ent, ref StepTriggerAttemptEvent args)
        => args.Continue = true;

    private void OnStep(Entity<WinterSnowComponent> ent, ref StepTriggeredOnEvent args)
    {
        if (!_net.IsServer || ent.Comp.Depth == 0)
            return;
        // Adjacent snow tiles can trigger together, especially on diagonal runs.
        var step = EnsureComp<WinterSnowStepComponent>(args.Tripper);
        if (_time.CurTime >= step.NextCrunch)
        {
            step.NextCrunch = _time.CurTime + TimeSpan.FromSeconds(0.4);
            _audio.PlayPvs(Footstep, args.Tripper, AudioParams.Default.WithVolume(-3));
        }

        if (ent.Comp.Tracks)
            return;
        ent.Comp.Tracks = true;
        _appearance.SetData(ent.Owner, WinterSnowVisuals.Tracks, true);
    }

    private void OnHand(Entity<WinterSnowComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !_net.IsServer || TerminatingOrDeleted(ent.Owner) || ent.Comp.Depth <= 0)
            return;
        args.Handled = true;
        var block = SpawnAtPosition(Block, Transform(ent.Owner).Coordinates);
        _hands.TryPickupAnyHand(args.User, block);
        TakeLayer(ent, args.User);
    }

    private void TakeLayer(Entity<WinterSnowComponent> ent, EntityUid user)
    {
        _audio.PlayPvs(Scoop, user);
        SetDepth(ent, ent.Comp.Depth - 1);
    }

    private void OnShovel(Entity<WinterSnowComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_net.IsServer || TerminatingOrDeleted(ent.Owner) || ent.Comp.Depth <= 0)
            return;
        if (TryComp<StackComponent>(args.Used, out var stack) && stack.StackTypeId == SnowStack)
        {
            args.Handled = true;
            if (_stacks.GetAvailableSpace(stack) <= 0)
                return;
            _stacks.SetCount((args.Used, stack), _stacks.GetCount((args.Used, stack)) + 1);
            TakeLayer(ent, args.User);
            return;
        }
        if (!HasComp<ShovelComponent>(args.Used))
            return;
        args.Handled = true;
        var block = SpawnAtPosition(Block, Transform(ent.Owner).Coordinates);
        _stacks.SetCount((block, null), ent.Comp.Depth);
        _audio.PlayPvs(Dig, args.User);
        SetDepth(ent, 0);
    }
}
