// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.Explosion;
using Content.Shared.Tools;
using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// A machine that slows down redspace instability growth while powered and working.
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceStabilizerComponent : Component
{
    [DataField]
    public float StabilizationRatePerMinute = 1f;

    [DataField]
    public float PowerDraw = 2000f;

    [DataField]
    public float MaxInputLevel = 40f;

    [DataField]
    public float OverloadThreshold = 60f;

    [DataField]
    public float MinEfficiency = 0.1f;

    [DataField]
    public TimeSpan OverloadGrace = TimeSpan.FromSeconds(30);

    [DataField]
    public float OverloadRelease = 3f;

    [DataField]
    public ProtoId<ExplosionPrototype>? OverloadExplosionType;

    [DataField]
    public float ExplosionTotalIntensity = 40f;

    [DataField]
    public float ExplosionSlope = 5f;

    [DataField]
    public float ExplosionMaxTileIntensity = 10f;

    [DataField]
    public bool RequiresConsumable;

    [DataField]
    public string ConsumableSlot = "redspace_consumable";

    [DataField]
    public float ConsumptionPerMinute = 0.02f;

    [DataField]
    public float BreakdownChancePerMinute = 0.02f;

    [DataField]
    public float OverstressBreakdownMultiplier = 4f;

    [DataField]
    public ProtoId<ToolQualityPrototype> RepairQuality = "Screwing";

    [DataField]
    public TimeSpan RepairTime = TimeSpan.FromSeconds(8);

    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    [DataField]
    public float MaxDeltaSeconds = 10f;

    public bool Broken;
    public float OverloadTimer;
    public TimeSpan LastUpdate;
    public TimeSpan NextUpdate;
}
