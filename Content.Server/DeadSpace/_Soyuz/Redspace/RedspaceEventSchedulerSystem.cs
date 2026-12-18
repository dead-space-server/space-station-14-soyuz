// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.GameTicking;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Starts redspace events (game rules) that match the current instability level.
/// </summary>
public sealed class RedspaceEventSchedulerSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly RedspaceHistorySystem _history = default!;
    [Dependency] private readonly RedspaceInstabilitySystem _instability = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RedspaceEventSchedulerComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(Entity<RedspaceEventSchedulerComponent> ent, ref ComponentStartup args)
    {
        var now = _timing.CurTime;
        ent.Comp.NextCheck = now + ent.Comp.CheckInterval;
        ent.Comp.NextAllowed = now + ent.Comp.InitialDelay;
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<RedspaceEventSchedulerComponent, RedspaceInstabilityComponent>();

        while (query.MoveNext(out var uid, out var sched, out var instability))
        {
            if (sched.Paused || now < sched.NextCheck)
                continue;

            sched.NextCheck = now + sched.CheckInterval;

            if (now < sched.NextAllowed || !_random.Prob(sched.ChancePerCheck))
                continue;

            var candidates = RedspaceEventSelector.GetCandidates(
                _proto.EnumeratePrototypes<RedspaceEventPrototype>(),
                instability.Level,
                now,
                sched.Cooldowns);

            var picked = RedspaceEventSelector.PickWeighted(candidates, _random.NextFloat());
            if (picked == null)
                continue;

            Start(uid, picked, now, RedspaceMarkerKind.Event);
        }
    }

    /// <summary>
    /// Starts a specific event right now, ignoring level and cooldowns (used by the admin panel).
    /// </summary>
    public bool TryStartEvent(EntityUid scale, ProtoId<RedspaceEventPrototype> id, RedspaceMarkerKind kind = RedspaceMarkerKind.Admin)
    {
        return _proto.TryIndex(id, out var proto) && Start(scale, proto, _timing.CurTime, kind);
    }

    private bool Start(EntityUid scale, RedspaceEventPrototype proto, TimeSpan now, RedspaceMarkerKind kind)
    {
        var rule = _ticker.AddGameRule(proto.GameRule);

        if (proto.Components.Count > 0)
            EntityManager.AddComponents(rule, proto.Components);

        if (!_ticker.StartGameRule(rule))
        {
            Del(rule);
            return false;
        }

        if (TryComp(scale, out RedspaceEventSchedulerComponent? sched))
        {
            sched.Cooldowns[proto] = now + proto.Cooldown;
            sched.NextAllowed = now + sched.GlobalCooldown;
        }

        var markerText = kind == RedspaceMarkerKind.Admin ? "redspace-marker-admin-event" : proto.MarkerText;
        _history.AddMarker(scale, kind, markerText, proto.Name);

        if (proto.InstabilityDelta != 0f && TryComp(scale, out RedspaceInstabilityComponent? instability))
            _instability.AddLevel((scale, instability), proto.InstabilityDelta);

        return true;
    }
}
