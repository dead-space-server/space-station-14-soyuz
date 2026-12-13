// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using System.Linq;
using Content.Shared.DeadSpace._Soyuz.RepairOrders;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Soyuz.RepairOrders;

[TestFixture]
public sealed class RepairOrderMapLoadTest
{
    private readonly record struct RepairOrderGridUsage(
        string PrototypeId,
        string Kind,
        ResPath Path);

    [Test]
    public async Task RepairOrderGridsLoad()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entManager = server.ResolveDependency<IEntityManager>();
        var mapLoader = entManager.System<MapLoaderSystem>();
        var mapSystem = entManager.System<SharedMapSystem>();
        var prototypeManager = server.ResolveDependency<IPrototypeManager>();

        await server.WaitPost(() =>
        {
            var repairOrders = prototypeManager.EnumeratePrototypes<RepairOrderPrototype>()
                .OrderBy(order => order.ID)
                .ToArray();

            Assert.That(repairOrders, Is.Not.Empty, "No RepairOrderPrototype instances were loaded.");

            var paths = repairOrders
                .SelectMany(order => new[]
                {
                    new RepairOrderGridUsage(order.ID, "Target", order.TargetGridPath),
                })
                .GroupBy(usage => usage.Path)
                .OrderBy(group => group.Key.ToString(), StringComparer.Ordinal);

            foreach (var pathGroup in paths)
            {
                var path = pathGroup.Key;
                var usages = string.Join(", ", pathGroup.Select(usage => $"{usage.PrototypeId} ({usage.Kind})"));
                var diagnostic = $"Repair Order grid '{path}' used by: {usages}.";
                var failingLogCount = pair.ServerLogHandler.FailingLogs.Count;

                mapSystem.CreateMap(out var mapId);
                try
                {
                    Entity<MapGridComponent>? grid;
                    bool loaded;

                    try
                    {
                        loaded = mapLoader.TryLoadGrid(mapId, path, out grid);
                    }
                    catch (Exception exception)
                    {
                        throw new Exception($"Failed to load {diagnostic}", exception);
                    }

                    Assert.That(loaded, Is.True, $"Failed to load {diagnostic}");
                    Assert.That(grid!.Value.Comp.LocalAABB.Size.X, Is.GreaterThan(0f),
                        $"Loaded grid has no width. {diagnostic}");
                    Assert.That(grid.Value.Comp.LocalAABB.Size.Y, Is.GreaterThan(0f),
                        $"Loaded grid has no height. {diagnostic}");
                }
                finally
                {
                    mapSystem.DeleteMap(mapId);
                }

                var mapErrorLogs = pair.ServerLogHandler.FailingLogs
                    .Skip(failingLogCount)
                    .ToArray();
                Assert.That(mapErrorLogs, Is.Empty,
                    $"Error logs were emitted while loading {diagnostic}\n{string.Join('\n', mapErrorLogs)}");
            }
        });

        await pair.CleanReturnAsync();
    }
}
