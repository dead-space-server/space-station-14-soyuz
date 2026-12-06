// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT

using System.Linq;
using System.Numerics;
using Content.Shared.Throwing;
using Content.Shared.Trigger.Components;
using Content.Shared.Trigger.Systems;
using Content.Shared.Prying.Systems;
using Content.Shared.Prying.Components;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Explosion.Components;
using Content.Shared.Physics;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server.DeadSpace._Soyuz.MilitiaOperations;

public sealed partial class MilitiaOperationSystem
{
    [Dependency] private readonly ThrowingSystem _throwing = default!;
    [Dependency] private readonly ThrownItemSystem _thrownItems = default!;
    [Dependency] private readonly TriggerSystem _trigger = default!;
    [Dependency] private readonly PryingSystem _prying = default!;
    [Dependency] private readonly SharedCuffableSystem _restraints = default!;
    private TimeSpan _nextSquadGrenade;
    private static readonly PhysShapeCircle GrenadeFlightShape = new(0.25f);

    private bool IsRestrained(EntityUid uid)
        => TryComp<CuffableComponent>(uid, out var cuffs) && _restraints.IsCuffed((uid, cuffs), requireFullyCuffed: false);

    public bool NeedsUncuff(EntityUid uid)
        => AvailableActor(uid, out _) && IsRestrained(uid);

    public HTNOperatorStatus UncuffActor(EntityUid uid)
    {
        if (!AvailableActor(uid, out _))
            return HTNOperatorStatus.Failed;
        if (!IsRestrained(uid))
            return HTNOperatorStatus.Finished;
        _steering.Unregister(uid);
        EndGuard(uid);
        IReadOnlyDictionary<ushort, Content.Shared.DoAfter.DoAfter> running = Comp<DoAfterComponent>(uid).DoAfters;
        if (!running.Values.Any(action => action.Args.Event is UnCuffDoAfterEvent && _doAfter.IsRunning(action.Id)))
            _restraints.TryUncuff(uid, uid);
        return HTNOperatorStatus.Continuing;
    }

    private bool OnDefensiveGrid(EntityUid uid, EntityCoordinates coordinates)
    {
        if (!coordinates.IsValid(EntityManager))
            return false;
        if (_turf.GetTileRef(coordinates) is not { } tile)
            return false;
        var home = Comp<MilitiaOperationActorComponent>(uid).DefensivePosition;
        if (!home.IsValid(EntityManager))
            return false;
        if (_turf.GetTileRef(home) is { } homeTile && tile.GridUid == homeTile.GridUid)
            return true;
        return TryComp<MilitiaOperationEnemyComponent>(uid, out var actor) && actor.Operation != Guid.Empty &&
            TryComp<MilitiaOperationGridComponent>(tile.GridUid, out var grid) &&
            grid.Operation == actor.Operation && grid.Controller == actor.Controller;
    }

    private EntityUid? DoorUser(EntityUid uid, EntityUid door)
        => !HasComp<FirelockComponent>(door) && TryComp<MilitiaOperationEnemyComponent>(uid, out var actor) && actor.Operation != Guid.Empty &&
           Transform(door).GridUid is { } gridUid && TryComp<MilitiaOperationGridComponent>(gridUid, out var grid) &&
           grid.Operation == actor.Operation && grid.Controller == actor.Controller ? null : uid;

    private bool CanPryRouteDoor(EntityUid uid, EntityUid door)
        => TryComp<MilitiaOperationActorComponent>(uid, out var actor) && OwnsItem(uid, actor.PryTool) &&
           TryComp<PryingComponent>(actor.PryTool, out var tool) && tool.Enabled && _prying.CanPry(door, uid, out _, tool);

    private HTNOperatorStatus PryRouteDoor(EntityUid uid, EntityUid door)
    {
        var actor = Comp<MilitiaOperationActorComponent>(uid);
        EndGuard(uid);
        if (!EquipOwnedItem(uid, actor, actor.PryTool, false))
            return HTNOperatorStatus.Failed;
        _steering.Unregister(uid);
        DoAfterId? id = null;
        var started = false;
        try
        {
            if (!_prying.TryPry(door, uid, out id, actor.PryTool) || id == null)
                return HTNOperatorStatus.Failed;
            actor.DoorPry = id;
            started = true;
            return HTNOperatorStatus.Continuing;
        }
        catch (Exception exception)
        {
            _log.Error($"Militia door action failed for {uid}: {exception}");
            return HTNOperatorStatus.Failed;
        }
        finally
        {
            if (!started)
            {
                if (id is { } failed && _doAfter.GetStatus(failed) == DoAfterStatus.Running)
                    _doAfter.Cancel(uid, failed.Index, null);
                ArmActor(uid);
            }
        }
    }

