// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using System.Linq;
using Content.Server.DeadSpace._Soyuz.Fusion;
using Content.Server.Power.Components;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.Nodes;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Prototypes;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.DeadSpace;

[TestFixture]
public sealed class FusionInstallationTest
{
    [Test]
    public async Task LoadRunAndDisconnect()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var loader = server.System<MapLoaderSystem>();
        FusionChamberComponent core = null!;
        IsotopeSeparatorComponent separator = null!;
        EntityUid chamber = default;
        await server.WaitAssertion(() =>
        {
            var gas = server.ResolveDependency<IPrototypeManager>().Index<GasPrototype>(nameof(Gas.Deuterium));
            Assert.That(gas.SpecificHeat, Is.EqualTo(20));
            Assert.That(loader.TryLoadMap(new ResPath("/Maps/Test/soyuz_fusion.yml"), out var map, out _), Is.True);
            var mapId = map!.Value.Comp.MapId;
            if (!maps.IsInitialized(mapId))
                maps.InitializeMap(mapId);
            var query = em.EntityQueryEnumerator<FusionChamberComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var c, out var transform))
            {
                if (transform.MapID != mapId)
                    continue;
                chamber = uid;
                core = c;
            }
            Assert.That(core, Is.Not.Null);
            var devices = em.EntityQueryEnumerator<IsotopeSeparatorComponent, TransformComponent>();
            while (devices.MoveNext(out _, out var s, out var transform))
            {
                if (transform.MapID == mapId)
                    separator = s;
            }
            Assert.That(separator, Is.Not.Null);
            separator.Enabled = true;
            core.Feed = core.TritiumFeed = 50;
            core.Field = 70;
            core.Exhaust = 65;
            core.Heater = 100;
        });
        await server.WaitRunTicks(160);
        await server.WaitAssertion(() =>
        {
            TestContext.Out.WriteLine($"D={core.Deuterium}, T={core.Tritium}, separator={separator.Production}, plasma={core.Plasma}, load={core.Load}");
            foreach (var id in core.Slots)
            {
                if (id == null)
                    continue;
                var module = em.GetComponent<NeutronConverterComponent>(id.Value);
                TestContext.Out.WriteLine($"Slot {id} flow={module.Flow}, absorption={module.Absorbed}, delivery={module.Delivered}");
            }
            Assert.That(core.Slots.Where(x => x.HasValue).Distinct().Count(), Is.EqualTo(4));
            Assert.That(separator.Powered, Is.True);
            Assert.That(separator.Production, Is.EqualTo(1f).Within(0.001f));
            Assert.That(core.Deuterium, Is.Positive);
            Assert.That(core.Tritium, Is.Positive);
            Assert.That(core.Plasma, Is.Positive);
            foreach (var slot in core.Slots)
                Assert.That(em.GetComponent<NeutronConverterComponent>(slot!.Value).Flow, Is.Positive);
            Assert.That(core.Burn, Is.Zero);
        });
        var timing = server.ResolveDependency<IGameTiming>();
        await server.WaitRunTicks(92 * timing.TickRate);
        await server.WaitAssertion(() =>
        {
            TestContext.Out.WriteLine($"Pilot burn {core.Plasma:F1} MK, power {core.Power:F1} MW");
            Assert.That(core.Plasma, Is.GreaterThan(65));
            Assert.That(core.History.Count, Is.EqualTo(FusionUiState.Samples * 2));
            Assert.That(core.History.Distinct().Count(), Is.GreaterThan(10));
            core.Field = 100;
            core.Heater = 0;
            core.Feed = core.TritiumFeed = 100;
        });
        await server.WaitRunTicks(100 * timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(core.Plasma, Is.GreaterThanOrEqualTo(core.Optimum));
        });
        await server.WaitRunTicks(45 * timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(core.Burn, Is.EqualTo(0.5f).Within(0.002f));
            Assert.That(core.Helium, Is.Positive);
            foreach (var slot in core.Slots)
            {
                var m = em.GetComponent<NeutronConverterComponent>(slot!.Value);
                Assert.That(m.Chamber, Is.EqualTo(chamber));
                Assert.That(server.System<NodeContainerSystem>().TryGetNode(slot.Value, "outlet", out PipeNode pipe), Is.True);
                TestContext.Out.WriteLine($"Flow {m.Flow:F1} mol/s, inlet {m.Inlet:F0} K, outlet {m.Outlet:F0} K, pipe {pipe!.Air.Temperature:F0} K, transferred {m.Cooling:F1} MW");
                Assert.That(m.Outlet, Is.InRange(30000, 60000));
                Assert.That(m.Cooling, Is.GreaterThan(55));
                Assert.That(pipe.Air.Temperature, Is.GreaterThan(m.Inlet));
                Assert.That(m.Delivered, Is.GreaterThan(0).And.LessThanOrEqualTo(30.001f));
            }
            var delivered = core.Slots.Sum(slot => em.GetComponent<NeutronConverterComponent>(slot!.Value).Delivered);
            TestContext.Out.WriteLine($"Full output={delivered} MW, load={core.Load} MW, chamber={core.Plasma} MK");
            Assert.That(delivered, Is.InRange(119f, 120.01f));
            Assert.That(delivered - core.Load, Is.InRange(100f, 105f));
            core.Hull = core.Critical + 100;
            var hotModule = em.GetComponent<NeutronConverterComponent>(core.Slots[0]!.Value);
            hotModule.Temperature = hotModule.Critical + 100;
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(core.Integrity, Is.LessThan(1));
            Assert.That(core.Burn, Is.Positive);
            Assert.That(core.Scram, Is.False);
            var hotModule = em.GetComponent<NeutronConverterComponent>(core.Slots[0]!.Value);
            Assert.That(hotModule.Integrity, Is.LessThan(1));
            Assert.That(hotModule.Delivered, Is.Positive);
            em.DeleteEntity(core.Slots[0]!.Value);
            em.GetComponent<PowerConsumerComponent>(chamber).ClearNet();
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(core.Slots[0], Is.Null);
            Assert.That(core.Burn, Is.Zero);
            Assert.That(core.Scram, Is.False);
            Assert.That(core.Field, Is.EqualTo(100));
            FusionPhysics.Shutdown(core);
            Assert.That(core.Scram, Is.True);
            var mapId = em.GetComponent<TransformComponent>(chamber).MapID;
            var saved = new ResPath("/fusion-roundtrip.yml");
            var energy = core.Energy;
            Assert.That(loader.TrySaveMap(mapId, saved), Is.True);
            maps.DeleteMap(mapId);
            Assert.That(loader.TryLoadMap(saved, out var map, out _), Is.True);
            var reloaded = em.EntityQueryEnumerator<FusionChamberComponent, TransformComponent>();
            var found = false;
            while (reloaded.MoveNext(out _, out var restored, out var transform))
            {
                if (transform.MapID != map!.Value.Comp.MapId)
                    continue;
                Assert.That(restored.Scram, Is.True);
                Assert.That(restored.Energy, Is.EqualTo(energy).Within(0.01));
                found = true;
            }
            Assert.That(found, Is.True);
            maps.DeleteMap(map!.Value.Comp.MapId);
        });
        await pair.CleanReturnAsync();
    }
}
