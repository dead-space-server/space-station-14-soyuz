// Мёртвый Космос, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

namespace Content.Server.DeadSpace._Soyuz.MeteorDefense;

[RegisterComponent, Access(typeof(MeteorDefenseSystem))]
public sealed partial class MeteorDefenseBeaconComponent : Component
{
    [DataField(required: true)]
    public float MaxAllowedCharge;

    [DataField(required: true)]
    public float EnergyPerIntercept;

    // The enabled station is also the enabled state. Revalidated against current ownership on every use.
    [ViewVariables]
    public EntityUid? EnabledStation;
}
