// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server.DeadSpace._Soyuz.RepairOrders;
using Content.Server.DeviceLinking.Systems;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Access.Components;
using Content.Shared.DeadSpace._Soyuz.RepairOrders;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Soyuz.RepairOrders;

public sealed partial class RepairOrderRegressionTest
{
    [Test]
    public async Task SaleRejectsLivingPassengersAndOfflineMindsInNestedContainers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var sales = server.System<RepairShuttleSaleSystem>();
            var containers = server.System<SharedContainerSystem>();
            var minds = server.System<SharedMindSystem>();
            var passenger = em.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(sales.IsOccupied(map.Grid.Owner), Is.True);
            em.DeleteEntity(passenger);

            var outer = em.SpawnEntity(null, map.GridCoords);
            var inner = em.SpawnEntity(null, map.GridCoords);
            // A mind without a session or MobState must independently block the sale.
            var body = em.SpawnEntity(null, map.GridCoords);
            em.EnsureComponent<MindContainerComponent>(body);
            Assert.That(containers.Insert(body, containers.EnsureContainer<Container>(inner, "body")), Is.True);
            Assert.That(containers.Insert(inner, containers.EnsureContainer<Container>(outer, "box")), Is.True);
            Assert.That(sales.IsOccupied(map.Grid.Owner), Is.False);
            var mind = minds.CreateMind(null);
            minds.TransferTo(mind, body, mind: mind.Comp);
            Assert.That(sales.IsOccupied(map.Grid.Owner), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RollbackMustRestoreEveryDockWithoutBreakingExistingLinks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var maps = server.System<SharedMapSystem>();
            var transforms = server.System<SharedTransformSystem>();
            var docking = server.System<DockingSystem>();
            var sales = server.System<RepairShuttleSaleSystem>();
            var ship = maps.CreateGridEntity(map.MapId);
            transforms.SetLocalPosition(ship.Owner, -Vector2.UnitY);
            maps.SetTiles(ship, [(Vector2i.Zero, map.Tile.Tile), (new Vector2i(1, 0), map.Tile.Tile)]);
            maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);

            Entity<DockingComponent> Port(EntityUid grid, int x)
            {
                var uid = em.SpawnEntity("AirlockShuttle", new EntityCoordinates(grid, x + 0.5f, 0.5f));
                if (grid == ship.Owner)
                    transforms.SetLocalRotation(uid, Angle.FromDegrees(180));
                return (uid, em.GetComponent<DockingComponent>(uid));
            }

            var a = Port(ship.Owner, 0);
            var b = Port(ship.Owner, 1);
            var first = Port(map.Grid.Owner, 0);
            var second = Port(map.Grid.Owner, 1);
            var xform = em.GetComponent<TransformComponent>(ship.Owner);
            var transfer = new RepairShuttleSaleSystem.ShuttleTransfer(ship.Owner, xform.Coordinates,
                xform.LocalRotation, [(a.Owner, first.Owner), (b.Owner, second.Owner)]);
            transforms.SetLocalRotation(second.Owner, Angle.FromDegrees(90));
            Assert.That(sales.TryRestore(transfer), Is.False);
            Assert.That(a.Comp.DockedWith, Is.EqualTo(first.Owner));
            Assert.That(b.Comp.DockedWith, Is.Null);
            var joint = a.Comp.DockJoint;
            Assert.That(joint, Is.Not.Null);
            transforms.SetLocalRotation(second.Owner, Angle.Zero);
            Assert.That(sales.TryRestore(transfer), Is.True);
            Assert.That(sales.TryRestore(transfer), Is.True);
            Assert.That(a.Comp.DockJoint, Is.SameAs(joint));
            Assert.That(first.Comp.DockedWith, Is.EqualTo(a.Owner));
            Assert.That(second.Comp.DockedWith, Is.EqualTo(b.Owner));
            Assert.That(b.Comp.DockedWith, Is.EqualTo(second.Owner));
            docking.Undock(b);
            em.DeleteEntity(second.Owner);
            Assert.That(sales.TryRestore(transfer), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("sell")]
    [TestCase("overflow")]
    [TestCase("rescan")]
    [TestCase("price")]
    [TestCase("repair")]
    public async Task DockedShuttleTransaction(string scenario)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var transforms = server.System<SharedTransformSystem>();
        var docking = server.System<DockingSystem>();
        var sales = server.System<RepairShuttleSaleSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        EntityUid ship = default;
        EntityUid generator = default;
        EntityCoordinates OnShip(int x, int y) => new(ship, x + 0.5f, y + 0.5f);

