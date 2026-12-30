// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.Cyberware;

/// <summary>Тело с установленными имплантами. Сами импланты лежат в контейнере <see cref="ContainerId"/>.</summary>
[RegisterComponent]
public sealed partial class SoyuzCyberwareImplantedComponent : Component
{
    public const string ContainerId = "cyberware_implants";

    [ViewVariables]
    public float TotalCost;

    [ViewVariables]
    public SoyuzCyberwareAggregate Aggregate = new();
}
