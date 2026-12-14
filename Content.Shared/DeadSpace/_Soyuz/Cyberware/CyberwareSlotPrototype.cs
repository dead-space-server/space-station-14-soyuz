// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.Cyberware;

/// <summary>Слот тела для импланта: название (ключ локализации или обычный текст), вместимость и порядок в окне капсулы.</summary>
[Prototype]
public sealed partial class SoyuzCyberwareSlotPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public string Name = string.Empty;

    [DataField]
    public int Capacity = 1;

    /// <summary>Сколько ячеек из <see cref="Capacity"/> закрыто замком и недоступно для установки.</summary>
    [DataField]
    public int LockedSlots;

    [DataField]
    public int Order;

    /// <summary>С какой стороны силуэта тела показывается группа слотов.</summary>
    [DataField]
    public SoyuzCyberwareSlotSide Side;
}
