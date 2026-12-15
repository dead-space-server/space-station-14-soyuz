// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT

using System.Linq;
using Content.Server.DeadSpace._Soyuz.MilitiaOperations;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DeadSpace._Soyuz.MilitiaOperations;
using Content.Shared.DeadSpace.Body.Limbs;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Soyuz.MilitiaOperations;

public sealed class MilitiaOperationCleanupTest
{
    private static readonly EntProtoId DeathLootCase = "MilitiaOperationLootCase";

    [Test]
    [NonParallelizable]
    public async Task RaidersIgnoreLimbDamageButStillTakeOrdinaryDamage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(CCVars.LimbEnabled, true);
            Assert.That(LimbTuning.Enabled, Is.True);
            var entities = server.EntMan;
            var damage = server.System<DamageableSystem>();
            var hit = new DamageSpecifier();
            hit.DamageDict["Slash"] = FixedPoint2.New(10);
            var human = entities.SpawnEntity("MobHuman", map.GridCoords);
            var limbs = entities.GetComponent<LimbBodyComponent>(human);
            limbs.LedgerZone = LimbZone.LegLeft;
            damage.ChangeDamage(human, hit, ignoreResistances: true);
            Assert.That(limbs.Zones[(int) LimbZone.LegLeft].HitSlash, Is.Positive);
            entities.DeleteEntity(human);

