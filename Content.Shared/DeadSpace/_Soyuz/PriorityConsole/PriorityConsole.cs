// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.PriorityConsole;

[RegisterComponent]
public sealed partial class PriorityConsoleComponent : Component { }

[Serializable, NetSerializable]
public enum PriorityConsoleUiKey : byte { Key }

[Serializable, NetSerializable]
public sealed class SetRecommendedJobMessage(NetEntity station, ProtoId<JobPrototype>? job, bool enabled) : BoundUserInterfaceMessage
{
    public readonly NetEntity Station = station;
    // A null job clears all recommendations for this station.
    public readonly ProtoId<JobPrototype>? Job = job;
    public readonly bool Enabled = enabled;
}

[Serializable, NetSerializable]
public sealed class PriorityConsoleState(
    NetEntity station,
    Dictionary<ProtoId<JobPrototype>, int?> jobs,
    HashSet<ProtoId<JobPrototype>> selected) : BoundUserInterfaceState
{
    public readonly NetEntity Station = station;
    public readonly Dictionary<ProtoId<JobPrototype>, int?> Jobs = jobs;
    public readonly HashSet<ProtoId<JobPrototype>> Selected = selected;
}
