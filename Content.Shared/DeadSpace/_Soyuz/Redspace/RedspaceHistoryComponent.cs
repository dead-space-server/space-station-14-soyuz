// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Server-side ring buffer of level samples. Not networked: clients receive it through the UI state.
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceHistoryComponent : Component
{
    [DataField]
    public TimeSpan Retention = TimeSpan.FromMinutes(20);

    [DataField]
    public TimeSpan SampleInterval = TimeSpan.FromSeconds(5);

    [DataField]
    public int MaxPoints = 1500;

    public readonly List<RedspaceHistoryPoint> Points = new();
    public TimeSpan NextSample;
}
