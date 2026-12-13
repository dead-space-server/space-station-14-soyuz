// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using System.Collections.Generic;
using System.Numerics;
using Content.Server.DeadSpace._Soyuz.MilitiaOperations;
using Content.Server.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Soyuz.MilitiaOperations;

public sealed class MilitiaOperationLatticeTest
{
    [Test]
    public async Task BreakoutRouteAcceptsLatticeButNotOpenSpace()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var definitions = server.ResolveDependency<ITileDefinitionManager>();
        var timing = server.ResolveDependency<IGameTiming>();

        await server.WaitAssertion(() =>
        {
            var start = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            var destination = map.GridCoords.Offset(new Vector2(2.5f, 0.5f));
            var lattice = new Tile(definitions["Lattice"].TileId);
            var bridge = new Vector2i(1, 0);
            maps.SetTile(map.Grid, bridge, lattice);
            maps.SetTile(map.Grid, new Vector2i(2, 0), lattice);

            var raider = entities.SpawnEntity("MilitiaOperationRaiderScout", start);
            server.System<NPCSystem>().WakeNPC(raider);
            var actor = entities.GetComponent<MilitiaOperationActorComponent>(raider);
            var order = new MilitiaSquadOrder(EntityUid.Invalid, [destination], MilitiaSquadTask.Breakout,
                timing.CurTime + TimeSpan.FromSeconds(20), [])
            {
                BreakoutThreat = start,
                BreakoutGoals = new Dictionary<EntityCoordinates, MilitiaBreakoutGoal>
                {
                    [destination] = MilitiaBreakoutGoal.Escape,
                },
            };
            actor.SquadOrder = order;
            var operations = server.System<MilitiaOperationSystem>();

            Assert.That(operations.PrepareDirectSquadPath(raider, order, destination), Is.Not.Null);

            maps.SetTile(map.Grid, bridge, new Tile(definitions["TrainLattice"].TileId));
            Assert.That(operations.PrepareDirectSquadPath(raider, order, destination), Is.Not.Null);

            maps.SetTile(map.Grid, bridge, new Tile(definitions["FloorInvisible"].TileId));
            Assert.That(operations.PrepareDirectSquadPath(raider, order, destination), Is.Not.Null);

            maps.SetTile(map.Grid, bridge, Tile.Empty);
            Assert.That(operations.PrepareDirectSquadPath(raider, order, destination), Is.Null);

            entities.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }
}
