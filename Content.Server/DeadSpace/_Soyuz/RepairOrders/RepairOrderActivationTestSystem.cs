// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

#nullable enable
using Robust.Shared.GameObjects;
using Robust.Shared.Reflection;

namespace Content.Server.DeadSpace._Soyuz.RepairOrders;

public sealed class RepairOrderActivationTestSystem : EntitySystem
{
    public Action<RepairOrderActivatedEvent>? OnActivated;

    public override void Initialize()
    {
        SubscribeLocalEvent<RepairOrderStationComponent, RepairOrderActivatedEvent>(OnActivation);
    }

    private void OnActivation(
        Entity<RepairOrderStationComponent> station,
        ref RepairOrderActivatedEvent args)
    {
        OnActivated?.Invoke(args);
    }
}
