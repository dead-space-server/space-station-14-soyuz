// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT

using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Server.DeadSpace._Soyuz.MilitiaOperations;
using Content.Server.Radio.EntitySystems;
using Content.Shared.Radio.Components;
using Content.Shared.Trigger.Components;
using Prometheus;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Soyuz.MilitiaOperations;

public sealed class MilitiaSquadSpeechTest
{
    private static readonly EntProtoId Scout = "MilitiaOperationRaiderScout";
    private static readonly EntProtoId Jammer = "RadioJammer";

    [Test]
    public async Task UrgentWarningFitsFullQueueAndIsSharedAcrossSpeakers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var entities = server.EntMan;
            var speech = server.System<MilitiaSquadSpeechSystem>();
            var first = entities.SpawnEntity(Scout, map.GridCoords);
            var second = entities.SpawnEntity(Scout, map.GridCoords.Offset(Vector2.UnitX));
            var operation = Guid.NewGuid();
            speech.Register(first, operation, 0, entities.GetComponent<MilitiaOperationActorComponent>(first));
            speech.Register(second, operation, 1, entities.GetComponent<MilitiaOperationActorComponent>(second));
            var squad = entities.GetComponent<MilitiaSquadSpeechComponent>(first).Squad!;
            var transform = server.System<SharedTransformSystem>();

            for (var index = 0; index < MilitiaSpeechSquad.Capacity; index++)
            {
                var subject = entities.SpawnEntity(null, map.GridCoords);
                speech.Report(first, MilitiaSpeechKind.BlockedSector, subject);
            }

            var grenade = entities.SpawnEntity(null, map.GridCoords);
            entities.EnsureComponent<ActiveTimerTriggerComponent>(grenade);
            var position = transform.GetMapCoordinates(grenade);
            speech.Report(first, MilitiaSpeechKind.Grenade, grenade, position);
            speech.Report(second, MilitiaSpeechKind.Grenade, grenade, position);

