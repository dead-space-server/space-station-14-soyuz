// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT

using System.Numerics;
using Content.Shared.Physics;
using Content.Shared.Tag;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.MilitiaOperations;

public sealed partial class MilitiaOperationSystem
{
    private static readonly ProtoId<TagPrototype> WehResistanceTag = "MilitiaWehResistance";
    private static readonly TimeSpan FoamCheckInterval = TimeSpan.FromSeconds(0.35);
    private static readonly TimeSpan FoamBreachDuration = TimeSpan.FromSeconds(16);
    private static readonly Vector2i[] FoamNeighbors = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];
    private const float FoamBreachRange = 12f;
    private const int MaxFoamBreachTiles = 48;
    private const int MaxFoamShotChecks = 6;

    private bool TryShootBlockingFoam(EntityUid uid, MilitiaOperationActorComponent actor, MapCoordinates origin,
        MapCoordinates? blockedGoal = null)
    {
        var now = _timing.CurTime;
        if (actor.FoamBreach is { } expired && expired.Until <= now)
            actor.FoamBreach = null;

        if (now < actor.NextFoamCheck || !SquadMember(uid) || actor.Grenades.Length != 0 ||
            BarrierClimbBusy(uid) || actor.InLockerFootprint || MedicSupportPriority(actor) ||
            actor.MedicalRefill != null || actor.DoorPry != null || actor.ReloadUntil != null ||
            actor.Patient.IsValid() || ReceivingTreatment(uid) || actor.RunningSquadOrder?.Task == MilitiaSquadTask.BreachGirder)
            return false;

        actor.NextFoamCheck = now + FoamCheckInterval;
        if (!TryComp<GunComponent>(actor.PrimaryWeapon, out var gunComponent) || !_guns.CanShoot(gunComponent) ||
            Transform(uid).GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return false;

        var breach = actor.FoamBreach;
        var first = EntityUid.Invalid;
        if (breach?.Grid != grid)
        {
            breach = null;
            actor.FoamBreach = null;
            if (!TryFindBlockingFoam(uid, actor, origin, grid, gridComp, blockedGoal, out first))
                return false;
        }

        if (!OwnsItem(uid, actor.PrimaryWeapon) || !WeaponReady(actor.PrimaryWeapon))
            return false;

        if (breach == null)
        {
            breach = new MilitiaFoamBreach(grid, now + FoamBreachDuration, CollectConnectedFoam(grid, gridComp, first));
            actor.FoamBreach = breach;
        }

        var collision = GetShotCollision(actor.PrimaryWeapon);
        var spread = ReflectionShotSpread((actor.PrimaryWeapon, gunComponent));
        var checks = Math.Min(MaxFoamShotChecks, breach.Targets.Count);
        while (checks-- > 0 && breach.Targets.TryDequeue(out var target))
        {
            if (!IsFoamedAluminium(target) || Transform(target).GridUid != grid)
                continue;

            breach.Targets.Enqueue(target);
            var coordinates = Transform(target).Coordinates;
            var aim = _transform.ToMapCoordinates(coordinates);
            var delta = aim.Position - origin.Position;
            if (aim.MapId != origin.MapId || delta.LengthSquared() > FoamBreachRange * FoamBreachRange)
                continue;
            if (delta.LengthSquared() < 0.001f)
            {
                // A foam tile can solidify around the shooter. Aim inside its fixture without a zero-length shot.
                coordinates = coordinates.Offset(new Vector2(0.12f, 0));
                aim = _transform.ToMapCoordinates(coordinates);
            }
            if (SquadShotBlocked(uid, target, origin, aim, collision, spread) ||
                SquadFireLaneBlocked(uid, target, origin, aim, spread, out _, energyShot: false))
                continue;

            EndGuard(uid);
            if (!EquipOwnedItem(uid, actor, actor.PrimaryWeapon, wield: true))
                return false;

            var gun = new Entity<GunComponent>(actor.PrimaryWeapon, gunComponent);
            _combat.SetInCombatMode(uid, true);
            _guns.StopExecutionShooting(gun);
            actor.FoamShotTarget = target;
            try
            {
                return _guns.AttemptShoot(uid, gun, coordinates, target);
            }
            finally
            {
                actor.FoamShotTarget = EntityUid.Invalid;
                _guns.StopExecutionShooting(gun);
            }
        }

        if (breach.Targets.Count == 0)
            actor.FoamBreach = null;
        return false;
    }

    private bool TryFindBlockingFoam(EntityUid uid, MilitiaOperationActorComponent actor, MapCoordinates origin,
        EntityUid grid, MapGridComponent gridComp, MapCoordinates? blockedGoal, out EntityUid foam)
    {
        var tile = _maps.CoordinatesToTile(grid, gridComp, Transform(uid).Coordinates);
        foam = FoamOnTile(grid, gridComp, tile);
        if (foam.IsValid())
            return true;

        var goal = blockedGoal ?? RecentDamageThreat(uid, actor);
        if (goal == null && actor.LastDirectAt + actor.ContactMemory > _timing.CurTime &&
            actor.LastDirectPosition.IsValid(EntityManager))
            goal = _transform.ToMapCoordinates(actor.LastDirectPosition);
        if (goal == null && actor.SquadRouteIndex < actor.SquadRoute.Length &&
            actor.SquadRoute[actor.SquadRouteIndex] is var waypoint && waypoint.IsValid(EntityManager))
            goal = _transform.ToMapCoordinates(waypoint);
        if (goal == null && actor.SquadPosition.IsValid(EntityManager))
            goal = _transform.ToMapCoordinates(actor.SquadPosition);
        if (goal is not { } destination || destination.MapId != origin.MapId)
            return false;

        var delta = destination.Position - origin.Position;
        var distance = delta.Length();
        if (distance < 0.032f)
            return false;
        if (distance > FoamBreachRange)
            delta *= FoamBreachRange / distance;

        var hit = CastSquadLine(origin, delta, CollisionGroup.Impassable | CollisionGroup.Opaque, entity => entity == uid);
        if (!hit.Hit)
            return false;
        foam = hit.Results[0].Entity;
        return IsFoamedAluminium(foam) && Transform(foam).GridUid == grid;
    }

    private Queue<EntityUid> CollectConnectedFoam(EntityUid grid, MapGridComponent gridComp, EntityUid first)
    {
        var start = _maps.CoordinatesToTile(grid, gridComp, Transform(first).Coordinates);
        var visited = new HashSet<Vector2i> { start };
        var frontier = new Queue<Vector2i>();
        var targets = new Queue<EntityUid>();
        frontier.Enqueue(start);
        targets.Enqueue(first);
        while (targets.Count < MaxFoamBreachTiles && frontier.TryDequeue(out var tile))
        {
            foreach (var offset in FoamNeighbors)
            {
                var next = tile + offset;
                if (!visited.Add(next))
                    continue;
                var foam = FoamOnTile(grid, gridComp, next);
                if (!foam.IsValid())
                    continue;

                targets.Enqueue(foam);
                frontier.Enqueue(next);
                if (targets.Count == MaxFoamBreachTiles)
                    break;
            }
        }
        return targets;
    }

    private EntityUid FoamOnTile(EntityUid grid, MapGridComponent gridComp, Vector2i tile)
    {
        var anchored = _maps.GetAnchoredEntitiesEnumerator(grid, gridComp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (uid is { } candidate && IsFoamedAluminium(candidate))
                return candidate;
        }
        return EntityUid.Invalid;
    }

    private bool IsFoamedAluminium(EntityUid uid)
        => !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid) && HasPrototypeAncestor(uid, "FoamedAluminiumMetal");
}

internal sealed record MilitiaFoamBreach(EntityUid Grid, TimeSpan Until, Queue<EntityUid> Targets);
