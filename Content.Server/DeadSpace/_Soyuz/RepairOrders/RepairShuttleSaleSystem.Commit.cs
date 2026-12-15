// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Linq;
using System.Numerics;
using Content.Server.Shuttles.Components;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.DeadSpace._Soyuz.RepairOrders;
using Robust.Shared.Map;

namespace Content.Server.DeadSpace._Soyuz.RepairOrders;

public sealed partial class RepairShuttleSaleSystem
{
    private readonly PriorityQueue<(ShuttleTransfer Transfer, EntityUid Station), TimeSpan> _rollbacks = new();

    private void OnConfirm(Entity<RepairOrderConsoleComponent> console, ref RepairShuttleSaleConfirmMessage args)
    {
        var actor = args.Actor;
        if (!_access.IsAllowed(actor, console.Owner) || _station.GetOwningStation(console.Owner) is not { } station ||
            !TryComp<RepairOrderStationComponent>(station, out var state))
            return;

        var key = (args.Quote, args.Offer);
        if (_receipts.TryGetValue(key, out var paidStation) && paidStation == station)
        {
            Reply(console.Owner, actor, "repair-shuttle-sale-paid");
            return;
        }

        var offerId = args.Offer;
        var quote = args.Quote;
        var book = GetBook(station);
        var offer = book.Offers.Find(entry => entry.Id == offerId);
        var berth = GetBerths(console.Owner, station).FirstOrDefault(candidate =>
            _scans.TryGetValue(candidate.Dock, out var quoted) && quoted.Berth == candidate && quoted.Quote == quote);
        if (quote <= 0 || offer.Id == 0 || !berth.Grid.IsValid() ||
            !_scans.TryGetValue(berth.Dock, out var scan) || scan.Inspection is not { } quotedInspection ||
            !IsEligible(berth.Grid) || IsInFlight(berth.Grid) ||
            _reservedOffers.Contains(offerId))
        {
            Reply(console.Owner, actor, "repair-shuttle-sale-stale");
            return;
        }

        if (scan.NextConfirm > _timing.CurTime)
            return;
        scan.NextConfirm = _timing.CurTime + RefreshDelay;

        _reservedGrids.Add(berth.Grid);
        _reservedOffers.Add(offerId);
        ShuttleTransfer? transfer = null;
        var committed = false;
        var result = "repair-shuttle-sale-failed";
        try
        {
            var current = Inspect(berth);
            if (current.Status == "repair-shuttle-sale-ready" &&
                !StablePower(quotedInspection.Batteries, current.Batteries))
                current = current with { Status = "repair-shuttle-sale-power" };

            if (current.Status != "repair-shuttle-sale-ready" || current.Price != quotedInspection.Price ||
                !_prototypes.TryIndex<RepairShuttleSaleProfilePrototype>(offer.Profile, out var profile) ||
                profile.Equipment.Any(entry => current.Equipment.GetValueOrDefault(entry.Key.Id) < entry.Value))
            {
                scan.Inspection = current.Status == "repair-shuttle-sale-ready"
                    ? current with { Batteries = quotedInspection.Batteries }
                    : current;
                scan.Status = current.Status;
                scan.Quote = current.Status == "repair-shuttle-sale-ready" ? ++_nextId : 0;
                result = current.Status == "repair-shuttle-sale-ready" ? "repair-shuttle-sale-stale" : current.Status;
                return;
            }

            if (IsOccupied(berth.Grid))
            {
                result = "repair-shuttle-sale-occupied";
                return;
            }

            if (IsInFlight(berth.Grid) || !TryGetBerth(console.Owner, station, berth.Dock, out var lastBerth) || berth != lastBerth)
            {
                result = "repair-shuttle-sale-dock-changed";
                return;
            }

            var shoreGrid = Transform(berth.Dock).GridUid;
            var docks = _docking.GetDocks(berth.Grid)
                .Where(dock => dock.Comp.DockedWith != null)
                .Select(dock => (Dock: dock.Owner, Other: dock.Comp.DockedWith!.Value)).ToArray();
            if (docks.Length == 0 || docks.Any(dock =>
                    !TryComp(dock.Other, out TransformComponent? other) || other.GridUid != shoreGrid))
            {
                result = "repair-shuttle-sale-dock-changed";
                return;
            }

            if (!Exists(_disposalMap) || TerminatingOrDeleted(_disposalMap))
                _disposalMap = _map.CreateMap();

            var transform = Transform(berth.Grid);
            transfer = new ShuttleTransfer(berth.Grid, transform.Coordinates, transform.LocalRotation, docks);
            foreach (var (dock, _) in docks)
            {
                if (TryComp<DockingComponent>(dock, out var component))
                    _docking.Undock((dock, component));
            }

            // Docking callbacks may move a passenger before the grid leaves the station.
            if (IsInFlight(berth.Grid))
            {
                result = "repair-shuttle-sale-dock-changed";
                return;
            }
            if (IsOccupied(berth.Grid))
            {
                result = "repair-shuttle-sale-occupied";
                return;
            }

            _transform.SetCoordinates(berth.Grid, new EntityCoordinates(_disposalMap, new Vector2(quote * 8192f, 0)));
            if (TerminatingOrDeleted(berth.Grid) || Transform(berth.Grid).MapUid != _disposalMap ||
                IsOccupied(berth.Grid) || !TryComp<RepairOrderStationComponent>(station, out state) ||
                state.RepairPoints > long.MaxValue - current.Price ||
                state.EngineeringReputation > long.MaxValue - RepairShuttleSaleRules.ReputationReward)
                return;

            // Prepare the replacement from the current book after all transfer callbacks.
            var liveBook = GetBook(station);
            if (!liveBook.Offers.Contains(offer))
                return;
            var replacement = new OfferBook();
            replacement.Offers.AddRange(liveBook.Offers.Where(entry => entry.Id != offerId));
            FillOffers(replacement);

            _receipts.Add(key, station);
            _books[station] = replacement;
            state.RepairPoints += current.Price;
            state.EngineeringReputation += RepairShuttleSaleRules.ReputationReward;
            committed = true;
            result = "repair-shuttle-sale-paid";
            QueueDisposal(station, berth.Grid);
        }
        catch (Exception exception)
        {
            Log.Error($"Shuttle sale for {berth.Grid} at {station} failed (committed: {committed}): {exception}");
        }
        finally
        {
            // Retry only the failed hull. Unrelated repairs and offers remain available.
            if (!committed && transfer is { } rollback && !TryRestore(rollback))
            {
                result = "repair-shuttle-sale-restore-pending";
                _rollbacks.Enqueue((rollback, station), _timing.CurTime + RefreshDelay);
            }
            else
                _reservedGrids.Remove(berth.Grid);
            _reservedOffers.Remove(offerId);
            Reply(console.Owner, actor, result);
            Publish(station);
        }
    }

