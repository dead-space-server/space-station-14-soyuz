// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT

using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server.DeadSpace._Soyuz.MilitiaOperations;
using Content.Server.NPC.HTN;
using Content.Server.Power.Components;
using Content.Shared.Access.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DeadSpace._Soyuz.MilitiaOperations;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Soyuz.MilitiaOperations;

public sealed class MilitiaOperationLaunchTest
{
    [TestCase("MilitiaOperationDesant", 2)]
    [TestCase("MilitiaOperationScience", 2)]
    [TestCase("MilitiaOperationCargo", 2)]
    [TestCase("MilitiaOperationFlagship", 4)]
    [TestCase("MilitiaOperationUtilization", 2)]
    public async Task ConsoleLaunchesOneGridWithCrewAndEvidence(string id, int assaultLimit)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entities = server.EntMan;
        Mission mission = default!;

        await server.WaitAssertion(() =>
        {
            mission = Launch(pair, map, id);
            var active = mission.Active;
            var prototype = server.ProtoMan.Index(active.Prototype);
            var config = server.ProtoMan.Index(mission.State.Config);
            var grid = active.Grids.Single();
            var marker = entities.GetComponent<MilitiaOperationGridComponent>(grid);
            Assert.That(grid, Is.Not.EqualTo(map.Grid.Owner));
            Assert.That(entities.GetComponent<TransformComponent>(grid).MapUid, Is.EqualTo(map.MapUid));
            Assert.That(marker.Operation, Is.EqualTo(active.Id));
            Assert.That(entities.GetComponent<MilitiaOperationStateComponent>(marker.Controller), Is.SameAs(mission.State));
            Assert.That(active.Crew.Count, Is.InRange(prototype.MinimumCrew, prototype.MaximumCrew));

            var document = entities.GetComponent<MilitiaOperationDocumentComponent>(active.Document);
            Assert.That(document.Operation, Is.EqualTo(active.Id));
            Assert.That(document.Controller, Is.EqualTo(marker.Controller));
            var roster = entities.GetComponent<MilitiaOperationActorComponent>(active.Crew.First()).AssaultRoster;
            Assert.That(roster?.Limit, Is.EqualTo(assaultLimit));
            var callsigns = new HashSet<string>();
            var positions = new HashSet<EntityCoordinates>();
            var medics = 0;
            var guards = 0;
            foreach (var uid in active.Crew)
            {
                var owner = entities.GetComponent<MilitiaOperationEnemyComponent>(uid);
                var actor = entities.GetComponent<MilitiaOperationActorComponent>(uid);
                var speech = entities.GetComponent<MilitiaSquadSpeechComponent>(uid);
                Assert.That(owner.Controller, Is.EqualTo(marker.Controller));
                Assert.That(owner.Operation, Is.EqualTo(active.Id));
                Assert.That(entities.GetComponent<TransformComponent>(uid).GridUid, Is.EqualTo(grid));
                Assert.That(positions.Add(actor.DefensivePosition), Is.True, "Duplicate spawn tile");
                Assert.That(entities.GetComponent<HTNComponent>(uid).Enabled, Is.True);
                Assert.That(actor.AssaultRoster, Is.SameAs(roster));
                Assert.That(speech.Squad?.Operation, Is.EqualTo(active.Id));
                Assert.That(speech.Callsign, Is.Not.Empty);
                Assert.That(callsigns.Add(speech.Callsign), Is.True, speech.Callsign);
                Assert.That(actor.EquipmentReady, Is.True);
                Assert.That(entities.EntityExists(actor.Backpack), Is.True);
                Assert.That(entities.HasComponent<MilitiaRestrictedGearComponent>(actor.PrimaryWeapon), Is.True);
                Assert.That(entities.HasComponent<MilitiaRestrictedGearComponent>(actor.LaserWeapon), Is.True);
                if (actor.Medic)
                    medics++;
                if (entities.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID != config.DocumentGuard.Id)
                    continue;

                guards++;
                Assert.That(entities.GetComponent<TransformComponent>(active.Document).ParentUid, Is.EqualTo(actor.Backpack));
            }

            Assert.That(medics, Is.EqualTo(prototype.Medics));
            Assert.That(guards, Is.EqualTo(1));
            mission.Send(MilitiaOperationAction.Accept, active.OfferToken);
            mission.Send(MilitiaOperationAction.Accept, mission.State.Offers.Single().View.Token);
            Assert.That(mission.State.Active, Is.SameAs(active));
            Assert.That(entities.Count<MilitiaOperationGridComponent>(), Is.EqualTo(1));
            mission.Send(MilitiaOperationAction.Abort, active.Id);
            mission.AssertFinished("militia-operation-aborted", rewarded: false);
        });

