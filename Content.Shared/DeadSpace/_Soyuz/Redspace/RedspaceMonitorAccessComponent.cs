// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Marks the monitor cartridge as access-restricted. The required access itself is configured
/// by an AccessReader component on the same entity (by default: Research).
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceMonitorAccessComponent : Component
{
    [DataField]
    public bool Enabled = true;
}
