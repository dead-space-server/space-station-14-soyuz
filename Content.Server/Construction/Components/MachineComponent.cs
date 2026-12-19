using Content.Shared.Construction.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server.Construction.Components;

[RegisterComponent]
public sealed partial class MachineComponent : Component
{
    [DataField]
    public EntProtoId<MachineBoardComponent>? Board { get; private set; }

    // DS14-Soyuz-start
    /// <summary>
    /// Prebuilt machines with large recipes can hold multiple stacks of each material.
    /// </summary>
    [DataField]
    public bool SpawnAllRequiredStacks { get; private set; }
    // DS14-Soyuz-end

    [ViewVariables]
    public Container BoardContainer = default!;
    [ViewVariables]
    public Container PartContainer = default!;
}