    internal bool IsOccupied(EntityUid grid)
    {
        if (_orders.TryFindPlayerOnRepairGrid(grid, out _))
            return true;

        var search = new Stack<EntityUid>();
        search.Push(grid);
        while (search.TryPop(out var uid))
        {
            if (HasComp<MobStateComponent>(uid) && !HasComp<GhostComponent>(uid) && !_mobs.IsDead(uid))
                return true;
            if (!TryComp(uid, out TransformComponent? transform))
                continue;
            var children = transform.ChildEnumerator;
            while (children.MoveNext(out var child))
                search.Push(child);
        }
        return false;
    }

    internal bool TryRestore(ShuttleTransfer transfer)
    {
        if (TerminatingOrDeleted(transfer.Grid))
            return false;

        try
        {
            // Only move the hull once. A later retry must never drag a flying or re-docked ship back.
            if (!transfer.Returned)
            {
                if (TerminatingOrDeleted(transfer.Origin.EntityId))
                    return false;

                _transform.SetCoordinates((transfer.Grid, Transform(transfer.Grid), MetaData(transfer.Grid)),
                    transfer.Origin, transfer.Rotation);
                if (Transform(transfer.Grid).ParentUid != transfer.Origin.EntityId)
                    return false;
                transfer.Returned = true;
            }

            foreach (var (dock, other) in transfer.Docks)
            {
                if (!TryComp<DockingComponent>(dock, out var first) ||
                    !TryComp<DockingComponent>(other, out var second) ||
                    Transform(dock).GridUid != transfer.Grid)
                    continue;

                if (first.DockedWith == other && second.DockedWith == dock)
                    continue;

                if (_docking.CanDock((dock, first), (other, second)))
                    _docking.Dock((dock, first), (other, second));
            }

            // Docking events may also have disconnected a previously restored pair.
            foreach (var (dock, other) in transfer.Docks)
            {
                if (!TryComp<DockingComponent>(dock, out var first) || first.DockedWith != other ||
                    Transform(dock).GridUid != transfer.Grid ||
                    !TryComp<DockingComponent>(other, out var second) || second.DockedWith != dock)
                    return false;
            }
            return true;
        }
        catch (Exception exception)
        {
            Log.Error($"Unable to restore shuttle {transfer.Grid}: {exception}");
            return false;
        }
    }

