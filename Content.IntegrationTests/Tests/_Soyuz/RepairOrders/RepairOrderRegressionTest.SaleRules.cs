// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Server.Administration;
using Content.Server.DeadSpace._Soyuz.RepairOrders;
using Content.Shared.Administration;
using Content.Shared.Atmos;
using Content.Shared.DeadSpace._Soyuz.RepairOrders;
using Robust.Server.Physics;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using HullCell = Content.Server.DeadSpace._Soyuz.RepairOrders.RepairShuttleSaleSystem.HullCell;

namespace Content.IntegrationTests.Tests._Soyuz.RepairOrders;

public sealed partial class RepairOrderRegressionTest
{
    [TestCase(3, 500, null)]
    [TestCase(4, 0, null)]
    [TestCase(4, 600, 1000L)]
    [TestCase(5, 1000, 1000L)]
    [TestCase(6, 1001, 1101L)]
    [TestCase(4, 1505, 1656L)]
    [TestCase(7, 800, 1000L)]
    [TestCase(7, 1500, 1500L)]
    [TestCase(10, 1500, 1500L)]
    [TestCase(11, 1500, null)]
    public void RetentionPriceBoundaries(int difficulty, int points, long? price)
        => Assert.That(RepairOrderDifficulty.GetRetentionCost(difficulty, points), Is.EqualTo(price));

    [Test]
    public void SaleNeedsSixReachableSealedTiles()
    {
        var cells = new Dictionary<Vector2i, HullCell>();
        var dock = new Vector2i(-1, 0);
        bool Ready() => RepairShuttleSaleSystem.HasAccessibleRoom(cells, Vector2i.Zero, dock);

        for (var x = 0; x < 6; x++)
            cells[new Vector2i(x, 0)] = new HullCell(true, true, false,
                x == 5 ? AtmosDirection.West : AtmosDirection.East | AtmosDirection.West);
        Assert.That(Ready(), Is.True);
        var center = new Vector2i(3, 0);
        var floor = cells[center];
        cells[center] = floor with { Walkable = false };
        Assert.That(Ready(), Is.False);
        cells[center] = floor with { Airflow = AtmosDirection.Invalid };
        Assert.That(Ready(), Is.False);
        cells[center] = floor with { Airflow = floor.Airflow | AtmosDirection.North };
        Assert.That(Ready(), Is.False);
        cells[center] = floor;
        cells[Vector2i.Zero] = floor with { Walkable = false };
        Assert.That(Ready(), Is.False);
    }

    [Test]
    public void SaleRequiresSamePoweredApcsWithoutDischarge()
    {
        var a = new EntityUid(1);
        var b = new EntityUid(2);
        var before = new Dictionary<EntityUid, float> { [a] = 100, [b] = 200 };
        var after = new Dictionary<EntityUid, float> { [a] = 99, [b] = 250 };
        Assert.That(RepairShuttleSaleSystem.StablePower(before, after), Is.True);
        after[a] = 98;
        Assert.That(RepairShuttleSaleSystem.StablePower(before, after), Is.False);
        after.Remove(a);
        Assert.That(RepairShuttleSaleSystem.StablePower(before, after), Is.False);
        after[new EntityUid(3)] = 100;
        Assert.That(RepairShuttleSaleSystem.StablePower(before, after), Is.False);
        Assert.That(RepairShuttleSaleSystem.StablePower(new(), new()), Is.False);
    }

    [Test]
    public async Task RetentionChargesOnceAndExcludesFragments()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var station = CreateStation(em);
            var orders = server.System<RepairOrderSystem>();
            var sales = server.System<RepairShuttleSaleSystem>();
            var order = server.ProtoMan.EnumeratePrototypes<RepairOrderPrototype>()
                .First(p => RepairOrderDifficulty.CanRetain(p.Difficulty));
            var grid = map.Grid.Owner;
            var active = new ActiveRepairOrder(1, order.ID, grid) { MaxPoints = 700 };
            station.Comp.Active = active;
            var result = new CompletedRepairOrder(1, order.ID, 1, 1, 700, 700, 0, 20, RepairOrderResult.Retained)
                { RetentionCost = 1000 };
            Assert.That(sales.IsEligible(grid), Is.True);
            em.AddComponent<RepairRetainedGridComponent>(grid).Station = station.Owner;
            station.Comp.RepairPoints = 999;
            Assert.That(orders.TryCommitTerminalResult(station.Owner, active, result, out _), Is.False);
            Assert.That(station.Comp.Active, Is.SameAs(active));
            station.Comp.RepairPoints = 2100;
            Assert.That(orders.TryCommitTerminalResult(station.Owner, active, result, out _), Is.True);
            Assert.That(orders.TryCommitTerminalResult(station.Owner, active, result, out _), Is.False);
            Assert.That(station.Comp.RepairPoints, Is.EqualTo(1100));
            Assert.That(station.Comp.EngineeringReputation, Is.EqualTo(20));
            Assert.That(sales.IsEligible(grid), Is.False);

            var fragment = server.System<SharedMapSystem>().CreateGridEntity(map.MapId);
            Assert.That(sales.IsEligible(fragment.Owner), Is.True);
            var split = new GridSplitEvent([fragment.Owner], grid);
            em.EventBus.RaiseLocalEvent(grid, ref split);
            Assert.That(sales.IsEligible(fragment.Owner), Is.False);
            Assert.That(em.GetComponent<RepairRetainedGridComponent>(fragment.Owner).Station, Is.EqualTo(station.Owner));
            em.DeleteEntity(station.Owner);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AdminPointsAllowDebtRejectOverflowAndPermitCompletion()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var station = CreateStation(em);
            var host = server.ResolveDependency<IConsoleHost>();
            var command = host.AvailableCommands["repairorderpoints"];
            Assert.That(command, Is.TypeOf<RepairOrderPointsCommand>());
            Assert.That(command.GetType().GetCustomAttribute<AdminCommandAttribute>()?.Flags, Is.EqualTo(AdminFlags.Admin));
            var shell = new ConsoleShell(host, null, true);
            void Change(long delta) => command.Execute(shell, string.Empty,
                [em.GetNetEntity(station.Owner).ToString(), delta.ToString()]);

            // TestingServerConsoleHost turns every WriteError into an NUnit assertion.
            void ExpectOverflow(long delta)
            {
                var error = Assert.Throws<AssertionException>(() => Change(delta));
                Assert.That(error!.Message, Does.Contain("Изменение выходит за допустимые пределы баланса."));
            }

            Change(-100);
            ExpectOverflow(long.MinValue);
            Assert.That(station.Comp.RepairPoints, Is.EqualTo(-100));
            var order = SelectOrder(server.ProtoMan);
            var active = new ActiveRepairOrder(1, order.ID, map.Grid.Owner);
            station.Comp.Active = active;
            var completed = new CompletedRepairOrder(1, order.ID, 1, 1, 50, 50,
                RepairOrderRewardBudget.ForSuccessfulCompletion(50), 10, RepairOrderResult.Completed);
            Assert.That(server.System<RepairOrderSystem>().TryCommitTerminalResult(station.Owner, active, completed, out _), Is.True);
            Assert.That(station.Comp.RepairPoints, Is.EqualTo(-45));
            Change(45);
            Change(long.MaxValue);
            ExpectOverflow(1);
            Assert.That(station.Comp.RepairPoints, Is.EqualTo(long.MaxValue));
            em.DeleteEntity(station.Owner);
        });
        await pair.CleanReturnAsync();
    }
}
