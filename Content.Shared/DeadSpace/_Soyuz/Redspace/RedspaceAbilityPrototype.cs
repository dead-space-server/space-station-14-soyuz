// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.Damage;
using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// An ability that redspace can grant to a crew member, together with its side effects and feedback.
/// </summary>
[Prototype]
public sealed partial class RedspaceAbilityPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public string Name = string.Empty;

    [DataField]
    public string Description = string.Empty;

    [DataField]
    public float Weight = 1f;

    [DataField]
    public float MinInstability = 60f;

    [DataField]
    public List<EntProtoId> Actions = new();

    [DataField]
    public ComponentRegistry Components = new();

    [DataField]
    public float FeedbackPerMinute = 0.3f;

    [DataField]
    public float PermanentFeedbackPerMinute = 0.8f;

    [DataField]
    public DamageSpecifier DamagePerMinute = new();

    [DataField]
    public float MutationChancePerMinute = 0.05f;

    [DataField]
    public ComponentRegistry MutationComponents = new();

    [DataField]
    public float DemonAttraction;
}
