// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Linq;
using Content.Shared.NodeContainer;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Soyuz.Power;

[TestFixture]
public sealed class CableGridSplitTest
{
    [TestCase("CableHV", "CableHVStack1")]
    [TestCase("CableMV", "CableMVStack1")]
    [TestCase("CableApcExtension", "CableApcStack1")]
    public async Task SplitKeepsWiringAndDropsOnlyTheRemovedTile(string cable, string coil)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var entities = server.EntMan;
        var wires = new EntityUid[6];
        var initialCoils = 0;

        int CountCoils() => entities.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == coil);
        Node Power(int x) => entities.GetComponent<NodeContainerComponent>(wires[x]).Nodes["power"];

        await server.WaitAssertion(() =>
        {
            initialCoils = CountCoils();
            for (var x = 0; x < wires.Length; x++)
            {
                var tile = new Vector2i(x, 0);
                maps.SetTile(map.Grid, tile, map.Tile.Tile);
                wires[x] = entities.SpawnEntity(cable, maps.GridTileToLocal(map.Grid.Owner, map.Grid.Comp, tile));
            }
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(Power(0).NodeGroup, Is.Not.Null);
            Assert.That(Power(5).NodeGroup, Is.SameAs(Power(0).NodeGroup));
            var splitting = server.CfgMan.GetCVar(CVars.GridSplitting);
            try
            {
                server.CfgMan.SetCVar(CVars.GridSplitting, true);
                // The smaller section (tiles 4 and 5) moves to a new grid.
                maps.SetTile(map.Grid, new Vector2i(3, 0), Tile.Empty);
            }
            finally
            {
                server.CfgMan.SetCVar(CVars.GridSplitting, splitting);
            }
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.EntityExists(wires[3]), Is.False);
            Assert.That(CountCoils(), Is.EqualTo(initialCoils + 1));
            var detached = entities.GetComponent<TransformComponent>(wires[4]).GridUid;
            Assert.That(detached, Is.Not.Null.And.Not.EqualTo(map.Grid.Owner));
            for (var x = 0; x < wires.Length; x++)
            {
                if (x == 3)
                    continue;

                var transform = entities.GetComponent<TransformComponent>(wires[x]);
                Assert.That(transform.Anchored, Is.True);
                Assert.That(transform.GridUid, Is.EqualTo(x < 3 ? map.Grid.Owner : detached));
                Assert.That(Power(x).NodeGroup, Is.Not.Null);
                Assert.That(Power(x).NodeGroup, Is.SameAs(Power(x < 3 ? 0 : 4).NodeGroup));
            }
            Assert.That(Power(4).NodeGroup, Is.Not.SameAs(Power(0).NodeGroup));
            entities.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }
}
