// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// PDA program that shows the redspace scale, a history chart and the trend forecast.
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceMonitorCartridgeComponent : Component
{
    [DataField]
    public TimeSpan ChartWindow = TimeSpan.FromMinutes(15);

    [DataField]
    public TimeSpan PushInterval = TimeSpan.FromSeconds(3);

    public EntityUid? Loader;
    public TimeSpan NextPush;
    public TimeSpan LastSentTime;
    public bool LastWasData;
}
