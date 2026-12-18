// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Shuttles.Events;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Redspace interference with shuttles: engine failures and departure delays (by refusing the existing
/// FTL attempt check) and, for opted-in shuttles, a shifted FTL destination.
/// </summary>
public sealed class RedspaceShuttleIntegrationSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly RedspaceInterferenceSystem _interference = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<ConsoleFTLAttemptEvent>(OnFtlAttempt);
        SubscribeLocalEvent<FTLStartedEvent>(OnFtlStarted);
    }

    private void OnFtlAttempt(ref ConsoleFTLAttemptEvent args)
    {
        if (args.Cancelled || !_interference.TryGetEntry(out var entry, out var settings))
            return;

        var now = _timing.CurTime;
        var state = EnsureComp<RedspaceShuttleInterferenceComponent>(args.Uid);

        if (now < state.ReadyAt)
        {
            Block(ref args, state, now);
            return;
        }

        if (state.DelayServed)
        {
            state.DelayServed = false;
            state.DecisionUntil = now + settings.ShuttleDecisionWindow;
            return;
        }

        if (now < state.DecisionUntil)
            return;

        state.DecisionUntil = now + settings.ShuttleDecisionWindow;

        if (_interference.Roll(entry.ShuttleEngineFailure))
        {
            state.ReadyAt = now + entry.ShuttleEngineLockout;
            state.ReasonKey = "redspace-shuttle-engine-failure";
            _interference.AddThrottledMarker("shuttle", RedspaceMarkerKind.Event, "redspace-marker-shuttle-engine-failure");
            Block(ref args, state, now);
            return;
        }

        if (_interference.Roll(entry.ShuttleDelayChance))
        {
            state.ReadyAt = now + entry.ShuttleDelay;
            state.DelayServed = true;
            state.ReasonKey = "redspace-shuttle-delay";
            _interference.AddThrottledMarker("shuttle", RedspaceMarkerKind.Event, "redspace-marker-shuttle-delay");
            Block(ref args, state, now);
        }
    }

    private void Block(ref ConsoleFTLAttemptEvent args, RedspaceShuttleInterferenceComponent state, TimeSpan now)
    {
        var seconds = (int) Math.Ceiling((state.ReadyAt - now).TotalSeconds);
        args.Cancelled = true;
        args.Reason = Loc.GetString(state.ReasonKey, ("seconds", Math.Max(1, seconds)));
    }

    private void OnFtlStarted(ref FTLStartedEvent args)
    {
        if (TryComp(args.Entity, out RedspaceShuttleInterferenceComponent? state))
        {
            state.DelayServed = false;
            state.DecisionUntil = default;
        }

        if (!HasComp<RedspaceShuttleOffsetComponent>(args.Entity) ||
            !_interference.TryGetEntry(out var entry) ||
            entry.ShuttleOffsetRadius <= 0f ||
            !_interference.Roll(entry.ShuttleOffsetChance) ||
            !TryComp(args.Entity, out FTLComponent? ftl))
        {
            return;
        }

        var distance = _random.NextFloat(entry.ShuttleOffsetRadius * 0.25f, entry.ShuttleOffsetRadius);
        ftl.TargetCoordinates = ftl.TargetCoordinates.Offset(_random.NextAngle().ToVec() * distance);

        _interference.AddThrottledMarker("shuttle-offset", RedspaceMarkerKind.Event, "redspace-marker-shuttle-offset");
    }
}