    private void EndRoutePry(EntityUid uid)
    {
        if (!TryComp<MilitiaOperationActorComponent>(uid, out var actor))
            return;
        actor.OpeningRouteDoor = null;
        if (actor.DoorPry is not { } id)
            return;
        actor.DoorPry = null;
        if (_doAfter.GetStatus(id) == DoAfterStatus.Running)
            _doAfter.Cancel(uid, id.Index, null);
        if (actor.Patient.IsValid() && OwnsItem(uid, actor.Treatment))
            EquipOwnedItem(uid, actor, actor.Treatment, false);
        else
            ArmActor(uid);
    }

    public MilitiaSquadPlan? RunningSquadPlan(EntityUid uid, MilitiaSquadOrder order)
        => TryComp<MilitiaOperationActorComponent>(uid, out var actor) && ReferenceEquals(actor.RunningSquadOrder, order)
            ? new MilitiaSquadPlan(order, actor.SquadPosition, actor.SquadRoute.Skip(actor.SquadRouteIndex).ToArray(), actor.RetreatDoors)
            : null;

    private void TrySquadGrenade(EntityUid uid)
    {
        if (!SquadMember(uid) || !TryComp<MilitiaOperationActorComponent>(uid, out var actor) ||
            actor.Medic && (actor.DamageThreatUntil <= _timing.CurTime || actor.TriageRequired) || !OwnsItem(uid, actor.Webbing) ||
            actor.DoorPry != null || actor.InLockerFootprint || actor.Patient.IsValid() || ReceivingTreatment(uid) || actor.ReloadUntil != null || actor.Grenades.Length > 0 ||
            !DirectContact(uid, actor) || _timing.CurTime < actor.NextGrenade || _timing.CurTime < _nextSquadGrenade)
            return;
        actor.NextGrenade = _timing.CurTime + TimeSpan.FromSeconds(1.5);
        var explosive = actor.LockerGrenadeTarget == actor.DirectTarget && actor.LockerGrenadeUntil > _timing.CurTime;
        var grenade = actor.PersonalGrenades.FirstOrDefault(item => OwnsItem(uid, item) &&
            _equipmentContainers.TryGetContainingContainer(item, out var container) && container.Owner == actor.Webbing &&
            !HasComp<ActiveTimerTriggerComponent>(item) && (!explosive || HasComp<ExplosiveComponent>(item)));
        if (!grenade.IsValid())
            return;
        var targetCoordinates = Transform(actor.DirectTarget).Coordinates;
        var target = _transform.ToMapCoordinates(targetCoordinates);
        var origin = _transform.GetMapCoordinates(uid);
        var distance = Vector2.Distance(origin.Position, target.Position);
        var axis = distance > 0 ? (target.Position - origin.Position) / distance : Vector2.Zero;
        if (origin.MapId != target.MapId || distance < 7f || distance > 11f ||
            !SquadGrenadeFlightClear(uid, actor.DirectTarget, grenade, origin, target) ||
            _factions.GetNearbyFriendlies(uid, 24f).Any(ally => !TerminatingOrDeleted(ally) && !_mobs.IsDead(ally) &&
                (Vector2.DistanceSquared(_transform.GetWorldPosition(ally), target.Position) < 49f &&
                 CoverExposed(target, _transform.GetMapCoordinates(ally), 7f) ||
                 BlocksFireLane(_transform.GetWorldPosition(ally) - origin.Position, axis) &&
                 Vector2.Dot(_transform.GetWorldPosition(ally) - origin.Position, axis) < distance &&
                 SquadLineClear(uid, ally, 11f, SquadSight))))
            return;
        actor.NextGrenade = _timing.CurTime + TimeSpan.FromSeconds(2 + _random.NextDouble() * 2);
        if (!explosive && _random.NextDouble() > 0.65)
            return;
        if (CaptureEquipment(uid, grenade) is not { } equipment)
            return;
        var dropped = false;
        var committed = false;
        EndGuard(uid);
        try
        {
            if (!EquipOwnedItem(uid, actor, grenade, false) || !_hands.TryDrop(uid, grenade))
                return;
            dropped = true;
            var throwOrigin = _transform.GetMapCoordinates(grenade);
            var throwTarget = _transform.ToMapCoordinates(targetCoordinates);
            if ((throwOrigin != origin || throwTarget != target) &&
                !SquadGrenadeFlightClear(uid, actor.DirectTarget, grenade, throwOrigin, throwTarget))
                return;
            _throwing.TryThrow(grenade, targetCoordinates, baseThrowSpeed: 10f, user: uid,
                pushbackRatio: 0f, compensateFriction: true, recoil: false);
            if (!HasComp<ThrownItemComponent>(grenade))
                return;
            if (!_trigger.ActivateTimerTrigger(grenade, uid) && !HasComp<ActiveTimerTriggerComponent>(grenade))
                return;
            committed = true;
            actor.PersonalGrenades.Remove(grenade);
            if (explosive)
                actor.LockerGrenadeUntil = TimeSpan.Zero;
            actor.NextGrenade = _timing.CurTime + TimeSpan.FromSeconds(15 + _random.NextDouble() * 10);
            _nextSquadGrenade = _timing.CurTime + TimeSpan.FromSeconds(4);
        }
        catch (Exception exception) { _log.Error($"Militia grenade action failed for {uid}: {exception}"); }
        finally
        {
            try
            {
                if (!committed && !TerminatingOrDeleted(grenade) && !EntityManager.IsQueuedForDeletion(grenade) &&
                    (OwnsItem(uid, grenade) || dropped && !_equipmentContainers.TryGetContainingContainer(grenade, out _)))
                {
                    if (HasComp<ActiveTimerTriggerComponent>(grenade))
                        _trigger.StopTimerTrigger(grenade);
                    if (!HasComp<ActiveTimerTriggerComponent>(grenade))
                    {
                        if (TryComp<ThrownItemComponent>(grenade, out var thrown))
                            _thrownItems.StopThrow(grenade, thrown);
                        if (TryComp<PhysicsComponent>(grenade, out var physics))
                        {
                            _squadPhysics.SetLinearVelocity(grenade, Vector2.Zero, body: physics);
                            _squadPhysics.SetAngularVelocity(grenade, 0f, body: physics);
                        }
                        RestoreEquipment(uid, equipment.Items, equipment.ActiveHand, equipment.Wielded, activated: equipment.Activated);
                    }
                }
            }
            catch (Exception exception) { _log.Error($"Militia grenade recovery failed for {uid}: {exception}"); }
            finally { ArmActor(uid); }
        }
    }

