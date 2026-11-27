// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Redspace;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Periodically computes the trend from recent history and caches it in <see cref="RedspaceForecastComponent"/>.
/// </summary>
public sealed class RedspaceForecastSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RedspaceForecastComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(Entity<RedspaceForecastComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.NextUpdate = _timing.CurTime + ent.Comp.Interval;
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<RedspaceForecastComponent, RedspaceHistoryComponent>();

        while (query.MoveNext(out var uid, out var forecast, out var hist))
        {
            if (now < forecast.NextUpdate)
                continue;

            forecast.NextUpdate = now + forecast.Interval;
            Recompute(uid, forecast, hist, now);
        }
    }

    /// <summary>
    /// Recomputes the forecast right now (e.g. after history was reset).
    /// </summary>
    public void ForceRecompute(EntityUid scale)
    {
        if (!TryComp(scale, out RedspaceForecastComponent? forecast) ||
            !TryComp(scale, out RedspaceHistoryComponent? hist))
        {
            return;
        }

        forecast.NextUpdate = _timing.CurTime + forecast.Interval;
        Recompute(scale, forecast, hist, _timing.CurTime);
    }

    private void Recompute(EntityUid uid, RedspaceForecastComponent forecast, RedspaceHistoryComponent hist, TimeSpan now)
    {
        var result = RedspaceMath.ComputeForecast(
            hist.Points,
            now,
            forecast.Window,
            forecast.EpsilonPerMinute,
            forecast.MinPoints);

        if (forecast.Trend == result.Trend && MathF.Abs(forecast.SlopePerMinute - result.SlopePerMinute) < 0.001f)
            return;

        forecast.Trend = result.Trend;
        forecast.SlopePerMinute = result.SlopePerMinute;
        Dirty(uid, forecast);
    }
}
