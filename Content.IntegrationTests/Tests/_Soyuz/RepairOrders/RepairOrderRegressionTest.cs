// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server.DeadSpace._Soyuz.RepairOrders;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Access.Components;
using Content.Shared.Charges.Systems;
using Content.Shared.DeadSpace._Soyuz.RepairOrders;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Station.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Serilog.Events;

namespace Content.IntegrationTests.Tests._Soyuz.RepairOrders;

[TestFixture]
public sealed partial class RepairOrderRegressionTest
{
    private const string SubscriberFailure = "Expected repair activation subscriber failure";

    [TestCase(false)]
    [TestCase(true)]
    public async Task ThrowingActivationSubscriberPreservesCommitAndCleanup(bool throwingLogSink)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var orders = server.System<RepairOrderSystem>();
        var listener = server.System<RepairOrderActivationTestSystem>();
        var loggedFailures = 0;
        EntityUid repairGrid = default;
        bool JudgeLog(string sawmill, LogEvent log)
        {
            if (sawmill != "repair_orders")
                return false;

            var message = log.RenderMessage();
            if (message.Contains("post-commit activation event failed:") && message.Contains(SubscriberFailure))
            {
                loggedFailures++;
                if (throwingLogSink)
                    throw new InvalidOperationException("Expected post-commit log sink failure");
                return true;
            }

            return IsAbortLog(sawmill, log);
        }

