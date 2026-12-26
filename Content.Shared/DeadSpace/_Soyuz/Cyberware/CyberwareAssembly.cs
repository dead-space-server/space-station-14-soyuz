// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Cyberware;

[Serializable, NetSerializable]
public enum SoyuzCyberwareChipKind : byte
{
    Core,
    Conductor,
    Amplifier,
    Radiator,
    Module
}

[Serializable, NetSerializable]
public enum SoyuzCyberwareModule : byte
{
    None,
    Gentle,
    Overclock,
    Safety
}

[Serializable, NetSerializable]
public enum SoyuzCyberwareQuality : byte
{
    None,
    Crude,
    Factory,
    Gost,
    Mark
}

[Serializable, NetSerializable]
public enum SoyuzCyberwareAssemblyUiKey : byte
{
    Key
}

[Serializable, NetSerializable, DataDefinition]
public partial struct SoyuzCyberwarePlacement
{
    [DataField]
    public EntProtoId Chip;

    [DataField]
    public Vector2i Position;

    [DataField]
    public int Rotation;

    public SoyuzCyberwarePlacement(EntProtoId chip, Vector2i position, int rotation)
    {
        Chip = chip;
        Position = position;
        Rotation = rotation;
    }
}

[RegisterComponent]
public sealed partial class SoyuzCyberwareChipComponent : Component
{
    [DataField(required: true)]
    public SoyuzCyberwareChipKind Kind;

    [DataField(required: true)]
    public List<Vector2i> Cells = new();

    /// <summary>Соседние с чипом клетки, куда смотрят его выводы. Пусто: контакт с любой стороны.</summary>
    [DataField]
    public List<Vector2i> Pins = new();

    [DataField]
    public int Power;

    [DataField]
    public SoyuzCyberwareModule Module = SoyuzCyberwareModule.None;

    /// <summary>Эталонный усилитель, нужен для «Знака качества».</summary>
    [DataField]
    public bool Reference;

    /// <summary>Чем заменить чип при сборке по сохранённой схеме.</summary>
    [DataField]
    public EntProtoId? SchemeReplacement;

    [DataField]
    public Color Color = Color.Gray;
}

/// <summary>Заготовка корпуса, расходуется по одной на имплант.</summary>
[RegisterComponent]
public sealed partial class SoyuzCyberwareBlankComponent : Component;

[RegisterComponent]
public sealed partial class SoyuzCyberwareBlueprintComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Implant;

    [DataField]
    public int Width = 6;

    [DataField]
    public int Height = 5;

    [DataField]
    public int BurntCount = 3;

    /// <summary>Сколько работающих усилителей нужно для ГОСТа.</summary>
    [DataField]
    public int Target = 3;

    /// <summary>Сколько энергии выдаёт разъём.</summary>
    [DataField]
    public int Power = 13;

    [DataField]
    public int GoldCount = 1;

    [DataField]
    public int HotCount = 1;

    [DataField]
    public List<Vector2i> Burnt = new();

    [DataField]
    public List<Vector2i> Gold = new();

    [DataField]
    public List<Vector2i> HotCells = new();

    [DataField]
    public List<SoyuzCyberwarePlacement> Scheme = new();

    /// <summary>Незаконченная плата, переживает закрытие окна.</summary>
    [DataField]
    public List<SoyuzCyberwarePlacement> Draft = new();
}

[RegisterComponent]
public sealed partial class SoyuzCyberwareAssemblyTableComponent : Component
{
    public const string BlueprintContainerId = "soyuz-cyberware-blueprint";

    [DataField]
    public Dictionary<EntProtoId, int> Stock = new();
}

[Serializable, NetSerializable]
public sealed class SoyuzCyberwareAssemblyState(
    Dictionary<EntProtoId, int> stock,
    EntProtoId? implant,
    int width,
    int height,
    int target,
    int power,
    List<Vector2i> burnt,
    List<Vector2i> gold,
    List<Vector2i> hotCells,
    List<SoyuzCyberwarePlacement> scheme,
    List<SoyuzCyberwarePlacement> draft) : BoundUserInterfaceState
{
    public readonly Dictionary<EntProtoId, int> Stock = stock;
    public readonly EntProtoId? Implant = implant;
    public readonly int Width = width;
    public readonly int Height = height;
    public readonly int Target = target;
    public readonly int Power = power;
    public readonly List<Vector2i> Burnt = burnt;
    public readonly List<Vector2i> Gold = gold;
    public readonly List<Vector2i> HotCells = hotCells;
    public readonly List<SoyuzCyberwarePlacement> Scheme = scheme;
    public readonly List<SoyuzCyberwarePlacement> Draft = draft;
}

[Serializable, NetSerializable]
public sealed class SoyuzCyberwareSolderMessage(List<SoyuzCyberwarePlacement> placements) : BoundUserInterfaceMessage
{
    public readonly List<SoyuzCyberwarePlacement> Placements = placements;
}

[Serializable, NetSerializable]
public sealed class SoyuzCyberwareDraftMessage(List<SoyuzCyberwarePlacement> placements) : BoundUserInterfaceMessage
{
    public readonly List<SoyuzCyberwarePlacement> Placements = placements;
}

[Serializable, NetSerializable]
public sealed class SoyuzCyberwareRepeatSchemeMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class SoyuzCyberwareEjectBlueprintMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class SoyuzCyberwareEjectPartsMessage : BoundUserInterfaceMessage;
