// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Game rule: a share of the station lights starts flickering for a while.
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceFlickerEventComponent : Component
{
    [DataField]
    public float LightFraction = 0.3f;

    [DataField]
    public int MaxLights = 40;

    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(20);

    public TimeSpan EndTime;
    public readonly List<EntityUid> Lights = new();
}
