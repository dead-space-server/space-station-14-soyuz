// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using System.Collections.Frozen;
using Content.Shared.Radio;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.Telecommunications;

/// <summary>
/// Stores station-local radio channel blocks, keyed by mind entity.
/// </summary>
[RegisterComponent, Access(typeof(TelecommunicationChannelBlacklistSystem))]
public sealed partial class TelecommunicationChannelBlacklistComponent : Component
{
    public readonly Dictionary<EntityUid, FrozenSet<ProtoId<RadioChannelPrototype>>> BlockedChannels = new();
}