        pair.ServerLogHandler.JudgeLog += JudgeLog;
        try
        {
            await server.WaitPost(() =>
            {
                var station = CreateStation(entMan);
                server.System<StationSystem>().AddGridToStation(station.Owner, map.Grid);
                var console = entMan.SpawnEntity("RepairOrdersConsole", map.GridCoords);
                // This test exercises activation, with console access already granted.
                entMan.RemoveComponent<AccessReaderComponent>(console);
                var actor = entMan.SpawnEntity(null, map.GridCoords);
                var prototype = SelectOrder(server.ProtoMan);
                var runtimeId = station.Comp.NextRuntimeId++;
                station.Comp.Available.Clear();
                station.Comp.Available.Add(runtimeId, new AvailableRepairOrder(runtimeId, prototype.ID));
                var called = 0;
                var observedCompleteCommit = false;
                listener.OnActivated = ev =>
                {
                    called++;
                    repairGrid = ev.GridUid;
                    var active = station.Comp.Active;
                    observedCompleteCommit = ev.Station == station.Owner && active != null &&
                        active.GridUid == repairGrid && active.BlueprintReady && active.TotalTasks > 0 &&
                        active.ActivationConsole == console && active.ExpiresAt == active.StartedAt + prototype.RepairTime &&
                        station.Comp.LastRepairConsoleCoordinates?.EntityId == map.Grid.Owner &&
                        !station.Comp.Available.ContainsKey(runtimeId) && !station.Comp.Accepting;
                    throw new InvalidOperationException(SubscriberFailure);
                };

                try
                {
                    var message = new RepairOrderAcceptMessage(runtimeId) { Actor = actor, UiKey = RepairOrderUiKey.Key };
                    Assert.DoesNotThrow(() => entMan.EventBus.RaiseLocalEvent(console, message));
                    Assert.That(called, Is.EqualTo(1));
                    Assert.That(loggedFailures, Is.EqualTo(1));
                    Assert.That(observedCompleteCommit, Is.True, "Subscriber must observe a fully committed session.");
                    Assert.That(station.Comp.Active, Is.Not.Null);
                    Assert.That(station.Comp.Active!.GridUid, Is.EqualTo(repairGrid));
                    Assert.That(station.Comp.Available.ContainsKey(runtimeId), Is.False);
                    Assert.That(station.Comp.Accepting, Is.False);
                    Assert.That(entMan.EntityExists(repairGrid), Is.True);
                    Assert.That(entMan.GetComponent<RepairBlueprintComponent>(repairGrid).Ready, Is.True);
                    Assert.That(server.System<SharedUserInterfaceSystem>().TryGetUiState<RepairOrderBoundUserInterfaceState>(
                        console, RepairOrderUiKey.Key, out var ui), Is.True);
                    Assert.That(ui!.Active?.RuntimeId, Is.EqualTo(runtimeId));
                    Assert.That(ui.Accepting, Is.False, "The final UI refresh must still run after a subscriber failure.");

                    Assert.That(orders.AbortActiveOrder(station.Owner, repairGrid, RepairOrderAbortReason.ValidationRuntimeLost), Is.True);
                    Assert.That(station.Comp.Active, Is.Null);
                    Assert.That(station.Comp.PendingCleanupGrids, Does.Contain(repairGrid));
                    Assert.That(entMan.HasComponent<RepairOrderCleanupComponent>(repairGrid), Is.True);
                    Assert.That(entMan.EntityExists(repairGrid), Is.True);
                    Assert.That(orders.AbortActiveOrder(station.Owner, repairGrid, RepairOrderAbortReason.ValidationRuntimeLost), Is.False);

                    // Cleanup runs outside lifecycle callbacks and deletes an unoccupied grid synchronously.
                    orders.Update(0f);
                    Assert.That(entMan.HasComponent<RepairBlueprintComponent>(repairGrid), Is.False);
                    Assert.That(entMan.EntityExists(repairGrid), Is.False);
                    Assert.That(station.Comp.PendingCleanupGrids, Is.Empty);
                }
                finally
                {
                    listener.OnActivated = null;
                    entMan.DeleteEntity(station.Owner);
                }
            });
            await pair.RunTicksSync(2);
            await server.WaitPost(() => Assert.That(entMan.EntityExists(repairGrid), Is.False));
        }
        finally
        {
            pair.ServerLogHandler.JudgeLog -= JudgeLog;
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DirtyCellBatchPreservesUnchangedProgressAndRecalculatesRepairs()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var stationMap = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var validation = server.System<RepairOrderValidationSystem>();

        await server.WaitPost(() =>
        {
            var station = CreateStation(entMan);
            server.System<StationSystem>().AddGridToStation(station.Owner, stationMap.Grid);
            var console = entMan.SpawnEntity("RepairOrdersConsole", stationMap.GridCoords);
            var uiSystem = server.System<SharedUserInterfaceSystem>();
            maps.CreateMap(out var mapId);
            EntityUid repairGrid = default;
            try
            {
                var prototype = SelectOrder(server.ProtoMan);
                Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(mapId, prototype.TargetGridPath, out var loaded), Is.True);
                var grid = loaded!.Value;
                repairGrid = grid.Owner;
                Assert.That(validation.TryPrepareSession(station.Owner, station.Comp.NextRuntimeId++, prototype.ID, repairGrid, out var active), Is.True);
                active.ExpiresAt = TimeSpan.MaxValue;
                station.Comp.Active = active;
                server.System<RepairOrderSystem>().RefreshStationUis(station.Owner);
                Assert.That(uiSystem.TryGetUiState<RepairOrderBoundUserInterfaceState>(console, RepairOrderUiKey.Key, out var initialUi), Is.True);
                var blueprint = entMan.GetComponent<RepairBlueprintComponent>(repairGrid);
                var cells = blueprint.ExpectedCells.Where(entry => entry.Value.Tile is { Points: > 0 }).Take(2).ToArray();
                Assert.That(cells, Has.Length.EqualTo(2));
                Assert.That(blueprint.FullyMatchesTarget, Is.True);
                var initial = (active.CompletedTasks, active.TotalTasks, active.CurrentPoints, active.MaxPoints);
                var tiles = cells.Select(entry => maps.GetTileRef(repairGrid, grid.Comp, entry.Key).Tile).ToArray();

                // Cosmetic tile rotations dirty both cells without changing any validation requirement.
                for (var i = 0; i < cells.Length; i++)
                    maps.SetTile(repairGrid, grid.Comp, cells[i].Key,
                        new Tile(tiles[i].TypeId, tiles[i].Flags, tiles[i].Variant, (byte) (tiles[i].RotationMirroring ^ 1)));
                validation.Update(0f);
                Assert.That((active.CompletedTasks, active.TotalTasks, active.CurrentPoints, active.MaxPoints), Is.EqualTo(initial));
                Assert.That(blueprint.FullyMatchesTarget, Is.True);
                Assert.That(uiSystem.TryGetUiState<RepairOrderBoundUserInterfaceState>(console, RepairOrderUiKey.Key, out var unchangedUi), Is.True);
                Assert.That(unchangedUi, Is.SameAs(initialUi), "An unchanged dirty batch must not publish another UI state.");

                // Materials within the same layer are equivalent; analyzer visuals retain the target tile.
                var definitions = server.ResolveDependency<ITileDefinitionManager>();
                for (var i = 0; i < cells.Length; i++)
                {
                    var originalLayer = RepairValueCatalog.GetTileLayer((Content.Shared.Maps.ContentTileDefinition) definitions[tiles[i].TypeId]);
                    var otherTile = definitions.Cast<Content.Shared.Maps.ContentTileDefinition>().First(definition =>
                        RepairValueCatalog.GetTileLayer(definition) == originalLayer && definition.TileId != tiles[i].TypeId);
                    maps.SetTile(repairGrid, grid.Comp, cells[i].Key, new Tile(otherTile.TileId));
                }
                validation.Update(0f);
                Assert.That((active.CompletedTasks, active.TotalTasks, active.CurrentPoints, active.MaxPoints), Is.EqualTo(initial));
                Assert.That(blueprint.FullyMatchesTarget, Is.True);
                Assert.That(uiSystem.TryGetUiState<RepairOrderBoundUserInterfaceState>(console, RepairOrderUiKey.Key, out var changedUi), Is.True);
                Assert.That(changedUi, Is.SameAs(initialUi));
                Assert.That(validation.TryRevalidateForCompletion(repairGrid, out var matches), Is.True);
                Assert.That(matches, Is.True);
                for (var i = 0; i < cells.Length; i++)
                    Assert.That(cells[i].Value.Tile!.TileId, Is.EqualTo(tiles[i].TypeId));

                for (var i = 0; i < cells.Length; i++)
                    maps.SetTile(repairGrid, grid.Comp, cells[i].Key, tiles[i]);
                validation.Update(0f);
                Assert.That((active.CompletedTasks, active.TotalTasks, active.CurrentPoints, active.MaxPoints), Is.EqualTo(initial));
                Assert.That(uiSystem.TryGetUiState<RepairOrderBoundUserInterfaceState>(console, RepairOrderUiKey.Key, out var restoredUi), Is.True);
                Assert.That(validation.TryRevalidateForCompletion(repairGrid, out matches), Is.True);
                Assert.That(matches, Is.True);
                Assert.That(validation.TryRevalidateForCompletion(repairGrid, out matches), Is.True);
                Assert.That(matches, Is.True);
                Assert.That(uiSystem.TryGetUiState<RepairOrderBoundUserInterfaceState>(console, RepairOrderUiKey.Key, out var revalidatedUi), Is.True);
                Assert.That(revalidatedUi, Is.SameAs(restoredUi), "Unchanged full validation must not publish another UI state.");
                Assert.That(blueprint.CompletedTasks, Is.EqualTo(active.CompletedTasks));
                Assert.That(blueprint.CurrentPoints, Is.EqualTo(active.CurrentPoints));
            }
            finally
            {
                station.Comp.Active = null;
                if (repairGrid.IsValid())
                    validation.DiscardPreparedSession(repairGrid);
                maps.DeleteMap(mapId);
                entMan.DeleteEntity(station.Owner);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EngineerCanReconstructThrusterOnOccupiedBlueprintCell()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var validation = server.System<RepairOrderValidationSystem>();
        await server.WaitPost(() =>
        {
            var station = CreateStation(entMan);
            maps.CreateMap(out var mapId);
            try
            {
                ProtoId<RepairOrderPrototype> orderId = "RepairOrderHephaestusLevel10";
                var prototype = server.ProtoMan.Index(orderId);
                Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(mapId, prototype.TargetGridPath, out var loaded), Is.True);
                var grid = loaded!.Value;
                var thruster = entMan.EntityQuery<ThrusterComponent, TransformComponent>()
                    .First(entry => entry.Item2.ParentUid == grid.Owner && entry.Item2.Anchored &&
                        entMan.GetComponent<MetaDataComponent>(entry.Item2.Owner).EntityPrototype?.ID == "Thruster");
                var coordinates = thruster.Item2.Coordinates;
                var cell = maps.TileIndicesFor(grid.Owner, grid.Comp, coordinates);
                entMan.DeleteEntity(thruster.Item2.Owner);

                Assert.That(validation.TryPrepareSession(station.Owner, 1, prototype.ID, grid.Owner, out var active), Is.True);
                active.ExpiresAt = TimeSpan.MaxValue;
                station.Comp.Active = active;
                var railing = entMan.SpawnEntity("Railing", coordinates);
                var table = entMan.SpawnEntity("Table", coordinates);
                var playerCoordinates = new EntityCoordinates(grid.Owner, coordinates.Position + new Vector2(0, -0.2f));
                var player = entMan.SpawnEntity("MobHuman", playerCoordinates);
                var pda = entMan.SpawnEntity("EngineerPDA", playerCoordinates);
                Assert.That(server.System<InventorySystem>().TryEquip(player, pda, "id", silent: true, force: true), Is.True);
                var tablet = entMan.SpawnEntity("RepairReconstructionTablet", playerCoordinates);
                var reconstructor = entMan.GetComponent<RepairReconstructorComponent>(tablet);
                reconstructor.Delay = 0;
                Assert.That(server.System<SharedHandsSystem>().TryPickup(player, tablet), Is.True);
                var charges = server.System<SharedChargesSystem>();
                charges.SetCharges(tablet, 1000);

                var interaction = server.System<SharedInteractionSystem>();
                interaction.UserInteraction(player, coordinates, railing);
                interaction.UserInteraction(player, coordinates, railing);
                Assert.That(reconstructor.SelectionEnd, Is.EqualTo(cell));
                Assert.That(reconstructor.BlockedCells, Is.Empty, "Unrelated structures must not mark the thruster repair as skipped.");
                Assert.That(reconstructor.QuotedCost, Is.GreaterThan(0));
                var cost = reconstructor.QuotedCost!.Value;
                Assert.That(interaction.UseInHandInteraction(player, tablet), Is.True);
                Assert.That(charges.GetCurrentCharges(tablet), Is.EqualTo(1000 - cost));
                Assert.That(maps.GetAnchoredEntities(grid.Owner, grid.Comp, cell), Does.Contain(railing));
                Assert.That(maps.GetAnchoredEntities(grid.Owner, grid.Comp, cell), Does.Contain(table));
                Assert.That(maps.GetAnchoredEntities(grid.Owner, grid.Comp, cell).Any(entity =>
                    entMan.GetComponent<MetaDataComponent>(entity).EntityPrototype?.ID == "Thruster"), Is.True);
            }
            finally
            {
                station.Comp.Active = null;
                maps.DeleteMap(mapId);
                entMan.DeleteEntity(station.Owner);
            }
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ShuttleControlsFollowRepairLifecycleWithoutAffectingOrdinaryShuttles(bool complete)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var controls = server.System<ShuttleControlSystem>();
        var orders = server.System<RepairOrderSystem>();
        pair.ServerLogHandler.JudgeLog += IsAbortLog;
        try
        {
            await server.WaitPost(() =>
            {
                var station = CreateStation(entMan);
                var repairGrid = server.MapMan.CreateGridEntity(map.MapId);
                entMan.EnsureComponent<ShuttleComponent>(repairGrid.Owner);
                entMan.EnsureComponent<ShuttleComponent>(map.Grid.Owner);
                try
                {
                    AssertControls(map.Grid.Owner, true);
                    AssertControls(repairGrid.Owner, true);
                    var prototype = SelectOrder(server.ProtoMan);
                    var active = new ActiveRepairOrder(station.Comp.NextRuntimeId++, prototype.ID, repairGrid.Owner)
                    {
                        ExpiresAt = TimeSpan.MaxValue,
                    };
                    station.Comp.Active = active;
                    AssertControls(repairGrid.Owner, false);
                    AssertControls(map.Grid.Owner, true);

                    if (complete)
                    {
                        var result = new CompletedRepairOrder(active.RuntimeId, active.Prototype, 0, 0, 0, 0, 0,
                            RepairOrderResult.Completed, true, null, Array.Empty<RepairOrderRewardResult>());
                        Assert.That(orders.TryCommitCompletion(station.Owner, active, result, out var cleanupGrid), Is.True);
                        orders.CleanupTerminalGrid(station.Owner, cleanupGrid);
                        Assert.That(station.Comp.PendingCleanupGrids, Does.Contain(repairGrid.Owner));
                        // Terminal grids stay locked until deletion, including the deferred-cleanup interval.
                        AssertControls(repairGrid.Owner, false);
                    }
                    else
                    {
                        Assert.That(orders.AbortActiveOrder(station.Owner, repairGrid.Owner, RepairOrderAbortReason.ValidationRuntimeLost), Is.True);
                        AssertControls(repairGrid.Owner, false);
                    }

                    Assert.That(station.Comp.Active, Is.Null);
                    Assert.That(station.Comp.PendingCleanupGrids, Does.Contain(repairGrid.Owner));
                    Assert.That(entMan.HasComponent<RepairOrderCleanupComponent>(repairGrid.Owner), Is.True);
                    Assert.That(entMan.EntityExists(repairGrid.Owner), Is.True);
                    orders.Update(0f);
                    Assert.That(entMan.EntityExists(repairGrid.Owner), Is.False);
                    Assert.That(station.Comp.PendingCleanupGrids, Is.Empty);
                    // The policy retains no stale ownership after cleanup. This does not resurrect the grid.
                    AssertControls(repairGrid.Owner, true);
                    AssertControls(map.Grid.Owner, true);
                }
                finally
                {
                    entMan.DeleteEntity(station.Owner);
                }
            });
        }
        finally
        {
            pair.ServerLogHandler.JudgeLog -= IsAbortLog;
        }

        await pair.CleanReturnAsync();
        return;

        void AssertControls(EntityUid grid, bool allowed)
        {
            foreach (var type in Enum.GetValues<ShuttleControlType>())
            {
                Assert.That(controls.CanControl(grid, type, out var reason), Is.EqualTo(allowed), $"{grid}: {type}");
                Assert.That(reason, allowed ? Is.Null : Is.Not.Null.And.Not.Empty);
                var attempt = new ShuttleControlAttemptEvent(grid, type, null);
                entMan.EventBus.RaiseLocalEvent(grid, ref attempt, true);
                Assert.That(attempt.Cancelled, Is.EqualTo(!allowed), $"Event contract: {type}");
            }
        }
    }

    private static Entity<RepairOrderStationComponent> CreateStation(IEntityManager entMan)
    {
        var uid = entMan.SpawnEntity(null, MapCoordinates.Nullspace);
        entMan.AddComponent<StationDataComponent>(uid);
        var state = entMan.AddComponent<RepairOrderStationComponent>(uid);
        state.PoolInitialized = true;
        state.NextOffer = TimeSpan.MaxValue;
        return (uid, state);
    }

    private static RepairOrderPrototype SelectOrder(IPrototypeManager prototypes)
    {
        return prototypes.EnumeratePrototypes<RepairOrderPrototype>()
            .OrderBy(order => order.Difficulty)
            .ThenBy(order => order.ID, StringComparer.Ordinal)
            .First();
    }

    private static bool IsAbortLog(string sawmill, LogEvent log)
    {
        return sawmill == "repair_orders" && log.Level == LogEventLevel.Warning &&
            log.RenderMessage().StartsWith("Aborted repair order ", StringComparison.Ordinal);
    }
}