        await CheckCleanup(pair, map, mission);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LostDocumentFailsOperationWithoutPayingOrBlockingNextOffers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        Mission mission = default!;
        await server.WaitAssertion(() =>
        {
            mission = Launch(pair, map, "MilitiaOperationUtilization");
            server.EntMan.DeleteEntity(mission.Active.Document);
        });

        await pair.RunTicksSync(server.ResolveDependency<IGameTiming>().TickRate * 2);
        await server.WaitAssertion(() => mission.AssertFinished("militia-operation-document-lost", rewarded: false));
        await CheckCleanup(pair, map, mission);
        await pair.CleanReturnAsync();
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task BothObjectivesRequiredAndRewardPaidOnce(bool documentFirst)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        Mission mission = default!;

        await server.WaitAssertion(() =>
        {
            mission = Launch(pair, map, "MilitiaOperationUtilization");
            var active = mission.Active;
            void DeliverDocument()
            {
                Assert.That(server.System<ItemSlotsSystem>().TryInsert(mission.Console,
                    MilitiaOperationSystem.DocumentSlot, active.Document, mission.User), Is.True);
            }

            if (documentFirst)
            {
                DeliverDocument();
                Assert.That(active.EvidenceReceived, Is.True);
                Assert.That(mission.State.Active, Is.SameAs(active));
            }

            var mobs = server.System<MobStateSystem>();
            foreach (var uid in active.Crew)
                mobs.ChangeMobState(uid, MobState.Dead);

            if (!documentFirst)
            {
                mission.Send(MilitiaOperationAction.Submit, active.Id);
                Assert.That(mission.State.Active, Is.SameAs(active));
                Assert.That(mission.View().Points, Is.EqualTo(mission.Initial.Points));
                DeliverDocument();
            }
        });

