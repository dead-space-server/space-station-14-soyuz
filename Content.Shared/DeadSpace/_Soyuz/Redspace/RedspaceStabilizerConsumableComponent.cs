// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Consumable for stabilizers with <see cref="RedspaceStabilizerComponent.RequiresConsumable"/>.
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceStabilizerConsumableComponent : Component
{
    [DataField]
    public float Charge = 1f;
}
