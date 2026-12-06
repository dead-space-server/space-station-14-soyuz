// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT

using System.Linq;
using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.DeadSpace._Soyuz.MilitiaOperations;

public sealed partial class MilitiaOperationSystem
{
    private bool CanJoinAssault(EntityUid uid, MilitiaOperationActorComponent actor)
    {
        if (actor.AssaultRoster is not { } roster || roster.Members.Contains(uid))
            return true;

        // Keep the original assignment for the entire operation. Taking casualties must
        // not fill unused places either, even if the group had not reached its limit yet.
        return roster.Members.Count < roster.Limit &&
               !roster.Members.Any(attacker => TerminatingOrDeleted(attacker) || _mobs.IsIncapacitated(attacker));
    }

    private static void ReserveAssault(EntityUid uid, MilitiaOperationActorComponent actor)
        => actor.AssaultRoster?.Members.Add(uid);

    private bool IsOperationInterior(TileRef tile, bool includeDoorways = false)
        => !tile.Tile.IsEmpty && !_turf.IsSpace(tile.Tile) &&
           TryComp<MilitiaOperationGridComponent>(tile.GridUid, out var operation) &&
           (operation.InteriorTiles.Contains(tile.GridIndices) ||
            includeDoorways && operation.InteriorDoorways.Contains(tile.GridIndices));

    private bool IsInteriorPosition(EntityUid grid, EntityCoordinates position, bool includeDoorways = false)
        => TryComp<MapGridComponent>(grid, out var mapGrid) &&
           _maps.TryGetTileRef(grid, mapGrid, position, out var tile) && IsOperationInterior(tile, includeDoorways);

    private bool IsInteriorContact(MilitiaSquadContact contact)
        => contact.Expires > _timing.CurTime && contact.Position.IsValid(EntityManager) &&
           TryComp<TransformComponent>(contact.Target, out var intruder) && intruder.GridUid is { } grid &&
           grid == contact.Position.EntityId && IsInteriorPosition(grid, contact.Position, includeDoorways: true) &&
           IsInteriorPosition(grid, intruder.Coordinates, includeDoorways: true);

    private bool ValidInteriorDefense(EntityUid uid, MilitiaSquadOrder order)
    {
        if (!SquadThreat(uid, order.Target) || Transform(uid).GridUid is not { } grid)
            return false;
        var intruder = Transform(order.Target);
        return intruder.GridUid == grid && IsInteriorPosition(grid, intruder.Coordinates, includeDoorways: true) &&
               Comp<MilitiaOperationActorComponent>(uid).SquadContacts.Any(contact => contact.Target == order.Target &&
                   contact.Expires > _timing.CurTime && contact.Position.EntityId == grid);
    }

    private EntityCoordinates[] DefensivePatrolPositions(EntityUid uid, MilitiaOperationActorComponent actor,
        List<MapCoordinates> occupied, List<(EntityUid Owner, MapCoordinates Position)> reservations)
    {
        if (actor.NextDefensivePatrol > _timing.CurTime || Transform(uid).GridUid is not { } grid ||
            !TryComp<MapGridComponent>(grid, out var mapGrid))
            return [];

        actor.NextDefensivePatrol = _timing.CurTime + TimeSpan.FromSeconds(2 + _random.NextDouble());
        var origin = _transform.GetMapCoordinates(uid);
        var home = _transform.ToMapCoordinates(actor.DefensivePosition);
        var threat = DefensivePatrolThreat(uid, actor);
        var center = _maps.CoordinatesToTile(grid, mapGrid, Transform(uid).Coordinates);
        var start = _random.Next(SquadAdjacent.Length);
        EntityCoordinates? fallback = null;
        for (var index = 0; index < SquadAdjacent.Length * 2; index++)
        {
            var direction = SquadAdjacent[(start + index) % SquadAdjacent.Length];
            var offset = index < SquadAdjacent.Length ? 3 : 1;
            var tile = _maps.GetTileRef(grid, mapGrid, center + direction * offset);
            if (!IsOperationInterior(tile))
                continue;
            var coordinates = _maps.GridTileToLocal(grid, mapGrid, tile.GridIndices);
            var position = _transform.ToMapCoordinates(coordinates);
            if (Vector2.DistanceSquared(origin.Position, position.Position) < 0.64f ||
                Vector2.DistanceSquared(home.Position, position.Position) > actor.DefensiveRange * actor.DefensiveRange ||
                !PatrolStaysBack(origin, position, threat) ||
                !OnDefensiveGrid(uid, coordinates) ||
                actor.RejectedSquadPositions.GetValueOrDefault(coordinates) > _timing.CurTime ||
                SquadPositionReserved(uid, position, reservations, occupied) || !SquadPositionClear(uid, position) ||
                !SquadRouteClear(uid, origin, position, entity => CanCrossHolographicBarrier(uid, entity) || RetreatDoor(uid, entity)))
                continue;

            if (threat is not { } danger || !SquadCoverExposed(uid, position, danger))
                return [coordinates];
            fallback ??= coordinates;
        }
        return fallback is { } point ? [point] : [];
    }

    private MapCoordinates? DefensivePatrolThreat(EntityUid uid, MilitiaOperationActorComponent actor)
    {
        if (DirectContact(uid, actor))
            return _transform.GetMapCoordinates(actor.DirectTarget);
        if (RecentDamageThreat(uid, actor) is { } incoming)
            return incoming;
        var contact = actor.SquadContacts.FirstOrDefault(contact => contact.Expires > _timing.CurTime && contact.Position.IsValid(EntityManager));
        return contact == null ? null : _transform.ToMapCoordinates(contact.Position);
    }

    private static bool PatrolStaysBack(MapCoordinates origin, MapCoordinates destination, MapCoordinates? threat)
        => threat is not { } enemy || enemy.MapId != origin.MapId ||
           Vector2.Dot(destination.Position - origin.Position, enemy.Position - origin.Position) <= 0.2f;

    private bool ValidDefensivePatrol(EntityUid uid, MilitiaSquadOrder order)
        => order.Positions is [var point] && point.IsValid(EntityManager) &&
           PatrolStaysBack(_transform.GetMapCoordinates(uid), _transform.ToMapCoordinates(point),
               DefensivePatrolThreat(uid, Comp<MilitiaOperationActorComponent>(uid)));
}

internal sealed class MilitiaAssaultRoster(int limit)
{
    public readonly int Limit = limit;
    public readonly HashSet<EntityUid> Members = new();
}
