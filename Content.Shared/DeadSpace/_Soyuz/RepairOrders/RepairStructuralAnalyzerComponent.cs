// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.RepairOrders;

/// <summary>
/// Data-driven settings for a portable repair structural analyzer.
/// Its on/off state is provided by the standard ItemToggle component.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RepairStructuralAnalyzerComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Range = 7f;

    [DataField, AutoNetworkedField]
    public bool Navigation;
}

[DataDefinition, Serializable, NetSerializable]
public sealed partial class RepairAnalyzerTaskData
{
    public NetEntity Grid;
    public int RuntimeId;
    public int RequirementId;
    public bool Waived;
    public RepairExclusionTotals Exclusions;
    public int Points;
    public RepairTaskType Type;
    public Vector2 LocalPosition;
    public Angle LocalRotation;
    public string ExpectedPrototype = string.Empty;
    public RepairTaskState State;
    public RepairAnalyzerLayer Layer;

    public RepairAnalyzerTaskData(
        RepairTaskType type,
        Vector2 localPosition,
        Angle localRotation,
        string expectedPrototype,
        RepairTaskState state)
    {
        Type = type;
        LocalPosition = localPosition;
        LocalRotation = localRotation;
        ExpectedPrototype = expectedPrototype;
        State = state;
    }
}

[Serializable, NetSerializable]
public enum RepairTaskType : byte
{
    Tile,
    AnchoredEntity,
    RemoveAnchoredEntity,
}

[Serializable, NetSerializable]
public enum RepairTaskState : byte
{
    Missing,
    Wrong,
    Correct,
}

[Serializable, NetSerializable]
public enum RepairAnalyzerLayer : byte
{
    All,
    Lattice,
    Plating,
    Floor,
    CableLow,
    CableMedium,
    CableHigh,
    Pipes,
    Structures,
}
