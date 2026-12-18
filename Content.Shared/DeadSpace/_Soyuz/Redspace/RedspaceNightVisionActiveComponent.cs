// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Marks a holder whose night vision is switched on.
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceNightVisionActiveComponent : Component
{
    public ProtoId<RedspaceAbilityPrototype> Ability;

    public bool AddedLight;
}
