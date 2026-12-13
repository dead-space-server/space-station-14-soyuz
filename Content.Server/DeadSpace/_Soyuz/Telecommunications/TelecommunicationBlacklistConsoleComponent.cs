// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using Content.Shared.StationRecords;

namespace Content.Server.DeadSpace._Soyuz.Telecommunications;

/// <summary>
/// Stores the currently selected mind for a single-user telecommunications blacklist console.
/// </summary>
[RegisterComponent, Access(typeof(TelecommunicationBlacklistConsoleSystem))]
public sealed partial class TelecommunicationBlacklistConsoleComponent : Component
{
    public EntityUid? ActiveMind;
}

/// <summary>
/// Keeps the station record assigned to a mind when its character spawned.
/// This association survives the character dropping or losing their physical ID card.
/// </summary>
[RegisterComponent, Access(typeof(TelecommunicationBlacklistConsoleSystem))]
public sealed partial class TelecommunicationBlacklistStationRecordComponent : Component
{
    public StationRecordKey RecordKey = StationRecordKey.Invalid;
}
