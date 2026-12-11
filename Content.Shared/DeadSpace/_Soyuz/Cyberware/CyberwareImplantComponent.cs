// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.Cyberware;

/// <summary>Предмет-имплант: слот, цена в человечности и эффекты, пока он установлен.</summary>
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
    public float WalkSpeedModifier = 1f;

    [DataField]
    public float SprintSpeedModifier = 1f;

    /// <summary>Множитель интервала метаболизма: меньше 1 — метаболизм быстрее.</summary>
    [DataField]
    public float MetabolismIntervalMultiplier = 1f;

    /// <summary>Компоненты, которые добавляются телу, пока имплант установлен.</summary>
    [DataField]
    public ComponentRegistry? BodyComponents;
}
