// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Runtime state of redspace interference on one shuttle console / shuttle. Added on demand.
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceShuttleInterferenceComponent : Component
{
    public TimeSpan ReadyAt;

    public bool DelayServed;

    public string ReasonKey = string.Empty;

    public TimeSpan DecisionUntil;
}
