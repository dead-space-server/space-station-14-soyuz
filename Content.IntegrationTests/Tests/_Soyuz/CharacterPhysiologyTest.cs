// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT

using System.Linq;
using System.Threading;
using Content.Server.Database;
using Content.Server.DeadSpace._Soyuz.Physiology;
using Content.Server.Traits;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DeadSpace._Soyuz.Physiology;
using Content.Shared.Drunk;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Content.Shared.Traits;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Nutrition.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Traits.Assorted;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Soyuz;

public sealed class CharacterPhysiologyTest
{
    private static readonly ProtoId<TraitPrototype> Tall = "ScaleGiant";
    private static readonly ProtoId<TraitPrototype> Smoking = "NicotineAddiction";
    private static readonly ProtoId<JobPrototype> Job = "Passenger";

    [Test]
    public async Task ProfileIdentitySurvivesEditsAndReload()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var user = new NetUserId(Guid.NewGuid());
        var first = new HumanoidCharacterProfile();
        await db.InitPrefsAsync(user, first, CancellationToken.None);
        var id = first.SoyuzProfileId;
        Assert.That(id, Is.Positive);
        Assert.That(first.WithAge(40).SoyuzProfileId, Is.EqualTo(id));

        var edited = new HumanoidCharacterProfile { Age = 52, Name = "Alex Test" };
        await db.SaveCharacterSlotAsync(user, edited, 0);
        Assert.That(edited.SoyuzProfileId, Is.EqualTo(id));
        await db.SaveCharacterSlotAsync(user, new HumanoidCharacterProfile(), 1);
        var prefs = await db.GetPlayerPreferencesAsync(user, CancellationToken.None);
        Assert.That(((HumanoidCharacterProfile) prefs!.Characters[0]).SoyuzProfileId, Is.EqualTo(id));
        Assert.That(((HumanoidCharacterProfile) prefs.Characters[1]).SoyuzProfileId, Is.Not.EqualTo(id));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AgeTraitsSpeciesAndLimits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var prototypes = pair.Server.ResolveDependency<IPrototypeManager>();
        await pair.Server.WaitAssertion(() =>
        {
            SpeciesPrototype Species(string id) => prototypes.Index<SpeciesPrototype>(id);
            PhysiologyModifiers Roll(string id, int age = 45, Sex sex = Sex.Unsexed, float height = 1f,
                bool smoking = false, int profile = 1) =>
                PhysiologyRules.Calculate(Guid.Empty, profile, Species(id), age, sex, height, smoking);

            var human = Species("Human");
            var ages = new[] { 20, 29, 30, 39, 40, 49, 50, 59, 60, 140 };
            Assert.That(ages.Select(age => PhysiologyRules.AgeStage(human, age)),
                Is.EqualTo(new[] { -2, -2, -1, -1, 0, 0, 1, 1, 2, 2 }));

            var normal = Roll("Human");
            Assert.That(Roll("Human", profile: 2), Is.Not.EqualTo(normal));
            Assert.That(Roll("Human", 20).Hunger - normal.Hunger, Is.EqualTo(0.06f).Within(0.0001f));
            Assert.That(Roll("Human", 60).Drunkenness - normal.Drunkenness, Is.EqualTo(0.12f).Within(0.0001f));
            Assert.That(Roll("Human", smoking: true).Hunger, Is.LessThan(normal.Hunger));
            Assert.That(Roll("Human", smoking: true).Thirst, Is.GreaterThan(normal.Thirst));
            Assert.That(Roll("Human", height: 0.9f).Stomach, Is.LessThan(normal.Stomach));
            Assert.That(Roll("Human", height: 1.15f).Stomach, Is.GreaterThan(normal.Stomach));
            foreach (var id in new[] { "Vox", "Arachnid", "Diona", "SlimePerson" })
                Assert.That(Roll(id, sex: Sex.Male), Is.EqualTo(Roll(id, sex: Sex.Female)));
            foreach (var id in new[] { "Diona", "SlimePerson" })
                Assert.That(Roll(id, 20), Is.EqualTo(Roll(id, 70)));
            Assert.That(Roll("IPC"), Is.EqualTo(new PhysiologyModifiers(1, 1, 1, 1)));
            Assert.That(Roll("Xenomorph").Drunkenness, Is.EqualTo(1f));
            Assert.That(Roll("Dwarf").Drunkenness - 1f, Is.EqualTo((normal.Drunkenness - 1f) / 2f).Within(0.0001f));

            foreach (var species in prototypes.EnumeratePrototypes<SpeciesPrototype>().Where(s => s.RoundStart))
            {
                foreach (var stats in new[] { Roll(species.ID, 20, Sex.Male, 1.15f, true), Roll(species.ID, 140, Sex.Female, 0.9f) })
                {
                    Assert.That(stats.Stomach, Is.InRange(0.75f, 1.25f));
                    Assert.That(stats.Hunger, Is.InRange(0.8f, 1.2f));
                    Assert.That(stats.Thirst, Is.InRange(0.8f, 1.2f));
                    Assert.That(stats.Drunkenness, Is.InRange(0.6f, 1.4f));
                }
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SpawnAppliesOnceAndSurvivesSatiationChanges()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        var timing = server.ResolveDependency<IGameTiming>();
        await server.WaitAssertion(() =>
        {
            var mob = em.SpawnAtPosition("MobHuman", map.GridCoords);
            var baseline = em.SpawnAtPosition("MobHuman", map.GridCoords);
            var system = server.System<SoyuzPhysiologySystem>();
            var needs = server.System<SatiationSystem>();
            var organ = server.System<SharedBodySystem>().GetBodyOrganEntityComps<StomachComponent>(mob).Single();
            Assert.That(server.System<SharedSolutionContainerSystem>().TryGetSolution(organ.Owner,
                StomachSystem.DefaultSolutionName, out _, out var solution), Is.True);
            var capacity = solution!.MaxVolume;
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var profile = new HumanoidCharacterProfile { SoyuzProfileId = 42 }
                .WithTraitPreference(Tall, prototypes)
                .WithTraitPreference(Smoking, prototypes);
            server.System<TraitSystem>().ApplyTraits(mob, Job, profile);
            var spawn = new PlayerSpawnCompleteEvent(mob, session, Job.Id, false, false, 1, EntityUid.Invalid, profile);
            system.OnSpawn(spawn);
            system.OnSpawn(spawn);
            var mods = em.GetComponent<SoyuzPhysiologyComponent>(mob).Modifiers;
            var humanoid = em.GetComponent<HumanoidAppearanceComponent>(mob);
            var expected = PhysiologyRules.Calculate(session.UserId.UserId, 42,
                prototypes.Index(humanoid.Species), humanoid.Age, humanoid.Sex, 1.15f, true);
            Assert.That(mods, Is.EqualTo(expected));
            Assert.That(solution.MaxVolume, Is.EqualTo(capacity * mods.Stomach));

            double TimeToDrain(EntityUid target, ProtoId<SatiationTypePrototype> type, int value)
            {
                Entity<SatiationComponent> ent = (target, em.GetComponent<SatiationComponent>(target));
                needs.SetValue(ent, type, (float) value);
                return (needs.GetTimeToBound(ent, type, null, value - 5)!.Value - timing.CurTime).TotalSeconds;
            }

            foreach (var (type, factor, level) in new[] { (SatiationSystem.Hunger, mods.Hunger, 120), (SatiationSystem.Thirst, mods.Thirst, 400) })
            {
                Assert.That(TimeToDrain(baseline, type, level) / TimeToDrain(mob, type, level), Is.EqualTo(factor).Within(0.0001));
                Assert.That(TimeToDrain(baseline, type, level / 2) / TimeToDrain(mob, type, level / 2), Is.EqualTo(factor).Within(0.0001));
            }

            em.EnsureComponent<LightweightDrunkComponent>(mob);
            var drunk = new SharedDrunkSystem.DrunkEvent(TimeSpan.FromSeconds(10));
            em.EventBus.RaiseLocalEvent(mob, ref drunk);
            Assert.That(drunk.Duration.TotalSeconds, Is.EqualTo(40 * mods.Drunkenness).Within(0.001));
        });
        await pair.CleanReturnAsync();
    }
}
