// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// A machine that strips redspace abilities from the person using it.
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceAbilityRemoverComponent : Component
{
    [DataField]
    public TimeSpan RemoveTime = TimeSpan.FromSeconds(15);

    [DataField]
    public bool RemoveAll = true;

    [DataField]
    public TimeSpan UseCooldown = TimeSpan.FromSeconds(60);

    public TimeSpan NextUse;
}
