// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Discrete state of the redspace instability scale.
/// </summary>
[Serializable, NetSerializable]
public enum RedspaceState : byte
{
    Stable,
    Unstable,
    Critical,
    Breach,
}