        await server.WaitPost(() =>
        {
            var grid = maps.CreateGridEntity(map.MapId);
            ship = grid.Owner;
            transforms.SetLocalPosition(ship, -Vector2.UnitY);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = -5; x <= 5; x++)
            for (var y = -8; y <= 0; y++)
                tiles.Add((new Vector2i(x, y), map.Tile.Tile));
            maps.SetTiles(grid, tiles);
            foreach (var (cell, _) in tiles)
            {
                if (cell != Vector2i.Zero && (Math.Abs(cell.X) == 5 || cell.Y is -8 or 0))
                    em.SpawnEntity("WallSolid", OnShip(cell.X, cell.Y));
            }
            maps.SetTiles(map.Grid, [(new Vector2i(0, 1), map.Tile.Tile), (new Vector2i(0, 2), map.Tile.Tile)]);
            em.SpawnEntity("CableHV", OnShip(-4, -7));
            generator = em.SpawnEntity("GeneratorBasic", OnShip(-4, -7));
            if (!em.GetComponent<TransformComponent>(generator).Anchored)
                transforms.AnchorEntity(generator);
        });
        // Let the real cable node group initialize before inspecting the hull.
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var station = CreateStation(em);
            server.System<StationSystem>().AddGridToStation(station.Owner, map.Grid);
            var actor = em.SpawnEntity(null, map.GridCoords);
            var shore = em.SpawnEntity("AirlockShuttle", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            var port = em.SpawnEntity("AirlockShuttle", OnShip(0, 0));
            transforms.SetLocalRotation(port, Angle.FromDegrees(180));
            var shoreDock = em.GetComponent<DockingComponent>(shore);
            var shipDock = em.GetComponent<DockingComponent>(port);
            var links = server.System<DeviceLinkSystem>();
            EntityUid ConsoleAt(int y)
            {
                var uid = em.SpawnEntity("RepairOrdersConsole", new EntityCoordinates(map.Grid.Owner, 0.5f, y + 0.5f));
                em.RemoveComponent<AccessReaderComponent>(uid);
                Assert.That(links.ToggleLink(null, shore, uid, "DockStatus", "RepairOrderDock"), Is.True);
                return uid;
            }

            var console = ConsoleAt(1);
            var other = ConsoleAt(2);
            var berth = new RepairShuttleSaleSystem.Berth(station.Owner, shore, port, ship);
            var shuttle = em.GetComponent<ShuttleComponent>(ship);
            shuttle.Enabled = true;
            shuttle.LinearThrust[0] = 100;
            var supplier = em.GetComponent<PowerSupplierComponent>(generator);
            Assert.That(supplier.Net, Is.Not.Null);
            supplier.Enabled = true;

            EntityUid Install(string prototype, int x, int y)
            {
                var uid = em.SpawnEntity(prototype, OnShip(x, y));
                if (!em.GetComponent<TransformComponent>(uid).Anchored)
                    Assert.That(transforms.AnchorEntity(uid), Is.True, prototype);
                if (em.TryGetComponent<ApcPowerReceiverComponent>(uid, out var receiver))
                {
                    receiver.NeedsPower = false;
                    receiver.Powered = true;
                }
                return uid;
            }

            var pilot = Install("ComputerShuttle", 3, -7);
            var apc = Install("APCBasic", 4, -8);
            var battery = em.GetComponent<PowerNetworkBatteryComponent>(apc);
            battery.Enabled = true;
            battery.NetworkBattery.Capacity = 50000;
            battery.NetworkBattery.CurrentStorage = 30000;
            // Leave the central aisle open all the way from the docking port.
            for (var x = -4; x <= 4; x++)
            {
                if (x == 0)
                    continue;
                Install("Rack", x, -1);
                Install("Rack", x, -2);
                Install("hydroponicsTray", x, -5);
                if (x < 0)
                    Install("MedicalBed", x, -3);
            }

            var radar = Install("ComputerRadar", 1, -3);
            Install("TableReinforced", 2, -3);
            Install("ChemMaster", 3, -3);
            var dispenser = Install("ChemDispenser", 4, -3);
            Install("AutolatheTaipan", -4, -4);
            Install("MachineMaterialSilo", -3, -4);
            Install("MachineArtifactAnalyzer", -2, -4);
            Install("ComputerAnalysisConsole", 1, -4);
            Install("Protolathe", 2, -4);
            Install("CircuitImprinter", 3, -4);
            Install("Table", 4, -4);
            Install("SeedExtractor", 4, -6);
            Install("Sink", 3, -6);
            Install("FloorDrain", 2, -6);

            docking.Dock((shore, shoreDock), (port, shipDock));
            var now = timing.CurTime;
            sales.Update(0f);
            RepairShuttleSaleView View() => sales.GetView(console, station.Owner);
            void Confirm(EntityUid sender, int quote, int offer)
            {
                var msg = new RepairShuttleSaleConfirmMessage(quote, offer) { Actor = actor, UiKey = RepairOrderUiKey.Key };
                em.EventBus.RaiseLocalEvent(sender, msg);
            }

            var view = View();
            Assert.That(view.Status, Is.EqualTo("repair-shuttle-sale-sampling"));
            Assert.That(view.Offers, Has.Length.EqualTo(2));
            Assert.That(view.Offers.Select(o => o.Profile).Distinct().Count(), Is.EqualTo(2));
            sales.FinishScans(now + TimeSpan.FromMilliseconds(4999));
            Assert.That(View().Quote, Is.Zero);

            if (scenario == "rescan")
            {
                docking.Undock((port, shipDock));
                sales.FinishScans(now + TimeSpan.FromSeconds(5));
                Assert.That(View().Status, Is.EqualTo("repair-shuttle-sale-no-dock"));
                docking.Dock((shore, shoreDock), (port, shipDock));
                sales.Update(0f);
                battery.NetworkBattery.CurrentStorage -= 100;
                sales.FinishScans(now + TimeSpan.FromSeconds(5));
                Assert.That(View().Status, Is.EqualTo("repair-shuttle-sale-power"));
                Assert.That(View().Quote, Is.Zero);
                return;
            }

            sales.FinishScans(now + TimeSpan.FromSeconds(5));
            view = View();
            Assert.That(view.Quote, Is.Positive);
            Assert.That(view.Offers.All(o => o.Missing.Count == 0), Is.True);
            var offer = view.Offers[0];
            var state = station.Comp;
            if (scenario == "repair")
            {
                var order = SelectOrder(server.ProtoMan);
                var id = state.NextRuntimeId++;
                state.Available.Add(id, new AvailableRepairOrder(id, order.ID));
                var accept = new RepairOrderAcceptMessage(id) { Actor = actor, UiKey = RepairOrderUiKey.Key };
                em.EventBus.RaiseLocalEvent(console, accept);
                Assert.That(state.Active, Is.Not.Null);
                Assert.That(state.Active!.GridUid, Is.Not.EqualTo(ship));
                Assert.That(shoreDock.DockedWith, Is.EqualTo(port));
                Assert.That(View().Quote, Is.EqualTo(view.Quote));
                return;
            }

            if (scenario == "overflow")
            {
                state.RepairPoints = long.MaxValue;
                Confirm(console, view.Quote, offer.Id);
                Assert.That(state.RepairPoints, Is.EqualTo(long.MaxValue));
                Assert.That(state.EngineeringReputation, Is.Zero);
                Assert.That(em.GetComponent<TransformComponent>(ship).MapUid, Is.EqualTo(map.MapUid));
                Assert.That(shipDock.DockedWith, Is.EqualTo(shore));
                Assert.That(shoreDock.DockedWith, Is.EqualTo(port));
                Assert.That(sales.IsEligible(ship), Is.True);
                Assert.That(View().Offers.Select(o => o.Id), Does.Contain(offer.Id));
                Assert.That(state.PendingCleanupGrids, Is.Empty);
                return;
            }

            if (scenario == "price")
            {
                maps.SetTile(ship, em.GetComponent<MapGridComponent>(ship),
                    new Vector2i(0, -9), map.Tile.Tile);
                Confirm(console, view.Quote, offer.Id);
                Assert.That(state.RepairPoints, Is.Zero);
                Assert.That(state.EngineeringReputation, Is.Zero);
                Assert.That(View().Quote, Is.Not.EqualTo(view.Quote));
                Assert.That(View().Price, Is.GreaterThan(view.Price));
                Assert.That(shoreDock.DockedWith, Is.EqualTo(port));
                return;
            }

            var inspection = sales.Inspect(berth);
            var profiles = server.ProtoMan.EnumeratePrototypes<RepairShuttleSaleProfilePrototype>().ToArray();
            Assert.That(profiles, Has.Length.EqualTo(5));
            foreach (var profile in profiles)
            {
                Assert.That(profile.Equipment.GetValueOrDefault(new EntProtoId("ComputerRadar")), Is.EqualTo(1), profile.ID);
                foreach (var (type, count) in profile.Equipment)
                    Assert.That(inspection.Equipment.GetValueOrDefault(type.Id), Is.EqualTo(count), type.Id);
            }

            var radarPower = em.GetComponent<ApcPowerReceiverComponent>(radar);
            radarPower.Powered = false;
            Assert.That(sales.Inspect(berth).Equipment.ContainsKey("ComputerRadar"), Is.False);
            radarPower.Powered = true;

            var appraisal = view.Appraisal!;
            Assert.That(appraisal.Where(e => e.Tile).Sum(e => e.Count), Is.EqualTo(99 * 2));
            Assert.That(view.Price, Is.EqualTo(appraisal.Sum(e => (long) e.UnitValue * e.Count)));
            em.SpawnEntity("Crowbar", OnShip(0, -3));
            Assert.That(sales.Inspect(berth).Price, Is.EqualTo(view.Price));

            shuttle.LinearThrust[0] = 0;
            Assert.That(sales.Inspect(berth).Status, Is.EqualTo("repair-shuttle-sale-thruster"));
            shuttle.LinearThrust[0] = 100;
            supplier.Enabled = false;
            Assert.That(sales.Inspect(berth).Status, Is.EqualTo("repair-shuttle-sale-power-source"));
            supplier.Enabled = true;
            var breaker = em.GetComponent<ApcComponent>(apc);
            breaker.MainBreakerEnabled = false;
            Assert.That(sales.Inspect(berth).Status, Is.EqualTo("repair-shuttle-sale-power-apc"));
            breaker.MainBreakerEnabled = true;
            var receiver = em.GetComponent<ApcPowerReceiverComponent>(pilot);
            receiver.Powered = false;
            Assert.That(sales.Inspect(berth).Status, Is.EqualTo("repair-shuttle-sale-pilot"));
            receiver.Powered = true;
            em.DeleteEntity(dispenser);
            Assert.That(sales.Inspect(berth).Equipment.ContainsKey("ChemDispenserEmpty"), Is.False);
            var empty = Install("ChemDispenserEmpty", 4, -3);
            Assert.That(sales.Inspect(berth).Equipment["ChemDispenserEmpty"], Is.EqualTo(1));
            em.DeleteEntity(empty);
            Install("ChemDispenser", 4, -3);
            Assert.That(sales.Inspect(berth).Price, Is.EqualTo(view.Price));

            // Credit the current balance once, even when another console repeats the same request.
            state.RepairPoints = 27;
            Confirm(console, view.Quote, offer.Id);
            Confirm(other, view.Quote, offer.Id);
            Assert.That(state.RepairPoints, Is.EqualTo(27 + view.Price));
            Assert.That(state.EngineeringReputation, Is.EqualTo(500));
            Assert.That(state.PendingCleanupGrids, Does.Contain(ship));
            Assert.That(sales.IsEligible(ship), Is.False);
            var next = View();
            Assert.That(next.Offers, Has.Length.EqualTo(2));
            Assert.That(next.Offers.Select(o => o.Id), Does.Not.Contain(offer.Id));
            Assert.That(next.Offers.Select(o => o.Id), Does.Contain(view.Offers[1].Id));
            Assert.That(next.Offers.Select(o => o.Profile).Distinct().Count(), Is.EqualTo(2));
            server.System<RepairOrderSystem>().Update(0f);
            Assert.That(em.EntityExists(ship), Is.False);
            Confirm(other, view.Quote, offer.Id);
            Assert.That(state.RepairPoints, Is.EqualTo(27 + view.Price));
            Assert.That(state.EngineeringReputation, Is.EqualTo(500));
        });
        await pair.CleanReturnAsync();
    }
}
