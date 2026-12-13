// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.DeadSpace._Soyuz.RepairOrders;
using Content.Server.DeadSpace._Soyuz.RepairOrders;
using Content.Server.Station.Systems;
using Content.Shared.Access.Components;
using Content.Shared.DeadSpace._Soyuz.RepairOrders;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Soyuz.RepairOrders;

public sealed partial class RepairOrderRegressionTest
{
    [Test]
    public async Task ShopReceiptAndStatusWorkWithConsoleClosed()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (server, client) = pair;
        var map = await pair.CreateTestMap();
        var session = server.PlayerMan.GetSessionById(client.Session!.UserId);
        var requestId = Guid.NewGuid().ToString("N");
        var unsubmittedId = Guid.NewGuid().ToString("N");
        const int startingPoints = 100;
        var rewardId = new ProtoId<RepairRewardPrototype>("RepairOrderSteelReward");
        var reward = rewardId.Id;
        var balanceAfterPurchase = startingPoints - server.ProtoMan.Index(rewardId).Cost;
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid stationUid = default;

        await server.WaitPost(() =>
        {
            var station = CreateStation(server.EntMan);
            stationUid = station.Owner;
            station.Comp.RepairPoints = startingPoints;
            server.System<StationSystem>().AddGridToStation(station.Owner, map.Grid);
            console = server.EntMan.SpawnEntity("RepairOrdersConsole", map.GridCoords);
            server.EntMan.RemoveComponent<AccessReaderComponent>(console);
            actor = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, actor);
        });

        await pair.ReallyBeIdle(5);
        var shop = client.System<RepairOrderShopSystem>();
        RepairOrderShopDraft draft = default!;
        var clientConsole = pair.ToClientUid(console);
        await client.WaitAssertion(() =>
        {
            draft = shop.GetDraft(clientConsole, pair.ToClientUid(actor));
            draft.Cart.Add(reward, 1);
            draft.PendingRequestId = requestId;
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<SharedUserInterfaceSystem>().IsUiOpen(console, RepairOrderUiKey.Key, actor), Is.False);
            var lines = new List<RepairOrderRewardBuiEntry> { new(reward, 1) };
            for (var i = 0; i < 2; i++)
            {
                // The purchase reached its handler, but there is no window to receive a BUI reply.
                var request = new RepairOrderShopPurchaseMessage(requestId, lines) { Actor = actor, UiKey = RepairOrderUiKey.Key };
                server.EntMan.EventBus.RaiseLocalEvent(console, request);
            }

            var station = server.EntMan.GetComponent<RepairOrderStationComponent>(stationUid);
            Assert.That(station.RepairPoints, Is.EqualTo(balanceAfterPurchase));
            Assert.That(server.EntMan.EntityQuery<MetaDataComponent>().Count(meta =>
                meta.EntityPrototype?.ID == "RepairOrderRewardCrate"), Is.EqualTo(1));
        });

        await pair.ReallyBeIdle(5);
        await client.WaitAssertion(() =>
        {
            Assert.That(draft.PendingRequestId, Is.Null);
            Assert.That(draft.Cart, Is.Empty);
            Assert.That(draft.Result?.Success, Is.True);

            // Simulate a client that did not process the original receipt.
            draft.PendingRequestId = requestId;
            draft.Cart.Add(reward, 1);
            shop.RequestStatus(clientConsole, requestId);
        });

        await pair.ReallyBeIdle(5);
        await client.WaitAssertion(() =>
        {
            Assert.That(draft.PendingRequestId, Is.Null);
            Assert.That(draft.Cart, Is.Empty);
            Assert.That(draft.Result?.Success, Is.True);

            draft.PendingRequestId = unsubmittedId;
            draft.Cart.Add(reward, 1);
            shop.RequestStatus(clientConsole, unsubmittedId);
        });

        await pair.ReallyBeIdle(5);
        await client.WaitAssertion(() =>
        {
            Assert.That(draft.PendingRequestId, Is.Null);
            Assert.That(draft.Cart[reward], Is.EqualTo(1));
            Assert.That(draft.Result?.Success, Is.False);
        });

        await server.WaitAssertion(() =>
        {
            var station = server.EntMan.GetComponent<RepairOrderStationComponent>(stationUid);
            Assert.That(station.RepairPoints, Is.EqualTo(balanceAfterPurchase));
            server.EntMan.DeleteEntity(stationUid);
            server.EntMan.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }
}
