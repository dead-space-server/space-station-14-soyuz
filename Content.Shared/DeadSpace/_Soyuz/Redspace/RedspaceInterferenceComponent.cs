// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.Radio;
using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Chances and parameters of redspace interference with other systems in one state.
/// All values default to zero: no interference.
/// </summary>
[DataDefinition]
public sealed partial class RedspaceInterferenceEntry
{
    [DataField]
    public float TelecomSendLoss;

    [DataField]
    public float TelecomReceiveLoss;

    [DataField]
    public float ShuttleEngineFailure;

    [DataField]
    public TimeSpan ShuttleEngineLockout = TimeSpan.FromSeconds(20);

    [DataField]
    public float ShuttleDelayChance;

    [DataField]
    public TimeSpan ShuttleDelay = TimeSpan.FromSeconds(60);

    [DataField]
    public float ShuttleOffsetChance;

    [DataField]
    public float ShuttleOffsetRadius;

    [DataField]
    public float TeleporterMiss;

    [DataField]
    public float TeleporterRandom;

    [DataField]
    public float TeleporterAnomaly;

    [DataField]
    public float TeleporterMissDistance = 4f;

    [DataField]
    public float TeleporterRandomRadius = 30f;

    [DataField]
    public float TeleporterAnomalySpike = 3f;
}

/// <summary>
/// Soft modifiers of other systems depending on the redspace state. Sits on the scale entity.
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceInterferenceComponent : Component
{
    [DataField]
    public Dictionary<RedspaceState, RedspaceInterferenceEntry> States = new();

    [DataField]
    public List<ProtoId<RadioChannelPrototype>> ImmuneChannels = new();

    [DataField]
    public TimeSpan ShuttleDecisionWindow = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan MarkerCooldown = TimeSpan.FromSeconds(60);

    public RedspaceInterferenceEntry? Get(RedspaceState state)
    {
        return States.GetValueOrDefault(state);
    }

    public readonly Dictionary<string, TimeSpan> NextMarker = new();
}
