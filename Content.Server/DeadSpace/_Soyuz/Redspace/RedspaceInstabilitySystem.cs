// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.GameTicking.Events;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Content.Shared.GameTicking;
using Robust.Server.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Owns the redspace instability scale: drift, state transitions and network sync.
/// Works on every entity with <see cref="RedspaceInstabilityComponent"/>, so several scales are supported.
/// </summary>
public sealed class RedspaceInstabilitySystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly PvsOverrideSystem _pvs = default!;

    public static readonly EntProtoId GlobalPrototype = "SoyuzRedspaceGlobal";

    private EntityUid? _global;

    public override void Initialize()
    {
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundCleanup);
        SubscribeLocalEvent<RedspaceInstabilityComponent, ComponentStartup>(OnStartup);
    }

    private void OnRoundStarting(RoundStartingEvent ev)
    {
        EnsureGlobal();
    }

    private void OnRoundCleanup(RoundRestartCleanupEvent ev)
    {
        _global = null;
    }

    private void OnStartup(Entity<RedspaceInstabilityComponent> ent, ref ComponentStartup args)
    {
        var now = _timing.CurTime;
        var comp = ent.Comp;

        comp.Level = RedspaceMath.Clamp(comp.Level);
        comp.LastTick = now;
        comp.NextTick = now + comp.TickInterval;
        comp.NextSync = now + comp.SyncInterval;
        comp.LastSyncedLevel = comp.Level;

        if (_proto.TryIndex(comp.Thresholds, out var thresholds))
            comp.State = thresholds.GetState(comp.Level);

        _pvs.AddGlobalOverride(ent.Owner);
        Dirty(ent);
    }

    #region Public API

    /// <summary>
    /// Returns the global scale, creating it if it does not exist yet.
    /// </summary>
    public Entity<RedspaceInstabilityComponent> EnsureGlobal()
    {
        if (TryGetGlobal(out var existing))
            return existing;

        var uid = Spawn(GlobalPrototype, MapCoordinates.Nullspace);
        _global = uid;
        return new Entity<RedspaceInstabilityComponent>(uid, Comp<RedspaceInstabilityComponent>(uid));
    }

    public bool TryGetGlobal(out Entity<RedspaceInstabilityComponent> ent)
    {
        if (_global is { } uid && TryComp(uid, out RedspaceInstabilityComponent? comp))
        {
            ent = new Entity<RedspaceInstabilityComponent>(uid, comp);
            return true;
        }

        ent = default;
        return false;
    }

    /// <summary>
    /// Sets the level immediately and syncs it to clients.
    /// </summary>
    public void SetLevel(Entity<RedspaceInstabilityComponent> ent, float level)
    {
        ApplyLevel(ent, level);
        ForceSync(ent);
    }

    /// <summary>
    /// Adds a one-time delta to the level (event spikes, demon surges, admin nudges).
    /// </summary>
    public void AddLevel(Entity<RedspaceInstabilityComponent> ent, float delta)
    {
        SetLevel(ent, ent.Comp.Level + delta);
    }

    public void SetDriftPaused(Entity<RedspaceInstabilityComponent> ent, bool paused)
    {
        if (ent.Comp.DriftPaused == paused)
            return;

        ent.Comp.DriftPaused = paused;
        Dirty(ent);
    }

    public RedspaceStateInfo? GetStateInfo(Entity<RedspaceInstabilityComponent> ent)
    {
        return _proto.TryIndex(ent.Comp.Thresholds, out var thresholds)
            ? thresholds.GetInfo(ent.Comp.State)
            : null;
    }

    #endregion

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<RedspaceInstabilityComponent>();

        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextTick)
                continue;

            var delta = (float) (now - comp.LastTick).TotalSeconds;
            comp.LastTick = now;
            comp.NextTick = now + comp.TickInterval;

            if (delta <= 0f)
                continue;

            Tick(new Entity<RedspaceInstabilityComponent>(uid, comp), Math.Min(delta, comp.MaxDeltaSeconds), now);
        }
    }

    private void Tick(Entity<RedspaceInstabilityComponent> ent, float deltaSeconds, TimeSpan now)
    {
        var comp = ent.Comp;

        var query = new RedspaceModifierQueryEvent(ent.Owner);
        RaiseLocalEvent(ref query);

        comp.NetRatePerMinute = RedspaceMath.ComputeNetRate(
            comp.BaseGrowthPerMinute,
            comp.BaseDecayPerMinute,
            query.Sum,
            query.HasGrowthFactor);

        if (!comp.DriftPaused)
            ApplyLevel(ent, RedspaceMath.Advance(comp.Level, comp.NetRatePerMinute, deltaSeconds));

        TrySync(ent, now);
    }

    private void ApplyLevel(Entity<RedspaceInstabilityComponent> ent, float newLevel)
    {
        var comp = ent.Comp;
        comp.Level = RedspaceMath.Clamp(newLevel);

        if (!_proto.TryIndex(comp.Thresholds, out var thresholds))
            return;

        var newState = thresholds.GetState(comp.Level, comp.State);
        if (newState == comp.State)
            return;

        var oldState = comp.State;
        comp.State = newState;
        ForceSync(ent);

        var ev = new RedspaceStateChangedEvent(ent.Owner, oldState, newState, comp.Level);
        RaiseLocalEvent(ent.Owner, ref ev, true);
    }

    private void TrySync(Entity<RedspaceInstabilityComponent> ent, TimeSpan now)
    {
        var comp = ent.Comp;
        var delta = MathF.Abs(comp.Level - comp.LastSyncedLevel);
        var changed = delta > 0.0001f || MathF.Abs(comp.NetRatePerMinute - comp.LastSyncedRate) > 0.0001f;

        if (delta < comp.SyncDeltaThreshold && !(now >= comp.NextSync && changed))
            return;

        ForceSync(ent);
    }

    private void ForceSync(Entity<RedspaceInstabilityComponent> ent)
    {
        var comp = ent.Comp;
        comp.LastSyncedLevel = comp.Level;
        comp.LastSyncedRate = comp.NetRatePerMinute;
        comp.NextSync = _timing.CurTime + comp.SyncInterval;
        Dirty(ent);
    }
}
