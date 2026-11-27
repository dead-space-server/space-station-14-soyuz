// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Picks and starts <see cref="RedspaceEventPrototype"/>s depending on the level of the scale it sits on.
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceEventSchedulerComponent : Component
{
    [DataField]
    public TimeSpan CheckInterval = TimeSpan.FromSeconds(30);

    [DataField]
    public float ChancePerCheck = 0.4f;

    [DataField]
    public TimeSpan GlobalCooldown = TimeSpan.FromSeconds(60);

    [DataField]
    public TimeSpan InitialDelay = TimeSpan.FromMinutes(5);

    [DataField]
    public bool Paused;

    public TimeSpan NextCheck;
    public TimeSpan NextAllowed;
    public readonly Dictionary<RedspaceEventPrototype, TimeSpan> Cooldowns = new();
}
