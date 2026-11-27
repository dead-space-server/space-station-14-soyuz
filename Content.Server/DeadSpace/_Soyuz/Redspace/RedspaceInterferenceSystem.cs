// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Diagnostics.CodeAnalysis;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Shared helper of the integration systems: finds the interference for the current state, rolls chances
/// and writes throttled history markers.
/// </summary>
public sealed class RedspaceInterferenceSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly RedspaceInstabilitySystem _instability = default!;
    [Dependency] private readonly RedspaceHistorySystem _history = default!;

    /// <summary>
    /// Interference of the current state of the global scale. False when there is none.
    /// </summary>
    public bool TryGetEntry(
        [NotNullWhen(true)] out RedspaceInterferenceEntry? entry,
        [NotNullWhen(true)] out RedspaceInterferenceComponent? settings)
    {
        entry = null;
        settings = null;

        if (!_instability.TryGetGlobal(out var scale) ||
            !TryComp(scale.Owner, out settings))
        {
            return false;
        }

        entry = settings.Get(scale.Comp.State);
        return entry != null;
    }

    public bool TryGetEntry([NotNullWhen(true)] out RedspaceInterferenceEntry? entry)
    {
        return TryGetEntry(out entry, out _);
    }

    public bool Roll(float chance)
    {
        return chance > 0f && _random.Prob(Math.Min(1f, chance));
    }

    /// <summary>
    /// Adds a history marker, at most once per cooldown for the same throttle key.
    /// </summary>
    public void AddThrottledMarker(string throttleKey, RedspaceMarkerKind kind, string text, string? detail = null)
    {
        if (!_instability.TryGetGlobal(out var scale) ||
            !TryComp(scale.Owner, out RedspaceInterferenceComponent? settings))
        {
            return;
        }

        var now = _timing.CurTime;
        if (settings.NextMarker.TryGetValue(throttleKey, out var next) && now < next)
            return;

        settings.NextMarker[throttleKey] = now + settings.MarkerCooldown;
        _history.AddMarker(scale.Owner, kind, text, detail);
    }
}