            Assert.That(squad.Queue, Has.Count.EqualTo(MilitiaSpeechSquad.Capacity));
            Assert.That(squad.Queue.Count(line => line.Key.Kind == MilitiaSpeechKind.Grenade), Is.EqualTo(1));
            Assert.That(squad.Queue.Count(line => line.Key.Kind == MilitiaSpeechKind.BlockedSector),
                Is.EqualTo(MilitiaSpeechSquad.Capacity - 1));
            entities.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(2, false, false, true)]
    [TestCase(24, false, false, true)]
    [TestCase(24, true, false, false)]
    [TestCase(24, false, true, false)]
    public async Task CoverReplyRequiresReceiptAndTakingPosition(int distance, bool jammed, bool disabled, bool received)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var entities = server.EntMan;
            var speech = server.System<MilitiaSquadSpeechSystem>();
            var timing = server.ResolveDependency<IGameTiming>();
            var start = map.GridCoords;
            var remote = start.Offset(new Vector2(distance, 0));
            var requester = entities.SpawnEntity(Scout, start);
            var ally = entities.SpawnEntity(Scout, remote);
            var target = entities.SpawnEntity(null, start.Offset(new Vector2(0, 3)));
            var actor = entities.GetComponent<MilitiaOperationActorComponent>(requester);
            var operation = Guid.NewGuid();
            speech.Register(requester, operation, 0, actor);
            speech.Register(ally, operation, 1, entities.GetComponent<MilitiaOperationActorComponent>(ally));
            var requesterSpeech = entities.GetComponent<MilitiaSquadSpeechComponent>(requester);
            var allySpeech = entities.GetComponent<MilitiaSquadSpeechComponent>(ally);
            var squad = requesterSpeech.Squad!;
            var position = server.System<SharedTransformSystem>().GetMapCoordinates(target);
            speech.ObserveContact(requester, target, position, [target]);
            speech.ObserveContact(ally, target, position, [target]);
            squad.Queue.Clear();

            actor.ReloadUntil = timing.CurTime + TimeSpan.FromSeconds(5);
            speech.StartReload(requester);
            Assert.That(requesterSpeech.Reload?.Recipient, Is.EqualTo(ally));
            if (jammed)
                entities.EnsureComponent<ActiveRadioJammerComponent>(entities.SpawnEntity(Jammer, remote));
            if (disabled)
                server.System<HeadsetSystem>().SetEnabled(entities.GetComponent<WearingHeadsetComponent>(ally).Headset, false);

            speech.Update(0f);
            Assert.That(requesterSpeech.Reload!.Delivered, Is.EqualTo(received));
            Assert.That(squad.Queue.Any(line => line.Key.Kind == MilitiaSpeechKind.Covering), Is.False);
            speech.HoldSector(ally, target);
            Assert.That(squad.Queue.Any(line => line.Key.Kind == MilitiaSpeechKind.Covering), Is.EqualTo(received));
            speech.FinishReload(requester, completed: false);
            Assert.That(requesterSpeech.Reload.State, Is.EqualTo(MilitiaSpeechCallState.Cancelled));
            Assert.That(squad.Queue.Any(line => line.Key.Kind == MilitiaSpeechKind.Reloaded), Is.False);
            entities.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    [Test, Explicit("Prints comparative tick timing for a synthetic 18-member squad.")]
    public async Task CompareServerTickCost()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var timing = server.ResolveDependency<IGameTiming>();
        var configuration = server.ResolveDependency<IConfigurationManager>();
        var members = new EntityUid[18];
        var targets = new EntityUid[4];
        var entities = server.EntMan;
        var speech = server.System<MilitiaSquadSpeechSystem>();
        await server.WaitPost(() =>
        {
            var operation = Guid.NewGuid();
            for (var index = 0; index < members.Length; index++)
            {
                var member = entities.SpawnEntity(Scout, map.GridCoords.Offset(new Vector2(index % 6, index / 6)));
                members[index] = member;
                speech.Register(member, operation, index, entities.GetComponent<MilitiaOperationActorComponent>(member));
            }
            for (var index = 0; index < targets.Length; index++)
                targets[index] = entities.SpawnEntity(null, map.GridCoords);
        });

        var enabledBefore = configuration.GetCVar(MilitiaSpeechCVars.Enabled);
        try
        {
            await Sample(enabled: false);
            await Sample(enabled: true);
            var disabled = await Sample(enabled: false);
            var enabled = await Sample(enabled: true);
            TestContext.Out.WriteLine($"EntitySystems, 18 actors, speech off/on: {disabled:F1}/{enabled:F1} µs/tick.");
        }
        finally
        {
            await server.WaitPost(() =>
            {
                configuration.SetCVar(MilitiaSpeechCVars.Enabled, enabledBefore);
                entities.DeleteEntity(map.MapUid);
            });
        }
        await pair.CleanReturnAsync();

        async Task<double> Sample(bool enabled)
        {
            await server.WaitPost(() => configuration.SetCVar(MilitiaSpeechCVars.Enabled, enabled));
            var before = await ReadTickMetric();
            foreach (var target in targets)
            {
                await server.WaitPost(() =>
                {
                    foreach (var member in members)
                    {
                        entities.GetComponent<MilitiaOperationActorComponent>(member).FireBlockedUntil =
                            timing.CurTime + TimeSpan.FromSeconds(4);
                        speech.Report(member, MilitiaSpeechKind.BlockedSector, target);
                    }
                });
                await pair.RunTicksSync(timing.TickRate);
            }
            var after = await ReadTickMetric();
            return (after.Sum - before.Sum) * 1_000_000 / (after.Count - before.Count);
        }

        static async Task<(double Sum, double Count)> ReadTickMetric()
        {
            await using var output = new MemoryStream();
            await Metrics.DefaultRegistry.CollectAndExportAsTextAsync(output);
            output.Position = 0;
            using var reader = new StreamReader(output);
            var sum = double.NaN;
            var count = double.NaN;
            while (await reader.ReadLineAsync() is { } line)
            {
                if (line.StartsWith("robust_server_update_usage_sum{area=\"EntitySystems\"} ", StringComparison.Ordinal))
                    sum = double.Parse(line[(line.LastIndexOf(' ') + 1)..], CultureInfo.InvariantCulture);
                if (line.StartsWith("robust_server_update_usage_count{area=\"EntitySystems\"} ", StringComparison.Ordinal))
                    count = double.Parse(line[(line.LastIndexOf(' ') + 1)..], CultureInfo.InvariantCulture);
            }
            Assert.That(sum, Is.Not.NaN);
            Assert.That(count, Is.Not.NaN);
            return (sum, count);
        }
    }
}
