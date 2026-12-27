// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.Cyberware;

/// <summary>Переопределение слота для конкретного тела или расы. Незаданные поля берутся из прототипа слота.</summary>
[DataDefinition]
public sealed partial class SoyuzCyberwareSlotOverride
{
    [DataField]
    public int? Capacity;

    [DataField]
    public int? LockedSlots;
}

/// <summary>
/// Настройки протезирования конкретной сущности (моб, спавнер): импланты с рождения, человечность и слоты.
/// Приоритет: этот компонент, затем <see cref="SoyuzCyberwareSpeciesPrototype"/> расы, затем значения по умолчанию.
/// </summary>
[RegisterComponent]
public sealed partial class SoyuzCyberwareProfileComponent : Component
{
    /// <summary>Импланты, которые устанавливаются сразу после появления. Лимиты слотов соблюдаются.</summary>
    [DataField]
    public List<EntProtoId> Implants = new();

    /// <summary>Включена ли человечность. Не задано — решает раса, затем включена.</summary>
    [DataField]
    public bool? HumanityEnabled;

    /// <summary>Максимум человечности без учёта имплантов. Не задано — решает раса, затем 100.</summary>
    [DataField]
    public float? MaxHumanity;

    [DataField]
    public Dictionary<ProtoId<SoyuzCyberwareSlotPrototype>, SoyuzCyberwareSlotOverride> Slots = new();

    [ViewVariables]
    public bool Pending;
}

/// <summary>Настройки протезирования для расы: максимум человечности, её отключение и своё число слотов.</summary>
[Prototype]
public sealed partial class SoyuzCyberwareSpeciesPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ProtoId<SpeciesPrototype> Species;

    [DataField]
    public bool HumanityEnabled = true;

    [DataField]
    public float? MaxHumanity;

    [DataField]
    public Dictionary<ProtoId<SoyuzCyberwareSlotPrototype>, SoyuzCyberwareSlotOverride> Slots = new();
}
