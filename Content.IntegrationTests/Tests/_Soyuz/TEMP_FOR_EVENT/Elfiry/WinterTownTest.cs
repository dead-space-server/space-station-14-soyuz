// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Movement.Components;
using Content.Shared.StepTrigger.Systems;
using System.Linq;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Soyuz.TEMP_FOR_EVENT.Elfiry;

[TestFixture]
public sealed class WinterTownTest
{
    [Test]
    public async Task SnowToSculpture()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (server, client) = pair;
        var map = await pair.CreateTestMap();
        var session = server.PlayerMan.GetSessionById(client.Session!.UserId);
        var em = server.EntMan;
        EntityUid actor = default;
        EntityUid statue = default;
        await server.WaitAssertion(() =>
        {
            foreach (var id in new[] { "SoyuzWinterSnowman", "SoyuzWinterFox", "SoyuzWinterUnathi", "SoyuzWinterElf" })
            {
                var example = em.SpawnAtPosition(id, map.GridCoords);
                var model = em.GetComponent<WinterSculptureComponent>(example);
                Assert.That(model.Model, Is.Not.Empty);
                em.DeleteEntity(example);
            }
            actor = em.SpawnAtPosition("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, actor);
            var tool = em.SpawnAtPosition("SoyuzWinterSnowblower", map.GridCoords);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(actor, tool));
            void Spray()
            {
                em.GetComponent<WinterSnowblowerComponent>(tool).NextSpray = TimeSpan.Zero;
                em.EventBus.RaiseLocalEvent(tool, new AfterInteractEvent(actor, tool, null, map.GridCoords, true));
            }
            for (var i = 0; i < 8; i++)
                Spray();
            var snowQuery = em.EntityQueryEnumerator<WinterSnowComponent>();
            Assert.That(snowQuery.MoveNext(out var snow, out var cover));
            Assert.That(cover.Depth, Is.EqualTo(8));
            Assert.That(snowQuery.MoveNext(out _, out _), Is.False);
            Assert.That(em.HasComponent<SpeedModifierContactsComponent>(snow), Is.False);
            Spray();
            Assert.That(cover.Depth, Is.EqualTo(9));
            Assert.That(em.GetComponent<SpeedModifierContactsComponent>(snow).WalkSpeedModifier, Is.EqualTo(0.95f));
            var step = new StepTriggeredOnEvent(snow, actor);
            em.EventBus.RaiseLocalEvent(snow, ref step);
            Assert.That(cover.Tracks);
            em.EventBus.RaiseLocalEvent(snow, new InteractHandEvent(actor, snow));
            Assert.That(cover.Depth, Is.EqualTo(8));
            Assert.That(em.HasComponent<SpeedModifierContactsComponent>(snow), Is.False);
            var held = server.System<SharedHandsSystem>().EnumerateHeld((actor, null)).Single(item => item != tool);
            em.EventBus.RaiseLocalEvent(snow, new InteractUsingEvent(actor, held, snow, map.GridCoords));
            Assert.That(server.System<SharedStackSystem>().GetCount((held, null)), Is.EqualTo(2));
            Assert.That(cover.Depth, Is.EqualTo(7));
            var shovel = em.SpawnAtPosition("Shovel", map.GridCoords);
            em.EventBus.RaiseLocalEvent(snow, new InteractUsingEvent(actor, shovel, snow, map.GridCoords));
            Assert.That(cover.Depth, Is.Zero);
            statue = em.SpawnAtPosition("SoyuzWinterSculpture5", map.GridCoords);
        });
        await pair.ReallyBeIdle(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Count<WinterSnowComponent>(), Is.Zero);
            var ui = server.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryOpenUi(statue, WinterSculptureUi.Edit, actor));
            var sc = em.GetComponent<WinterSculptureComponent>(statue);
            Assert.That(sc.Volume, Is.EqualTo(13824));
            void Apply(params ulong[] edits) => em.EventBus.RaiseLocalEvent(statue,
                new WinterStrokeMessage(edits) { Actor = actor, UiKey = WinterSculptureUi.Edit });
            Apply(WinterVoxels.Edit(0, 0, 1));
            Apply(WinterVoxels.Edit(0, 0, 3), WinterVoxels.Edit(13823, 0, WinterVoxels.Colors));
            Apply(WinterVoxels.Edit(1, 0, 2), WinterVoxels.Edit(2, 0, WinterVoxels.Colors + 1));
            Assert.That(sc.Revision, Is.EqualTo(2));
            var data = WinterVoxels.Read(sc);
            Assert.That(data[0], Is.EqualTo(1));
            Assert.That(data[1], Is.Zero);
            Assert.That(data[575], Is.EqualTo(WinterVoxels.Colors));
            Assert.That(data[^1], Is.Zero);
        });
        await pair.ReallyBeIdle(5);
        await client.WaitAssertion(() =>
        {
            var sc = client.EntMan.GetComponent<WinterSculptureComponent>(pair.ToClientUid(statue));
            Assert.That(WinterVoxels.Read(sc)[575], Is.EqualTo(WinterVoxels.Colors));
        });
        await pair.CleanReturnAsync();
    }
}
