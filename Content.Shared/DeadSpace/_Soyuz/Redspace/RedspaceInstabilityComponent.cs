// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.ViewVariables;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// A redspace instability scale. By default one such entity exists globally;
/// putting the component on a station entity gives that station its own scale.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RedspaceInstabilityComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Level;

    [DataField, AutoNetworkedField]
    public RedspaceState State;

    [ViewVariables, AutoNetworkedField]
    public float NetRatePerMinute;

    [DataField, AutoNetworkedField]
    public bool DriftPaused;

    [DataField]
    public ProtoId<RedspaceThresholdsPrototype> Thresholds = "SoyuzRedspaceThresholdsDefault";

    [DataField]
    public float BaseGrowthPerMinute = 0.5f;

    [DataField]
    public float BaseDecayPerMinute = 0.2f;

    [DataField]
    public TimeSpan TickInterval = TimeSpan.FromSeconds(1);

    [DataField]
    public float MaxDeltaSeconds = 10f;

    [DataField]
    public TimeSpan SyncInterval = TimeSpan.FromSeconds(5);

    [DataField]
    public float SyncDeltaThreshold = 1f;

    public TimeSpan LastTick;
    public TimeSpan NextTick;
    public TimeSpan NextSync;
    public float LastSyncedLevel;
    public float LastSyncedRate;
}