    private bool SquadGrenadeFlightClear(EntityUid uid, EntityUid target, EntityUid grenade, MapCoordinates origin, MapCoordinates destination)
    {
        const int mask = (int) (CollisionGroup.ThrownItem | CollisionGroup.InteractImpassable);
        var delta = destination.Position - origin.Position;
        var distance = delta.Length();
        if (origin.MapId != destination.MapId || distance < 0.001f || ShotEndsInDoor(destination, mask))
            return false;

        var start = new Robust.Shared.Physics.Transform(origin.Position, Angle.Zero);
        var filter = new QueryFilter { MaskBits = mask, IsIgnored = IgnoreObstacle };
        if (_squadRayCast.CastShape(origin.MapId, GrenadeFlightShape, start, delta, filter, RayCastSystem.RayCastClosestCallback).Hit)
            return false;

        // A shape cast can skip a window the grenade's sweep already overlaps at the start.
        // Check the center line against the actual fixtures before committing to the throw.
        var ray = new CollisionRay(origin.Position, delta / distance, mask);
        return !_squadPhysics.IntersectRayWithPredicate(origin.MapId, ray, distance,
            entity => IgnoreObstacle(entity) || !ShotIntersectsObstacle(entity, origin.Position, delta, mask)).Any();

        bool IgnoreObstacle(EntityUid entity)
            => entity == uid || entity == grenade || entity == target || _mobs.IsDead(entity);
    }
}
