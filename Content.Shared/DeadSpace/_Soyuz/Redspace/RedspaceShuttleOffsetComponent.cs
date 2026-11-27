// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Opt-in marker: the destination of FTL jumps of this shuttle may be shifted by redspace.
/// Do not add it to shuttles that must dock (emergency shuttle, arrivals).
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceShuttleOffsetComponent : Component
{
}
