// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using Content.Server.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;
using Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;
using Content.Shared.Interaction;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Spawners;
using Content.Shared.Explosion.Components;
using Content.Shared.Trigger.Components.Effects;
using Content.Shared.Trigger.Components.Triggers;
using Content.Shared.Projectiles;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Content.Shared.Stacks;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Soyuz.TEMP_FOR_EVENT.Elfiry;

[TestFixture]
public sealed class Salvage2708Test
{
    [Test]
    public async Task SalvageAndGunnery()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var salvage = server.System<FleetSalvageSystem>();
            EntityUid Spawn(string id) => em.SpawnAtPosition(id, map.GridCoords);
            var user = Spawn("MobHuman");
            var physics = server.System<SharedPhysicsSystem>();
            var mobMask = em.GetComponent<PhysicsComponent>(user).CollisionMask;
            void Click(EntityUid target) => em.EventBus.RaiseLocalEvent(target, new InteractHandEvent(user, target));
            var guns = server.System<SharedGunSystem>();
            var power = server.System<SharedBatterySystem>();
            foreach (var (gunType, rocket, range) in new[]
                     {
                         ("Breach", "", 200),
                         ("Pulse", "", 60),
                         ("Rocket", "HE", 90),
                         ("Rocket", "AP", 90),
                         ("Rocket", "Flare", 90),
                     })
            {
                var gun = Spawn($"SoyuzFleet{gunType}Gun");
                var body = em.GetComponent<PhysicsComponent>(gun);
                var bounds = physics.GetWorldAABB(gun);
                Assert.That(body.CanCollide && body.Hard, Is.True, gunType);
                Assert.That(body.CollisionLayer & mobMask, Is.Not.Zero, gunType);
                Assert.That(bounds.Width, Is.GreaterThan(1.5f), gunType);
                Assert.That(bounds.Height, Is.GreaterThan(1.7f), gunType);
                if (gunType == "Rocket")
                {
                    Assert.That(em.HasComponent<RechargeBasicEntityAmmoComponent>(gun), Is.False);
                    Assert.That(guns.GetAmmoCount(gun), Is.Zero);
                    void Load(string id)
                    {
                        var ev = new InteractUsingEvent(user, Spawn(id), gun, map.GridCoords);
                        em.EventBus.RaiseLocalEvent(gun, ev);
                    }

                    Load("CartridgeRocket");
                    Assert.That(guns.GetAmmoCount(gun), Is.Zero);
                    for (var i = 1; i <= 4; i++)
                    {
                        Load(i == 4 ? $"SoyuzFleetRocket{rocket}" : "SoyuzFleetRocketHE");
                        Assert.That(guns.GetAmmoCount(gun), Is.EqualTo(i));
                    }
                    Load("SoyuzFleetRocketHE");
                    Assert.That(guns.GetAmmoCount(gun), Is.EqualTo(4));
                }
                else
                {
                    Assert.That(power.GetCharge(gun), Is.EqualTo(gunType == "Breach" ? 100000000f : 5000000f));
                    Assert.That(guns.GetAmmoCount(gun), Is.EqualTo(gunType == "Breach" ? 1 : 10));
                }

                var count = guns.GetAmmoCount(gun);
                var before = em.Count<ProjectileComponent>();
                Click(gun);
                Assert.That(em.Count<ProjectileComponent>(), Is.EqualTo(before + 1), gunType);
                Click(gun);
                Assert.That(guns.GetAmmoCount(gun), Is.EqualTo(count - 1), gunType);
                if (gunType != "Rocket")
                    Assert.That(power.GetCharge(gun), Is.EqualTo(gunType == "Breach" ? 98000000f : 4500000f));
                var query = em.EntityQueryEnumerator<ProjectileComponent>();
                EntityUid projectile;
                ProjectileComponent shot;
                do
                {
                    Assert.That(query.MoveNext(out projectile, out var candidate), Is.True, gunType);
                    shot = candidate!;
                } while (shot.Shooter != gun);
                var speed = em.GetComponent<PhysicsComponent>(projectile).LinearVelocity.Length();
                Assert.That(speed * em.GetComponent<TimedDespawnComponent>(projectile).Lifetime,
                    Is.EqualTo(range).Within(0.01f), gunType);
                if (gunType == "Rocket")
                {
                    Assert.That(em.HasComponent<ExplosiveComponent>(projectile), Is.EqualTo(rocket == "HE"));
                    Assert.That(em.HasComponent<TriggerOnCollideComponent>(projectile), Is.EqualTo(rocket != "AP"));
                    Assert.That(em.HasComponent<ExplodeOnTriggerComponent>(projectile), Is.EqualTo(rocket == "HE"));
                    Assert.That(em.HasComponent<SpawnOnTriggerComponent>(projectile), Is.EqualTo(rocket == "Flare"));
                    Assert.That(shot.PenetrationThreshold > 0, Is.EqualTo(rocket == "AP"));
                    em.DeleteEntity(projectile);
                    em.DeleteEntity(gun);
                    continue;
                }
                var target = Spawn("SoyuzFleetDrive");
                var hit = new ProjectileHitEvent(shot.Damage, target, shot.Shooter);
                em.EventBus.RaiseLocalEvent(projectile, ref hit);
                switch (gunType)
                {
                    case "Breach":
                        Assert.That(speed, Is.EqualTo(60f).Within(0.1f));
                        var first = hit.Damage.GetTotal();
                        em.EventBus.RaiseLocalEvent(projectile, ref hit);
                        Assert.That(hit.Damage.GetTotal(), Is.EqualTo(first * 4));
                        break;
                    case "Pulse":
                        Assert.That(em.GetComponent<FleetHullComponent>(target).Isolated, Is.True);
                        break;
                }
                em.DeleteEntity(target);
                em.DeleteEntity(projectile);
                em.DeleteEntity(gun);
            }

