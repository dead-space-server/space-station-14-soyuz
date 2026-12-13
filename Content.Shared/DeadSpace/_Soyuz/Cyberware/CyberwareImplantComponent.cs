// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.Cyberware;

/// <summary>Предмет-имплант: слот, цена в человечности и список эффектов, пока он установлен.</summary>
[RegisterComponent]
public sealed partial class CyberwareImplantComponent : Component
{
    [DataField(required: true)]
    public ProtoId<CyberwareSlotPrototype> SlotType;

    [DataField]
    public float HumanityCost = 5f;

    [DataField]
    public CyberwareClass Class = CyberwareClass.Civil;

    [DataField]
    public CyberwareRemovalMode RemovalMode = CyberwareRemovalMode.Safe;

    /// <summary>Какая доля <see cref="HumanityCost"/> возвращается при извлечении. Остальное теряется насовсем.</summary>
    [DataField]
    public float RefundFraction = 1f;

    [DataField]
    public List<CyberwareEffect> Effects = new();
}
