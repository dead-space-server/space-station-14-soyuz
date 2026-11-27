// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// A crew member that currently holds one or more redspace abilities.
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceAbilityHolderComponent : Component
{
    [DataField]
    public List<RedspaceHeldAbility> Abilities = new();

    [DataField]
    public TimeSpan EffectInterval = TimeSpan.FromSeconds(30);

    public TimeSpan NextEffect;
}

[DataDefinition]
public sealed partial class RedspaceHeldAbility
{
    [DataField(required: true)]
    public ProtoId<RedspaceAbilityPrototype> Ability;

    [DataField]
    public bool IsPermanent;

    [DataField]
    public TimeSpan? ExpiresAt;

    public List<EntityUid> Actions = new();
}