            foreach (var (id, cost) in new[] { ("SoyuzFleetBreachGun", 2000000f), ("SoyuzFleetPulseGun", 500000f) })
            {
                var empty = Spawn(id);
                power.SetCharge(empty, cost - 1);
                var before = em.Count<ProjectileComponent>();
                Click(empty);
                Assert.That(em.Count<ProjectileComponent>(), Is.EqualTo(before));
                Assert.That(power.GetCharge(empty), Is.EqualTo(cost - 1));
                em.DeleteEntity(empty);
            }

            var wall = Spawn("SoyuzFleetPanel");
            var plate = em.GetComponent<FleetHullComponent>(wall);
            void Trace(int x, int y)
            {
                var point = new Vector2i(x, y);
                for (var i = 0; i < 3; i++)
                    salvage.Cut((wall, plate), point, point, user);
            }
            for (var i = 6; i <= 24; i += 2)
            {
                Trace(6, i);
                Trace(24, i);
                Trace(i, 6);
            }
            Assert.That(plate.Released, Is.False);
            for (var i = 6; i <= 24; i += 2)
                Trace(i, 24);
            Assert.That(plate.Released, Is.True);

            var sheets = em.EntityQueryEnumerator<StackComponent>();
            var recovered = 0;
            while (sheets.MoveNext(out var sheet, out var stack))
            {
                if (em.GetComponent<TransformComponent>(sheet).GridUid == map.Grid.Owner &&
                    stack.StackTypeId == "SheetTungsten")
                    recovered += stack.Count;
            }
            Assert.That(recovered, Is.EqualTo(1));

            var pad = Spawn("SoyuzFleetPad");
            foreach (var prepared in new[] { true, false })
            {
                var drive = Spawn("SoyuzFleetDrive");
                var hull = em.GetComponent<FleetHullComponent>(drive);
                if (prepared)
                {
                    foreach (var tool in new[] { "Screwdriver", "Wrench", "SoyuzFleetJack" })
                        em.EventBus.RaiseLocalEvent(drive, new InteractUsingEvent(user, Spawn(tool), drive, map.GridCoords));
                    Assert.That(hull.Braced && hull.Drained && hull.Isolated, Is.True);
                }

                for (var mount = 0; mount < 4; mount++)
                {
                    Assert.That(hull.Released, Is.False);
                    var point = FleetHullComponent.Mount(mount);
                    for (var i = 0; i < 4; i++)
                        salvage.Cut((drive, hull), point, point, user);
                }
                Assert.That(hull.Released, Is.True);
                Assert.That(hull.Integrity, Is.EqualTo(prepared ? 100 : 40));
                var before = em.Count<StackComponent>();
                Click(pad);
                Click(pad);
                Assert.That(em.Count<StackComponent>(), Is.EqualTo(before + 1));
            }
        });
        await pair.CleanReturnAsync();
    }
}
