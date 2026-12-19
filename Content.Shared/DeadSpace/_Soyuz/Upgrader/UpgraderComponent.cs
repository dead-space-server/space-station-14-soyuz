// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.ViewVariables;

namespace Content.Shared.DeadSpace._Soyuz.Upgrader;

/// <summary>
/// Апгрейдер: вложенный предмет можно рискнуть обменять на более дорогой приз.
/// Чем больше множитель, тем меньше шанс.
/// </summary>
[RegisterComponent]
public sealed partial class UpgraderComponent : Component
{
    public const string InputSlotId = "upgrader_input";

    /// <summary>Заголовок окна: ключ локализации или просто текст.</summary>
    [DataField]
    public string Title = "Апгрейдер";

    /// <summary>Призы, которые можно выбрать.</summary>
    [DataField]
    public List<EntProtoId> Targets = new();

    [DataField]
    public List<float> Multipliers = new() { 1.5f, 2f, 3f, 5f, 10f, 20f };

    /// <summary>Шанс = HouseEdge / множитель.</summary>
    [DataField]
    public float HouseEdge = 0.95f;

    /// <summary>Приз показывается, если его цена в диапазоне [вложенное * множитель / PrizeBand; вложенное * множитель].</summary>
    [DataField]
    public float PrizeBand = 2.5f;

    [DataField]
    public float SpinSeconds = 4f;

    [ViewVariables]
    public int SelectedMultiplier;

    [ViewVariables]
    public string? SelectedTarget;

    [ViewVariables]
    public bool Spinning;

    [ViewVariables]
    public bool Won;

    [ViewVariables]
    public float Roll;

    [ViewVariables]
    public TimeSpan SpinStart;

    [ViewVariables]
    public TimeSpan SpinEnd;

    [ViewVariables]
    public UpgraderResult Result;
}
