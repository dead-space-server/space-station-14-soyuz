// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Hands out redspace abilities to random crew members while the level is high enough.
/// Sits on the scale entity.
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceAbilityDirectorComponent : Component
{
    [DataField]
    public float MinInstability = 60f;

    [DataField]
    public TimeSpan Interval = TimeSpan.FromMinutes(2);

    [DataField]
    public float ChancePerInterval = 0.5f;

    [DataField]
    public float PermanentChance = 0.6f;

    [DataField]
    public TimeSpan MinDuration = TimeSpan.FromMinutes(3);

    [DataField]
    public TimeSpan MaxDuration = TimeSpan.FromMinutes(8);

    [DataField]
    public int MaxHolders = 6;

    [DataField]
    public ProtoId<RedspaceEventPrototype>? DemonEvent;

    [DataField]
    public float DemonChancePerAttraction = 0.05f;

    [DataField]
    public TimeSpan DemonCooldown = TimeSpan.FromMinutes(5);

    [DataField]
    public bool Paused;

    public TimeSpan NextRoll;
    public TimeSpan NextDemon;
}
