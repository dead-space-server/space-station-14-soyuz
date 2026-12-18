// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.CartridgeLoader;
using Content.Shared.Access.Systems;
using Content.Shared.CartridgeLoader;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Feeds the redspace monitor PDA program: full state when the UI opens, deltas afterwards.
/// </summary>
public sealed class RedspaceMonitorSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly CartridgeLoaderSystem _cartridgeLoader = default!;
    [Dependency] private readonly AccessReaderSystem _access = default!;
    [Dependency] private readonly RedspaceInstabilitySystem _instability = default!;
    [Dependency] private readonly RedspaceHistorySystem _history = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RedspaceMonitorCartridgeComponent, CartridgeUiReadyEvent>(OnUiReady);
        SubscribeLocalEvent<RedspaceMarkerAddedEvent>(OnMarkerAdded);
    }

    private void OnUiReady(Entity<RedspaceMonitorCartridgeComponent> ent, ref CartridgeUiReadyEvent args)
    {
        ent.Comp.Loader = args.Loader;
        Push(ent, true);
    }

    private void OnMarkerAdded(ref RedspaceMarkerAddedEvent args)
    {
        var query = EntityQueryEnumerator<RedspaceMonitorCartridgeComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (IsStillActive(uid, comp))
                Push((uid, comp), false);
        }
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<RedspaceMonitorCartridgeComponent>();

        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Loader == null || now < comp.NextPush)
                continue;

            if (!IsStillActive(uid, comp))
                continue;

            Push((uid, comp), false);
        }
    }

    private bool IsStillActive(EntityUid uid, RedspaceMonitorCartridgeComponent comp)
    {
        if (comp.Loader is not { } loader)
            return false;

        if (!TryComp(loader, out CartridgeLoaderComponent? loaderComp) || loaderComp.ActiveProgram != uid)
        {
            comp.Loader = null;
            return false;
        }

        return true;
    }

    private void Push(Entity<RedspaceMonitorCartridgeComponent> ent, bool full)
    {
        if (ent.Comp.Loader is not { } loader)
            return;

        var comp = ent.Comp;
        var now = _timing.CurTime;
        var window = comp.ChartWindow;
        comp.NextPush = now + comp.PushInterval;

        RedspaceMonitorUiState state;

        if (!HasAccess(ent.Owner, loader))
        {
            comp.LastWasData = false;
            state = RedspaceMonitorUiState.Denied(now, window);
        }
        else if (!_instability.TryGetGlobal(out var scale))
        {
            comp.LastWasData = false;
            state = RedspaceMonitorUiState.NoSignal(now, window);
        }
        else
        {
            var isFull = full || !comp.LastWasData;
            var since = isFull ? now - window : comp.LastSentTime;
            var points = _history.GetPointsSince(scale.Owner, since);

            comp.LastSentTime = points.Count > 0 ? points[^1].Time : since;
            comp.LastWasData = true;

            var trend = RedspaceTrend.Stable;
            var slope = 0f;
            if (TryComp(scale.Owner, out RedspaceForecastComponent? forecast))
            {
                trend = forecast.Trend;
                slope = forecast.SlopePerMinute;
            }

            state = new RedspaceMonitorUiState(
                true,
                true,
                isFull,
                now,
                window,
                scale.Comp.Level,
                scale.Comp.State,
                scale.Comp.Thresholds,
                trend,
                slope,
                scale.Comp.NetRatePerMinute,
                points);
        }

        _cartridgeLoader.UpdateCartridgeUiState(loader, state);
    }

    private bool HasAccess(EntityUid cartridge, EntityUid loader)
    {
        if (!TryComp(cartridge, out RedspaceMonitorAccessComponent? access) || !access.Enabled)
            return true;

        var user = Transform(loader).ParentUid;
        return user.IsValid() && _access.IsAllowed(user, cartridge);
    }
}