            foreach (var role in new[] { "Scout", "Assault", "Guard", "Saboteur", "Custodian", "Medic" })
            {
                var raider = entities.SpawnEntity("MilitiaOperationRaider" + role, map.GridCoords);
                Assert.That(entities.HasComponent<LimbImmuneComponent>(raider), Is.True, role);
                var health = entities.GetComponent<DamageableComponent>(raider);
                var before = health.TotalDamage;
                damage.ChangeDamage(raider, hit, ignoreResistances: true);
                Assert.That(health.TotalDamage > before, Is.True, role);
                Assert.That(entities.HasComponent<LimbBodyComponent>(raider), Is.False, role);
                Assert.That(entities.HasComponent<LimbTargetComponent>(raider), Is.False, role);
                Assert.That(entities.HasComponent<LimbActiveComponent>(raider), Is.False, role);
                entities.DeleteEntity(raider);
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task UnopenedConsoleLeavesNoEntitiesAfterMaintenance()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var timing = server.ResolveDependency<IGameTiming>();
        await pair.RunTicksSync(3);

        static int Count(IEntityManager entities) => entities.EntityCount - entities.Count<AudioComponent>();
        var serverCount = Count(server.EntMan);
        var clientCount = Count(pair.Client.EntMan);
        EntityUid console = default;
        await server.WaitPost(() => console = server.EntMan.SpawnEntity("MilitiaOperationConsole", map.GridCoords));

        // Cross the one-second maintenance interval regardless of where in the tick cycle we spawned.
        await pair.RunTicksSync(timing.TickRate * 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.EntityExists(console), Is.True);
            Assert.That(server.EntMan.Count<MilitiaOperationStateComponent>(), Is.Zero);
            server.EntMan.DeleteEntity(console);
        });
        await pair.RunTicksSync(3);

        Assert.That(Count(server.EntMan), Is.EqualTo(serverCount));
        Assert.That(Count(pair.Client.EntMan), Is.EqualTo(clientCount));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PredeterminedCaseOnlyDropsOnFirstDeath()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var controller = entities.SpawnEntity(null, MapCoordinates.Nullspace);
            var operation = Guid.NewGuid();
            entities.AddComponent<MilitiaOperationStateComponent>(controller).Active = new MilitiaActiveOperation
            {
                Id = operation,
                Prototype = "MilitiaOperationDesant",
                Name = "militia-operation-ready",
                Description = "militia-operation-ready",
                Points = 0,
                Reputation = 0,
                Cooldown = TimeSpan.Zero,
                Document = EntityUid.Invalid,
                Deadline = server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromMinutes(10),
                Seed = 0,
            };
            var mobStates = server.System<MobStateSystem>();
            var unassigned = entities.SpawnEntity("MilitiaOperationRaiderScout", map.GridCoords);
            var assigned = entities.SpawnEntity("MilitiaOperationRaiderScout", map.GridCoords);
            foreach (var actor in new[] { unassigned, assigned })
            {
                var owner = entities.AddComponent<MilitiaOperationEnemyComponent>(actor);
                owner.Controller = controller;
                owner.Operation = operation;
            }
            entities.GetComponent<MilitiaOperationActorComponent>(assigned).PendingDeathLootCase = DeathLootCase;

            var original = CountCases();
            mobStates.ChangeMobState(unassigned, MobState.Dead);
            Assert.That(CountCases(), Is.EqualTo(original));
            mobStates.ChangeMobState(assigned, MobState.Dead);
            Assert.That(CountCases(), Is.EqualTo(original + 1));
            Assert.That(entities.GetComponent<MilitiaOperationActorComponent>(assigned).PendingDeathLootCase, Is.Null);

            mobStates.ChangeMobState(assigned, MobState.Alive);
            mobStates.ChangeMobState(assigned, MobState.Dead);
            Assert.That(CountCases(), Is.EqualTo(original + 1));

            entities.DeleteEntity(map.MapUid);
            entities.DeleteEntity(controller);

            int CountCases() => entities.EntityQuery<MetaDataComponent>().Count(meta => meta.EntityPrototype?.ID == DeathLootCase.Id);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ManuallyDeletingRaiderKeepsRemovedGear()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entities = server.EntMan;
            var inventory = server.System<InventorySystem>();
            var raider = entities.SpawnEntity("MilitiaOperationRaiderScout", map.GridCoords);
            var actor = entities.GetComponent<MilitiaOperationActorComponent>(raider);
            var weapon = actor.PrimaryWeapon;
            var backpack = actor.Backpack;
            Assert.That(inventory.TryGetSlotEntity(raider, "head", out var helmetSlot), Is.True);
            var helmet = helmetSlot ?? throw new InvalidOperationException("Raider has no helmet.");
            Assert.That(inventory.TryUnequip(raider, "head", silent: true, force: true), Is.True);

            entities.DeleteEntity(raider);

            Assert.That(entities.EntityExists(raider), Is.False);
            Assert.That(entities.EntityExists(helmet), Is.True);
            Assert.That(entities.GetComponent<TransformComponent>(helmet).ParentUid, Is.EqualTo(map.Grid.Owner));
            Assert.That(entities.EntityExists(weapon), Is.False);
            Assert.That(entities.EntityExists(backpack), Is.False);

            entities.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TimeoutKeepsCrewAndGearUntilGridCleanup()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var exit = await pair.CreateTestMap();
        var entities = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var operationId = Guid.NewGuid();
        EntityUid controller = default;
        EntityUid player = default;
        EntityUid living = default;
        EntityUid dead = default;
        EntityUid wanderer = default;
        EntityUid gear = default;

        await server.WaitPost(() =>
        {
            player = entities.SpawnEntity("MobHuman", map.GridCoords);
            var minds = server.System<SharedMindSystem>();
            var mind = minds.CreateMind(null);
            minds.TransferTo(mind, player, mind: mind.Comp);

            living = entities.SpawnEntity("MobHuman", map.GridCoords);
            dead = entities.SpawnEntity("MobHuman", map.GridCoords);
            wanderer = entities.SpawnEntity("MobHuman", exit.GridCoords);
            server.System<MobStateSystem>().ChangeMobState(dead, MobState.Dead);
            gear = entities.SpawnEntity("ClothingHeadHatHardhatYellow", map.GridCoords);
            Assert.That(server.System<InventorySystem>().TryEquip(dead, gear, "head", silent: true, force: true), Is.True);

            controller = entities.SpawnEntity(null, MapCoordinates.Nullspace);
            var state = entities.AddComponent<MilitiaOperationStateComponent>(controller);
            state.Config = "MilitiaOperations";
            var active = new MilitiaActiveOperation
            {
                Id = operationId,
                Prototype = "MilitiaOperationDesant",
                Name = "militia-operation-ready",
                Description = "militia-operation-ready",
                Points = 0,
                Reputation = 0,
                Cooldown = TimeSpan.Zero,
                Document = EntityUid.Invalid,
                Deadline = timing.CurTime,
                Seed = 0,
            };
            active.Grids.Add(map.Grid);
            state.Active = active;
            var grid = entities.AddComponent<MilitiaOperationGridComponent>(map.Grid);
            grid.Controller = controller;
            grid.Operation = operationId;

            foreach (var uid in new[] { living, dead, wanderer })
            {
                var enemy = entities.AddComponent<MilitiaOperationEnemyComponent>(uid);
                enemy.Controller = controller;
                enemy.Operation = operationId;
                active.Crew.Add(uid);
            }
        });

        await pair.RunTicksSync(timing.TickRate * 2);
        await server.WaitAssertion(() =>
        {
            var state = entities.GetComponent<MilitiaOperationStateComponent>(controller);
            Assert.That(state.Status, Is.EqualTo("militia-operation-expired"));
            foreach (var uid in new[] { map.Grid.Owner, living, dead, gear, wanderer })
                Assert.That(entities.EntityExists(uid), Is.True);

            Assert.That(entities.GetComponent<TransformComponent>(gear).ParentUid, Is.EqualTo(dead));
            server.System<SharedTransformSystem>().SetCoordinates(player, exit.GridCoords);
        });

        await pair.RunTicksSync(timing.TickRate * 2);
        await server.WaitAssertion(() =>
        {
            foreach (var uid in new[] { map.Grid.Owner, living, dead, gear, wanderer })
                Assert.That(entities.EntityExists(uid), Is.False);

            Assert.That(entities.EntityExists(player), Is.True);
            entities.DeleteEntity(controller);
            entities.DeleteEntity(map.MapUid);
            entities.DeleteEntity(exit.MapUid);
        });
        await pair.CleanReturnAsync();
    }
}
