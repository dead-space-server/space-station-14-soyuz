// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Raised directed on the scale entity (and broadcast) when the state changes.
/// </summary>
[ByRefEvent]
public readonly record struct RedspaceStateChangedEvent(
    EntityUid Scale,
    RedspaceState OldState,
    RedspaceState NewState,
    float Level);

/// <summary>
/// Raised (broadcast) each drift tick. Stabilizers, ability holders and other sources add their
/// contribution to the drift rate. Negative values slow growth, positive speed it up.
/// </summary>
[ByRefEvent]
public record struct RedspaceModifierQueryEvent(EntityUid Scale)
{
    public float Sum;

    public bool HasGrowthFactor;

    public void Add(float ratePerMinute)
    {
        Sum += ratePerMinute;
        if (ratePerMinute > 0f)
            HasGrowthFactor = true;
    }
}

/// <summary>
/// Raised (directed on the scale + broadcast) after a marker was added to history.
/// </summary>
[ByRefEvent]
public readonly record struct RedspaceMarkerAddedEvent(
    EntityUid Scale,
    TimeSpan Time,
    float Level,
    RedspaceHistoryTag Tag);
