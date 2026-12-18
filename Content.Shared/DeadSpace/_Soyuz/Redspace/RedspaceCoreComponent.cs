// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// The main core of the station: shows the redspace scale and allows an emergency discharge.
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceCoreComponent : Component
{
    [DataField]
    public float DischargeAmount = 5f;

    [DataField]
    public TimeSpan DischargeCooldown = TimeSpan.FromMinutes(10);

    [DataField]
    public float MinLevelToDischarge = 5f;

    [DataField]
    public TimeSpan HistoryWindow = TimeSpan.FromMinutes(15);

    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    [DataField]
    public int MaxJournalEntries = 40;

    /// <summary>
    /// Hidden entity with an AccessReader that decides who may use the discharge.
    /// </summary>
    [DataField]
    public EntProtoId LockPrototype = "SoyuzRedspaceCoreLock";

    public TimeSpan NextDischarge;
    public TimeSpan NextUpdate;
    public EntityUid? Lock;
}
