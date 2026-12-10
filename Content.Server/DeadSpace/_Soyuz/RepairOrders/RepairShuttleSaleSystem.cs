// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Server.DeviceLinking.Systems;
using Content.Server.Popups;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Access.Systems;
using Content.Shared.Atmos;
using Content.Shared.Cargo.Components;
using Content.Shared.DeadSpace._Soyuz.Construction;
using Content.Shared.DeadSpace._Soyuz.RepairOrders;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceLinking.Events;
using Content.Shared.GameTicking;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Station.Components;
using Content.Shared.UserInterface;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.RepairOrders;

public sealed partial class RepairShuttleSaleSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly ITileDefinitionManager _tiles = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly AccessReaderSystem _access = default!;
    [Dependency] private readonly AtmosphereSystem _atmos = default!;
    [Dependency] private readonly DockingSystem _docking = default!;
    [Dependency] private readonly DeviceLinkSystem _links = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly TileCenterCollisionSystem _collision = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly PowerReceiverSystem _power = default!;
    [Dependency] private readonly MobStateSystem _mobs = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly RepairOrderSystem _orders = default!;
    [Dependency] private readonly RepairOrderValidationSystem _validation = default!;
    [Dependency] private readonly RepairDamageProtectionSystem _protection = default!;

    private static readonly ProtoId<SourcePortPrototype> DockStatus = "DockStatus";
    private static readonly ProtoId<SinkPortPrototype> RepairDock = "RepairOrderDock";
    private static readonly ProtoId<RepairScoreProfilePrototype> SaleScore = "RepairOrderEngineeringScore";
    private static readonly TimeSpan SampleDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RefreshDelay = TimeSpan.FromSeconds(2);
    private static readonly AtmosDirection[] Directions =
        [AtmosDirection.North, AtmosDirection.South, AtmosDirection.East, AtmosDirection.West];

    private readonly Dictionary<EntityUid, OfferBook> _books = new();
    private readonly Dictionary<EntityUid, Scan> _scans = new();
    private readonly PriorityQueue<Scan, TimeSpan> _pending = new();
    private readonly Dictionary<EntityUid, TimeSpan> _manualRefresh = new();
    private readonly HashSet<EntityUid> _changedStationLinks = new();
    private readonly HashSet<EntityUid> _changedDocks = new();
    private readonly HashSet<EntityUid> _reservedGrids = new();
    private readonly HashSet<int> _reservedOffers = new();
    private readonly Dictionary<(int Quote, int Offer), EntityUid> _receipts = new();
    private EntityUid _disposalMap;
    private int _nextId;

    public override void Initialize()
    {
        SubscribeLocalEvent<DockEvent>(OnDock);
        SubscribeLocalEvent<UndockEvent>(OnUndock);
        SubscribeLocalEvent<RepairOrderConsoleComponent, NewLinkEvent>(OnLink);
        SubscribeLocalEvent<RepairOrderConsoleComponent, PortDisconnectedEvent>(OnPortDisconnected);
        SubscribeLocalEvent<DockingComponent, PortDisconnectedEvent>(OnDockLinkRemoved);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundCleanup);
        Subs.BuiEvents<RepairOrderConsoleComponent>(RepairOrderUiKey.Key, subs =>
        {
            subs.Event<RepairShuttleSaleRefreshMessage>(OnRefresh);
            subs.Event<RepairShuttleSaleConfirmMessage>(OnConfirm);
        });
    }

    private void OnRoundCleanup(RoundRestartCleanupEvent args)
    {
        _books.Clear();
        _scans.Clear();
        _pending.Clear();
        _manualRefresh.Clear();
        _changedStationLinks.Clear();
        _changedDocks.Clear();
        _reservedGrids.Clear();
        _reservedOffers.Clear();
        _receipts.Clear();
        _rollbacks.Clear();
        _disposals.Clear();
        _disposalMap = EntityUid.Invalid;
        _nextId = 0;
    }

    private void OnDock(DockEvent args)
    {
        if (args.DockA.DockedWith is { } dockB)
            _changedDocks.Add(dockB);
        if (args.DockB.DockedWith is { } dockA)
            _changedDocks.Add(dockA);
    }

    private void OnUndock(UndockEvent args)
    {
        InvalidateDock(args.DockA.Owner);
        InvalidateDock(args.DockB.Owner);
    }

    private void InvalidateDock(EntityUid dock)
    {
        if (_scans.Remove(dock, out var scan))
            _changedStationLinks.Add(scan.Berth.Station);
    }

    private void OnLink(EntityUid uid, RepairOrderConsoleComponent console, NewLinkEvent args)
    {
        if (args.Sink == uid && args.SourcePort == DockStatus.Id && args.SinkPort == RepairDock.Id)
            _changedDocks.Add(args.Source);
    }

    private void OnDockLinkRemoved(EntityUid uid, DockingComponent dock, PortDisconnectedEvent args)
    {
        if (args.Port != DockStatus.Id)
            return;

        InvalidateDock(uid);
        _changedDocks.Add(uid);
    }

    private void OnPortDisconnected(EntityUid uid, RepairOrderConsoleComponent console, PortDisconnectedEvent args)
    {
        // The link system raises this before removing the connection.
        if (args.Port == RepairDock.Id && _station.GetOwningStation(uid) is { } station)
            _changedStationLinks.Add(station);
    }

    private void ScanLinkedDock(EntityUid dock)
    {
        foreach (var console in _links.GetLinkedSinks(dock, DockStatus))
        {
            if (!HasComp<RepairOrderConsoleComponent>(console) ||
                _station.GetOwningStation(console) is not { } station ||
                !TryGetBerth(console, station, dock, out var berth))
                continue;

            StartScan(berth);
            return;
        }
    }

    private bool TryGetBerth(EntityUid console, EntityUid station, EntityUid dock, out Berth berth)
    {
        berth = default;
        if (!TryComp<DockingComponent>(dock, out var shore) ||
            shore.DockedWith is not { } shipDock ||
            !TryComp<DockingComponent>(shipDock, out var ship) || ship.DockedWith != dock ||
            !TryComp(dock, out TransformComponent? shoreTransform) || !shoreTransform.Anchored ||
            !TryComp(shipDock, out TransformComponent? shipTransform) || !shipTransform.Anchored ||
            shoreTransform.GridUid is not { } shoreGrid || shipTransform.GridUid is not { } grid ||
            shoreGrid == grid || shoreTransform.MapID != shipTransform.MapID ||
            TerminatingOrDeleted(shoreGrid) || TerminatingOrDeleted(grid) ||
            _station.GetOwningStation(shoreGrid) != station ||
            !_links.GetLinks(dock, console).Contains((DockStatus, RepairDock)))
        {
            return false;
        }

        berth = new Berth(station, dock, shipDock, grid);
        return true;
    }

    private IEnumerable<Berth> GetBerths(EntityUid console, EntityUid station)
    {
        if (!TryComp<DeviceLinkSinkComponent>(console, out var sink))
            yield break;

        foreach (var dock in sink.LinkedSources)
        {
            if (TryGetBerth(console, station, dock, out var berth))
                yield return berth;
        }
    }

    private bool IsEligible(EntityUid grid)
        => !TerminatingOrDeleted(grid) && !EntityManager.IsQueuedForDeletion(grid) &&
           HasComp<ShuttleComponent>(grid) &&
           !HasComp<StationDataComponent>(grid) && !HasComp<StationMemberComponent>(grid) &&
           !HasComp<RepairRetainedGridComponent>(grid) &&
           !HasComp<RepairOrderCleanupComponent>(grid) && !HasComp<RepairBlueprintComponent>(grid) &&
           !HasComp<EmergencyShuttleComponent>(grid) && !HasComp<ArrivalsShuttleComponent>(grid) &&
           !HasComp<CargoShuttleComponent>(grid) && !HasComp<RepairShuttleSoldComponent>(grid);

    private bool IsInFlight(EntityUid grid)
        => TryComp<FTLComponent>(grid, out var ftl) && ftl.State is not (FTLState.Available or FTLState.Cooldown);

    private OfferBook GetBook(EntityUid station)
    {
        if (_books.TryGetValue(station, out var book))
            return book;
        book = new OfferBook();
        _books.Add(station, book);
        FillOffers(book);
        return book;
    }

    private void FillOffers(OfferBook book)
    {
        var choices = _prototypes.EnumeratePrototypes<RepairShuttleSaleProfilePrototype>()
            .Where(profile => book.Offers.All(offer => offer.Profile != profile.ID)).ToList();
        while (book.Offers.Count < 2 && choices.Count > 0)
        {
            var index = _random.Next(choices.Count);
            book.Offers.Add(new Offer(++_nextId, choices[index].ID));
            choices.RemoveAt(index);
        }
    }

    internal RepairShuttleSaleView GetView(EntityUid console, EntityUid station)
    {
        try
        {
            return GetSaleView(console, station);
        }
        catch (Exception exception)
        {
            Log.Error($"Unable to show shuttle sales at {console}: {exception}");
            return new RepairShuttleSaleView(0, null, 0, "repair-shuttle-sale-failed", []);
        }
    }

    private RepairShuttleSaleView GetSaleView(EntityUid console, EntityUid station)
    {
        var book = GetBook(station);
        var berths = GetBerths(console, station).ToArray();
        var berth = berths.Where(candidate => IsEligible(candidate.Grid)).OrderBy(candidate => candidate.Dock.Id).FirstOrDefault();
        if (!berth.Grid.IsValid())
        {
            return new RepairShuttleSaleView(0, null, 0,
                berths.Length == 0 ? "repair-shuttle-sale-no-dock" : "repair-shuttle-sale-ineligible",
                GetOffers(book, null));
        }

        if (!_scans.TryGetValue(berth.Dock, out var scan) || scan.Berth != berth)
            return new RepairShuttleSaleView(0, Name(berth.Grid), 0, "repair-shuttle-sale-refresh-needed", GetOffers(book, null));

        return new RepairShuttleSaleView(scan.Quote, Name(berth.Grid), scan.Inspection?.Price ?? 0,
            scan.Status, GetOffers(book, scan.Inspection?.Equipment));
    }

    private RepairShuttleSaleOffer[] GetOffers(OfferBook book, Dictionary<string, int>? equipment)
    {
        var result = new List<RepairShuttleSaleOffer>(book.Offers.Count);
        foreach (var offer in book.Offers)
        {
            if (!_prototypes.TryIndex<RepairShuttleSaleProfilePrototype>(offer.Profile, out var profile))
                continue;
            var missing = new Dictionary<string, int>();
            foreach (var (prototype, required) in profile.Equipment)
            {
                var available = equipment?.GetValueOrDefault(prototype.Id) ?? 0;
                if (available < required)
                    missing.Add(prototype.Id, required - available);
            }
            result.Add(new RepairShuttleSaleOffer(offer.Id, offer.Profile, missing));
        }
        return result.ToArray();
    }

    private void OnRefresh(Entity<RepairOrderConsoleComponent> console, ref RepairShuttleSaleRefreshMessage args)
    {
        if (!_access.IsAllowed(args.Actor, console.Owner) || _station.GetOwningStation(console.Owner) is not { } station ||
            _manualRefresh.GetValueOrDefault(console.Owner) > _timing.CurTime)
            return;
        _manualRefresh[console.Owner] = _timing.CurTime + RefreshDelay;
        foreach (var berth in GetBerths(console.Owner, station))
        {
            if (IsEligible(berth.Grid))
                StartScan(berth);
        }
        Publish(station);
    }

    private void StartScan(Berth berth)
    {
        if (!IsEligible(berth.Grid) || _reservedGrids.Contains(berth.Grid) ||
            _scans.TryGetValue(berth.Dock, out var previous) && previous.Berth == berth &&
            (previous.Due > _timing.CurTime || previous.RequestedAt + RefreshDelay > _timing.CurTime))
            return;

        var scan = new Scan(berth, _timing.CurTime);
        _scans[berth.Dock] = scan;
        try
        {
            scan.Inspection = Inspect(berth);
            scan.Status = scan.Inspection.Status;
            if (scan.Status == "repair-shuttle-sale-ready")
            {
                scan.Due = _timing.CurTime + SampleDelay;
                scan.Status = "repair-shuttle-sale-sampling";
                _pending.Enqueue(scan, scan.Due);
            }
        }
        catch (Exception exception)
        {
            scan.Status = "repair-shuttle-sale-failed";
            Log.Error($"Unable to inspect shuttle {berth.Grid}: {exception}");
        }
        Publish(berth.Station);
    }

    public override void Update(float frameTime)
    {
        RunPendingRecovery();
        if (_changedDocks.Count > 0)
        {
            var changed = _changedDocks.ToArray();
            _changedDocks.Clear();
            foreach (var dock in changed)
            {
                if (!TerminatingOrDeleted(dock))
                    _orders.RunPostCommitEffect("shuttle docking inspection", () => ScanLinkedDock(dock));
            }
        }
        if (_changedStationLinks.Count > 0)
        {
            var changed = _changedStationLinks.ToArray();
            _changedStationLinks.Clear();
            foreach (var station in changed)
                Publish(station);
        }
        while (_pending.TryPeek(out var scan, out var due) && due <= _timing.CurTime)
        {
            _pending.Dequeue();
            if (!_scans.TryGetValue(scan.Berth.Dock, out var current) || !ReferenceEquals(current, scan))
                continue;

            try
            {
                var berth = scan.Berth;
                if (!IsEligible(berth.Grid) || !_links.GetLinkedSinks(berth.Dock, DockStatus).Any(console =>
                    TryGetBerth(console, berth.Station, berth.Dock, out var live) && live == berth))
                {
                    _scans.Remove(berth.Dock);
                }
                else if (scan.Inspection is { } inspection && StablePower(inspection.Batteries))
                {
                    scan.Quote = ++_nextId;
                    scan.Status = "repair-shuttle-sale-ready";
                }
                else
                {
                    scan.Status = "repair-shuttle-sale-power";
                }
            }
            catch (Exception exception)
            {
                scan.Quote = 0;
                scan.Status = "repair-shuttle-sale-failed";
                Log.Error($"Unable to finish shuttle inspection for {scan.Berth.Grid}: {exception}");
            }
            Publish(scan.Berth.Station);
        }
    }

    private void Publish(EntityUid station)
        => _orders.RunPostCommitEffect("shuttle sale UI refresh", () => _orders.RefreshStationUis(station));

    private readonly record struct Berth(EntityUid Station, EntityUid Dock, EntityUid ShipDock, EntityUid Grid);
    private readonly record struct Offer(int Id, string Profile);

    private sealed class OfferBook
    {
        public readonly List<Offer> Offers = new(2);
    }

    private sealed class Scan(Berth berth, TimeSpan requestedAt)
    {
        public readonly Berth Berth = berth;
        public readonly TimeSpan RequestedAt = requestedAt;
        public Inspection? Inspection;
        public TimeSpan Due;
        public TimeSpan NextConfirm;
        public int Quote;
        public string Status = "repair-shuttle-sale-refresh-needed";
    }

    private sealed record Inspection(long Price, Dictionary<string, int> Equipment,
        Dictionary<EntityUid, float> Batteries, string Status);
}

[RegisterComponent]
public sealed partial class RepairShuttleSoldComponent : Component;
