// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.GameStates;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Cached trend forecast of a redspace scale. Results are networked, config is not.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RedspaceForecastComponent : Component
{
    [DataField, AutoNetworkedField]
    public RedspaceTrend Trend;

    [DataField, AutoNetworkedField]
    public float SlopePerMinute;

    [DataField]
    public TimeSpan Window = TimeSpan.FromMinutes(4);

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(15);

    [DataField]
    public float EpsilonPerMinute = 0.05f;

    [DataField]
    public int MinPoints = 4;

    public TimeSpan NextUpdate;
}
