// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using Content.Server.Shuttles.Events;

namespace Content.Server.DeadSpace._Soyuz.RepairOrders;

/// <summary>
/// Prevents an active or terminal-pending repair grid from being piloted or moved through shuttle controls.
/// The lock is derived from station-owned lifecycle state on every attempt and has no separate boolean flag.
/// </summary>
public sealed class RepairOrderShuttleControlSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShuttleControlAttemptEvent>(OnShuttleControlAttempt);
    }

    private void OnShuttleControlAttempt(ref ShuttleControlAttemptEvent args)
    {
        if (HasComp<RepairOrderCleanupComponent>(args.GridUid))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("repair-orders-shuttle-controls-locked");
            return;
        }

        var query = EntityQueryEnumerator<RepairOrderStationComponent>();
        while (query.MoveNext(out _, out var station))
        {
            if (station.Active?.GridUid != args.GridUid &&
                station.Active?.ExpirationAdditionalGrids.Contains(args.GridUid) != true &&
                !station.PendingCleanupGrids.Contains(args.GridUid))
                continue;

            args.Cancelled = true;
            args.Reason = Loc.GetString("repair-orders-shuttle-controls-locked");
            return;
        }
    }
}