        await pair.RunTicksSync(server.ResolveDependency<IGameTiming>().TickRate * 2);
        await server.WaitAssertion(() =>
        {
            mission.AssertFinished("militia-operation-success", rewarded: true);
            var offers = mission.State.Offers.ToArray();
            mission.Send(MilitiaOperationAction.Submit, mission.Active.Id);
            Assert.That(mission.State.Offers, Is.EqualTo(offers));
            mission.AssertFinished("militia-operation-success", rewarded: true);
        });
        await CheckCleanup(pair, map, mission);
        await pair.CleanReturnAsync();
    }

    private static Mission Launch(TestPair pair, TestMapData map, string id)
    {
        var server = pair.Server;
        var entities = server.EntMan;
        var console = entities.SpawnEntity("MilitiaOperationConsole", map.GridCoords);
        // The isolated test grid has no power network or ID cards.
        entities.RemoveComponent<ApcPowerReceiverComponent>(console);
        entities.RemoveComponent<AccessReaderComponent>(console);
        var user = entities.SpawnEntity("MobHuman", map.GridCoords);
        var ui = server.System<SharedUserInterfaceSystem>();
        ui.OpenUi(console, MilitiaOperationUiKey.Key, user);
        var state = entities.EntityQuery<MilitiaOperationStateComponent>().Single();
        var initial = ReadUi(ui, console);
        Assert.That(initial.Offers, Has.Count.EqualTo(2));
        Assert.That(state.Offers.Select(o => o.Prototype).Distinct().Count(), Is.EqualTo(2));
        Assert.That(initial.Active, Is.Null);
        SendRequest(entities, console, user, MilitiaOperationAction.Accept, Guid.NewGuid());
        Assert.That(state.Active, Is.Null);
        Assert.That(state.Offers.Select(o => o.View), Is.EqualTo(initial.Offers));
        Assert.That(entities.Count<MilitiaOperationGridComponent>(), Is.Zero);

        // Pin only the random offer, then use the real request handler, map loader and equipment generation.
        ProtoId<MilitiaOperationPrototype> prototypeId = id;
        Assert.That(server.ProtoMan.Index(state.Config).Operations, Does.Contain(prototypeId));
        var prototype = server.ProtoMan.Index(prototypeId);
        var offer = state.Offers.FirstOrDefault(o => o.Prototype == prototypeId);
        if (offer == null)
        {
            var view = state.Offers[0].View with { Duration = prototype.Duration };
            offer = new MilitiaPendingOperation(view, prototypeId, prototype.Points, prototype.Reputation);
            state.Offers[0] = offer;
        }

        var other = state.Offers.Single(o => o != offer);
        var now = server.ResolveDependency<IGameTiming>().CurTime;
        SendRequest(entities, console, user, MilitiaOperationAction.Accept, offer.View.Token);
        var active = state.Active ?? throw new AssertionException($"Failed to launch {id} ({prototype.Map}).");
        Assert.That(active.Prototype, Is.EqualTo(prototypeId));
        Assert.That(active.OfferToken, Is.EqualTo(offer.View.Token));
        Assert.That(active.Deadline, Is.EqualTo(now + offer.View.Duration));
        Assert.That(active.Points, Is.EqualTo(offer.Points));
        Assert.That(active.Reputation, Is.EqualTo(offer.Reputation));
        Assert.That(state.Offers.Single(), Is.EqualTo(other));
        var current = ReadUi(ui, console);
        Assert.That(current.Active?.Token, Is.EqualTo(active.Id));
        Assert.That(current.Remaining, Is.EqualTo(active.Crew.Count));
        Assert.That(current.Coordinates, Is.Not.Empty);
        return new Mission(entities, ui, console, user, state, active, initial, other);
    }

    private static void SendRequest(IEntityManager entities, EntityUid console, EntityUid user,
        MilitiaOperationAction action, Guid token)
    {
        var request = new MilitiaOperationRequest(action, token) { Actor = user, UiKey = MilitiaOperationUiKey.Key };
        entities.EventBus.RaiseLocalEvent(console, request);
    }

    private static MilitiaOperationUiState ReadUi(SharedUserInterfaceSystem ui, EntityUid console)
    {
        return ui.TryGetUiState<MilitiaOperationUiState>(console, MilitiaOperationUiKey.Key, out var view)
            ? view
            : throw new AssertionException("Missing militia console state.");
    }

    private static async Task CheckCleanup(TestPair pair, TestMapData map, Mission mission)
    {
        var server = pair.Server;
        await pair.RunTicksSync(server.ResolveDependency<IGameTiming>().TickRate * 3);
        await server.WaitAssertion(() =>
        {
            var entities = server.EntMan;
            Assert.That(mission.State.Cleanup, Is.Empty);
            Assert.That(mission.View().CleanupPending, Is.False);
            Assert.That(entities.EntityExists(mission.Active.Grids.Single()), Is.False);
            Assert.That(entities.EntityExists(mission.Active.Document), Is.False);
            foreach (var uid in mission.Active.Crew)
                Assert.That(entities.EntityExists(uid), Is.False);
            Assert.That(entities.EntityExists(map.Grid.Owner), Is.True);
            entities.DeleteEntity(map.MapUid);
        });
    }

    private sealed record Mission(IEntityManager Entities, SharedUserInterfaceSystem Ui, EntityUid Console,
        EntityUid User, MilitiaOperationStateComponent State, MilitiaActiveOperation Active,
        MilitiaOperationUiState Initial, MilitiaPendingOperation Other)
    {
        public MilitiaOperationUiState View() => ReadUi(Ui, Console);

        public void Send(MilitiaOperationAction action, Guid token) => SendRequest(Entities, Console, User, action, token);

        public void AssertFinished(string status, bool rewarded)
        {
            var view = View();
            Assert.That(State.Busy, Is.False);
            Assert.That(State.Active, Is.Null);
            Assert.That(view.Active, Is.Null);
            Assert.That(view.Status, Is.EqualTo(status));
            // The console shows the whole controller's history, newest first, capped at 30.
            var entry = Loc.GetString("militia-operation-history-entry", ("name", Loc.GetString(Active.Name)),
                ("result", Loc.GetString(status)), ("points", rewarded ? Active.Points : 0));
            var expectedHistory = Initial.History.Prepend(entry).Take(30).ToArray();
            Assert.That(State.History, Is.EqualTo(expectedHistory));
            Assert.That(view.History, Is.EqualTo(expectedHistory));
            Assert.That(view.Points, Is.EqualTo(Initial.Points + (rewarded ? Active.Points : 0)));
            Assert.That(view.Reputation, Is.EqualTo(Initial.Reputation + (rewarded ? Active.Reputation : 0)));
            Assert.That(view.Offers, Has.Count.EqualTo(2));
            Assert.That(view.Offers, Does.Contain(Other.View));
            Assert.That(view.Offers.Any(o => o.Token == Active.OfferToken), Is.False);
            Assert.That(State.Offers.Select(o => o.Prototype).Distinct().Count(), Is.EqualTo(2));
        }
    }
}
