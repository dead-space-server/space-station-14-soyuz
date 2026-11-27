// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// A redspace event available at a given instability range. Wraps an existing game rule,
/// so any game rule can be used without code changes: just add a prototype.
/// </summary>
[Prototype]
public sealed partial class RedspaceEventPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public string Name = string.Empty;

    [DataField]
    public string Description = string.Empty;

    [DataField]
    public float MinInstability;

    [DataField]
    public float MaxInstability = 100f;

    [DataField]
    public float Weight = 1f;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromMinutes(5);

    [DataField(required: true)]
    public EntProtoId GameRule;

    [DataField]
    public ComponentRegistry Components = new();

    [DataField]
    public string MarkerText = "redspace-marker-event";

    [DataField]
    public float InstabilityDelta;
}
