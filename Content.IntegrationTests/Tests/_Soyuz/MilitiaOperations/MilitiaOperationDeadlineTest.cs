// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using System.Linq;
using Content.Server.AlertLevel;
using Content.Server.DeadSpace._Soyuz.MilitiaOperations;
using Content.Server.Station.Systems;
using Content.Shared.DeadSpace._Soyuz.MilitiaOperations;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Soyuz.MilitiaOperations;

public sealed class MilitiaOperationDeadlineTest
{
    [TestCase(20)]
    [TestCase(3)]
    public async Task StationAlertBlocksLaunchAndRecallsActiveOperationOnce(int remainingMinutes)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var ui = server.System<SharedUserInterfaceSystem>();
        EntityUid station = default;
        EntityUid console = default;
        var alerts = server.System<AlertLevelSystem>();

        await server.WaitPost(() =>
        {
            station = entities.SpawnEntity(null, MapCoordinates.Nullspace);
            var alert = entities.AddComponent<AlertLevelComponent>(station);
            ProtoId<AlertLevelPrototype> stationAlerts = AlertLevelSystem.DefaultAlertLevelSet;
            alert.AlertLevelPrototype = stationAlerts.Id;
            alert.AlertLevels = server.ProtoMan.Index(stationAlerts);
            entities.AddComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid);
            alerts.SetLevel(station, "red", playSound: false, announce: false, force: true);
            console = entities.SpawnEntity("MilitiaOperationConsole", map.GridCoords);
        });
        await pair.RunTicksSync(timing.TickRate * 2);

        MilitiaOperationStateComponent state = default!;
        MilitiaActiveOperation active = default!;
        TimeSpan recallDeadline = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(ui.TryGetUiState<MilitiaOperationUiState>(console, MilitiaOperationUiKey.Key, out var initial), Is.True);
            Assert.That(initial!.LaunchBlocked, Is.False);
            state = entities.EntityQuery<MilitiaOperationStateComponent>().Single();
            active = new MilitiaActiveOperation
            {
                Id = Guid.NewGuid(),
                Prototype = "MilitiaOperationDesant",
                Name = "militia-operation-ready",
                Description = "militia-operation-ready",
                Points = 0,
                Reputation = 0,
                Cooldown = TimeSpan.Zero,
                Document = entities.SpawnEntity(null, map.GridCoords),
                Deadline = timing.CurTime + TimeSpan.FromMinutes(remainingMinutes),
                Seed = 0,
                Station = station,
                Console = console,
            };
            active.Grids.Add(map.Grid);
            state.Active = active;
        });
        await pair.RunTicksSync(timing.TickRate * 2);

        await server.WaitAssertion(() =>
        {
            Assert.That(active.DeadlineWarningSent, Is.EqualTo(remainingMinutes < 5));
            recallDeadline = timing.CurTime + TimeSpan.FromMinutes(5);
            if (active.Deadline < recallDeadline)
                recallDeadline = active.Deadline;

            alerts.SetLevel(station, "gamma", playSound: false, announce: false, force: true);
            Assert.That(active.Deadline, Is.EqualTo(recallDeadline));
            Assert.That(active.DeadlineWarningSent, Is.True);
        });
        await pair.RunTicksSync(timing.TickRate * 2);

        await server.WaitAssertion(() =>
        {
            Assert.That(ui.TryGetUiState<MilitiaOperationUiState>(console, MilitiaOperationUiKey.Key, out var recalled), Is.True);
            Assert.That(recalled!.LaunchBlocked, Is.True);
            Assert.That(recalled.Deadline, Is.EqualTo(recallDeadline));

            foreach (var level in new[] { "sierra", "enigma", "delta", "epsilon", "reinheit", "red" })
            {
                alerts.SetLevel(station, level, playSound: false, announce: false, force: true);
                Assert.That(active.Deadline, Is.EqualTo(recallDeadline));
            }
            active.Deadline = timing.CurTime;
        });
        await pair.RunTicksSync(timing.TickRate * 2);

        await server.WaitAssertion(() =>
        {
            Assert.That(state.Active, Is.Null);
            Assert.That(state.Status, Is.EqualTo("militia-operation-alert-expired"));
            Assert.That(ui.TryGetUiState<MilitiaOperationUiState>(console, MilitiaOperationUiKey.Key, out var final), Is.True);
            Assert.That(final!.LaunchBlocked, Is.False);
            entities.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }
}
