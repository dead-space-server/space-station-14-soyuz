// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Shared.Access.Systems;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Content.Shared.Popups;
using Robust.Shared.Localization;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// The redspace core: feeds its interface, performs the emergency discharge and mirrors the state on the sprite.
/// </summary>
public sealed class RedspaceCoreSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly ILocalizationManager _loc = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly AccessReaderSystem _access = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly RedspaceInstabilitySystem _instability = default!;
    [Dependency] private readonly RedspaceHistorySystem _history = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RedspaceCoreComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<RedspaceStateChangedEvent>(OnStateChanged);

        Subs.BuiEvents<RedspaceCoreComponent>(RedspaceCoreUiKey.Key, subs =>
        {
            subs.Event<RedspaceCoreDischargeMessage>(OnDischarge);
        });
    }

    private void OnMapInit(Entity<RedspaceCoreComponent> ent, ref MapInitEvent args)
    {
        var now = _timing.CurTime;
        ent.Comp.NextUpdate = now;
        ent.Comp.NextDischarge = now;

        var lockEntity = Spawn(ent.Comp.LockPrototype, Transform(ent.Owner).Coordinates);
        _transform.SetParent(lockEntity, ent.Owner);
        ent.Comp.Lock = lockEntity;

        var state = _instability.TryGetGlobal(out var scale) ? scale.Comp.State : RedspaceState.Stable;
        _appearance.SetData(ent.Owner, RedspaceCoreVisuals.State, state);
    }

    private void OnStateChanged(ref RedspaceStateChangedEvent args)
    {
        var query = EntityQueryEnumerator<RedspaceCoreComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            _appearance.SetData(uid, RedspaceCoreVisuals.State, args.NewState);
        }
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<RedspaceCoreComponent>();

        while (query.MoveNext(out var uid, out var core))
        {
            if (now < core.NextUpdate)
                continue;

            core.NextUpdate = now + core.UpdateInterval;

            if (_ui.IsUiOpen(uid, RedspaceCoreUiKey.Key))
                PushState((uid, core));
        }
    }

    private void PushState(Entity<RedspaceCoreComponent> core)
    {
        _ui.SetUiState(core.Owner, RedspaceCoreUiKey.Key, BuildState(core));
    }

    private RedspaceCoreUiState BuildState(Entity<RedspaceCoreComponent> core)
    {
        if (!_instability.TryGetGlobal(out var scale))
            return RedspaceCoreUiState.NoScale();

        var now = _timing.CurTime;
        var window = core.Comp.HistoryWindow;
        var roundSeconds = (float) _ticker.RoundDuration().TotalSeconds;

        var ages = new List<float>();
        var levels = new List<float>();
        var markers = new List<RedspaceCoreMarker>();

        foreach (var point in _history.GetPoints(scale.Owner))
        {
            var age = (float) (now - point.Time).TotalSeconds;
            if (age > window.TotalSeconds)
                continue;

            ages.Add(age);
            levels.Add(point.Level);

            for (var i = 0; i < point.Tags.Count; i++)
            {
                var tag = point.Tags[i];
                markers.Add(new RedspaceCoreMarker(
                    point.Time.Ticks * 16 + i,
                    age,
                    roundSeconds - age,
                    point.Level,
                    tag.Kind,
                    tag.Text,
                    tag.Detail));
            }
        }

        ages.Add(0f);
        levels.Add(scale.Comp.Level);

        var skip = Math.Max(0, markers.Count - core.Comp.MaxJournalEntries);
        if (skip > 0)
            markers.RemoveRange(0, skip);

        var trend = RedspaceTrend.Stable;
        var slope = 0f;
        if (TryComp(scale.Owner, out RedspaceForecastComponent? forecast))
        {
            trend = forecast.Trend;
            slope = forecast.SlopePerMinute;
        }

        var remaining = (float) Math.Max(0, (core.Comp.NextDischarge - now).TotalSeconds);

        return new RedspaceCoreUiState(
            true,
            scale.Comp.Level,
            scale.Comp.State,
            scale.Comp.Thresholds,
            trend,
            slope,
            scale.Comp.NetRatePerMinute,
            (float) window.TotalSeconds,
            core.Comp.DischargeAmount,
            remaining,
            (float) core.Comp.DischargeCooldown.TotalSeconds,
            core.Comp.MinLevelToDischarge,
            ages.ToArray(),
            levels.ToArray(),
            markers);
    }

    private void OnDischarge(Entity<RedspaceCoreComponent> ent, RedspaceCoreDischargeMessage msg)
    {
        var actor = msg.Actor;
        var core = ent.Comp;
        var now = _timing.CurTime;

        if (core.Lock is not { } lockEntity || !_access.IsAllowed(actor, lockEntity))
        {
            _popup.PopupEntity(Loc.GetString("redspace-core-no-access"), ent.Owner, actor, PopupType.MediumCaution);
            return;
        }

        if (now < core.NextDischarge)
        {
            _popup.PopupEntity(Loc.GetString("redspace-core-cooldown-popup"), ent.Owner, actor, PopupType.SmallCaution);
            return;
        }

        if (!_instability.TryGetGlobal(out var scale) || scale.Comp.Level < core.MinLevelToDischarge)
        {
            _popup.PopupEntity(Loc.GetString("redspace-core-low-popup"), ent.Owner, actor, PopupType.SmallCaution);
            return;
        }

        core.NextDischarge = now + core.DischargeCooldown;
        _instability.SetLevel(scale, scale.Comp.Level - core.DischargeAmount);

        var name = Name(actor);
        _history.AddMarker(scale.Owner, RedspaceMarkerKind.Core, "redspace-marker-core-discharge", name);
        _popup.PopupEntity(Loc.GetString("redspace-core-discharge-popup"), ent.Owner, actor, PopupType.Medium);

        var message = Loc.GetString("redspace-core-discharge-announcement",
            ("name", name),
            ("amount", (int) core.DischargeAmount),
            ("level", (int) scale.Comp.Level));

        _chat.DispatchGlobalAnnouncement(message, Loc.GetString("redspace-core-announcement-sender"), true, null, null);

        PushState(ent);
    }
}
