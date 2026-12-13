// Мёртвый Космос, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using Robust.Shared.GameStates;

namespace Content.Shared.DeadSpace._Soyuz.MeteorDefense;

/// <summary>Identifies the unique part required by the standard machine construction pipeline.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class MeteorDefenseTargetingModuleComponent : Component;
