// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Redspace;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Ring buffer of level samples and event markers for the chart.
/// A marker always forces a point at its exact time, so tags are bound to a timestamp and level.
/// </summary>
public sealed class RedspaceHistorySystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;

    private static readonly IReadOnlyList<RedspaceHistoryPoint> Empty = Array.Empty<RedspaceHistoryPoint>();

    public override void Initialize()
    {
        SubscribeLocalEvent<RedspaceHistoryComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<RedspaceHistoryComponent, RedspaceStateChangedEvent>(OnStateChanged);
    }

    private void OnStartup(Entity<RedspaceHistoryComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.NextSample = _timing.CurTime;
    }

    private void OnStateChanged(Entity<RedspaceHistoryComponent> ent, ref RedspaceStateChangedEvent args)
    {
        string? detail = null;
        if (TryComp(ent.Owner, out RedspaceInstabilityComponent? inst) &&
            _proto.TryIndex(inst.Thresholds, out var thresholds))
        {
            detail = thresholds.GetInfo(args.NewState).Name;
        }

        AddMarker(ent.Owner, RedspaceMarkerKind.Threshold, "redspace-marker-state-changed", detail);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<RedspaceHistoryComponent, RedspaceInstabilityComponent>();

        while (query.MoveNext(out _, out var hist, out var inst))
        {
            if (now < hist.NextSample)
                continue;

            hist.NextSample = now + hist.SampleInterval;
            AddPoint(hist, inst.Level, now);
            Trim(hist, now);
        }
    }

    #region Public API

    /// <summary>
    /// Adds an event marker. Text and detail may be localization keys or plain text.
    /// </summary>
    public void AddMarker(EntityUid scale, RedspaceMarkerKind kind, string text, string? detail = null)
    {
        if (!TryComp(scale, out RedspaceHistoryComponent? hist) ||
            !TryComp(scale, out RedspaceInstabilityComponent? inst))
        {
            return;
        }

        var now = _timing.CurTime;
        var point = hist.Points.Count > 0 ? hist.Points[^1] : null;

        if (point == null || point.Time != now)
            point = AddPoint(hist, inst.Level, now);

        var tag = new RedspaceHistoryTag(kind, text, detail);
        point.Tags.Add(tag);

        hist.NextSample = now + hist.SampleInterval;
        Trim(hist, now);

        var ev = new RedspaceMarkerAddedEvent(scale, point.Time, point.Level, tag);
        RaiseLocalEvent(scale, ref ev, true);
    }

    public IReadOnlyList<RedspaceHistoryPoint> GetPoints(EntityUid scale)
    {
        return TryComp(scale, out RedspaceHistoryComponent? hist) ? hist.Points : Empty;
    }

    /// <summary>
    /// Points with Time >= since (inclusive, so the client can replace the last point
    /// it already has if a marker was added to it afterwards). Used to send deltas to the UI.
    /// </summary>
    public List<RedspaceHistoryPoint> GetPointsSince(EntityUid scale, TimeSpan since)
    {
        var result = new List<RedspaceHistoryPoint>();
        if (!TryComp(scale, out RedspaceHistoryComponent? hist))
            return result;

        for (var i = hist.Points.Count - 1; i >= 0; i--)
        {
            if (hist.Points[i].Time < since)
                break;

            result.Add(hist.Points[i]);
        }

        result.Reverse();
        return result;
    }

    public void Clear(EntityUid scale)
    {
        if (!TryComp(scale, out RedspaceHistoryComponent? hist))
            return;

        hist.Points.Clear();
        hist.NextSample = _timing.CurTime;
    }

    #endregion

    private static RedspaceHistoryPoint AddPoint(RedspaceHistoryComponent hist, float level, TimeSpan now)
    {
        var point = new RedspaceHistoryPoint(now, level);
        hist.Points.Add(point);
        return point;
    }

    private static void Trim(RedspaceHistoryComponent hist, TimeSpan now)
    {
        var cutoff = now - hist.Retention;
        var remove = 0;

        while (remove < hist.Points.Count && hist.Points[remove].Time < cutoff)
            remove++;

        if (hist.MaxPoints > 0 && hist.Points.Count - remove > hist.MaxPoints)
            remove = hist.Points.Count - hist.MaxPoints;

        if (remove > 0)
            hist.Points.RemoveRange(0, remove);
    }
}
