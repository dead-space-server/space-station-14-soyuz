// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Redspace;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Redspace interference with teleporters. Teleporter code calls <see cref="ApplyDeviation"/> with the intended
/// destination and teleports to the returned coordinates instead: a miss, a random point or a redspace anomaly.
/// </summary>
public sealed class RedspaceTeleporterIntegrationSystem : EntitySystem
{
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly RedspaceInterferenceSystem _interference = default!;
    [Dependency] private readonly RedspaceInstabilitySystem _instability = default!;

    /// <summary>
    /// Returns where the teleport should really land. Equal to the intended point when there is no interference.
    /// </summary>
    public RedspaceTeleportOutcome ApplyDeviation(EntityCoordinates intended, out EntityCoordinates result, EntityUid? subject = null)
    {
        result = intended;

        if (!_interference.TryGetEntry(out var entry))
            return RedspaceTeleportOutcome.Normal;

        var outcome = RedspaceInterferenceMath.ChooseTeleportOutcome(entry, _random.NextFloat());
        if (outcome == RedspaceTeleportOutcome.Normal)
            return outcome;

        var radius = outcome == RedspaceTeleportOutcome.Miss ? entry.TeleporterMissDistance : entry.TeleporterRandomRadius;
        var distance = _random.NextFloat(radius * 0.25f, radius);
        result = intended.Offset(_random.NextAngle().ToVec() * distance);

        if (outcome == RedspaceTeleportOutcome.Anomaly && _instability.TryGetGlobal(out var scale))
            _instability.AddLevel(scale, entry.TeleporterAnomalySpike);

        _interference.AddThrottledMarker("teleporter", RedspaceMarkerKind.Event, "redspace-marker-teleporter-distorted");

        if (subject != null)
            _popup.PopupEntity(Loc.GetString("redspace-teleporter-distorted"), subject.Value, subject.Value, PopupType.MediumCaution);

        return outcome;
    }
}