    private void QueueDisposal(EntityUid station, EntityUid grid)
    {
        if (TerminatingOrDeleted(grid))
            return;
        try
        {
            if (HasComp<RepairOrderStationComponent>(station))
                _orders.CleanupTerminalGrid(station, grid);
            else
                EnsureComp<RepairOrderCleanupComponent>(grid).Station = station;
        }
        catch (Exception exception)
        {
            Log.Error($"Unable to queue sold shuttle {grid} for disposal: {exception}");
            _disposals.Enqueue((station, grid), _timing.CurTime + RefreshDelay);
        }
    }

    private void RunPendingRecovery()
    {
        var now = _timing.CurTime;
        while (_rollbacks.TryPeek(out var rollback, out var due) && due <= now)
        {
            _rollbacks.Dequeue();
            if (TerminatingOrDeleted(rollback.Transfer.Grid) || TerminatingOrDeleted(rollback.Transfer.Origin.EntityId))
            {
                Log.Warning($"Shuttle sale cancelled. Original map or hull missing for {rollback.Transfer.Grid}.");
            }
            else if (!TryRestore(rollback.Transfer))
            {
                // Keep isolated grids reserved. Once back on the map, a missing or occupied
                // port must not lock an unpurchased ship out of future sales forever.
                var attempts = ++rollback.Transfer.Retries;
                if (!rollback.Transfer.Returned || attempts < 5)
                {
                    var delay = attempts < 5 ? RefreshDelay : TimeSpan.FromSeconds(30);
                    _rollbacks.Enqueue(rollback, now + delay);
                    continue;
                }
                Log.Warning($"Shuttle {rollback.Transfer.Grid} returned without all original docks; sale cancelled.");
            }
            _reservedGrids.Remove(rollback.Transfer.Grid);
            Publish(rollback.Station);
        }
        while (_disposals.TryPeek(out var disposal, out var due) && due <= now)
        {
            _disposals.Dequeue();
            QueueDisposal(disposal.Station, disposal.Grid);
        }
    }

    private void Reply(EntityUid console, EntityUid actor, string message)
        => _orders.RunPostCommitEffect("shuttle sale receipt", () =>
            _popup.PopupEntity(Loc.GetString(message), console, actor,
                message == "repair-shuttle-sale-paid" ? PopupType.Medium : PopupType.MediumCaution));

    private readonly PriorityQueue<(EntityUid Station, EntityUid Grid), TimeSpan> _disposals = new();
    internal sealed record ShuttleTransfer(EntityUid Grid, EntityCoordinates Origin, Angle Rotation,
        (EntityUid Dock, EntityUid Other)[] Docks)
    {
        public bool Returned;
        public int Retries;
    }
}
