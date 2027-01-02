using Content.Shared.Actions;
using Content.Shared.Damage;
using Robust.Shared.GameStates;

namespace Content.Shared.DeadSpace._Soyuz.Berserk;

public sealed partial class AstraStartEvent : InstantActionEvent;
public sealed partial class AstraDashEvent : WorldTargetActionEvent;
public sealed partial class AstraPulseEvent : InstantActionEvent;
public sealed partial class AstraPainEvent : InstantActionEvent;
public sealed partial class AstraRepairEvent : InstantActionEvent;
public sealed partial class AstraOverrideEvent : InstantActionEvent;

[ByRefEvent]
public record struct AstraDamageEvent(DamageSpecifier Damage, EntityUid? Origin);
[ByRefEvent]
public readonly record struct AstraHitEvent(IReadOnlyList<EntityUid> Targets);

[RegisterComponent]
public sealed partial class AstraImplantComponent : Component
{
    [DataField] public float BootDuration = 8;
    [DataField] public float ParalyzeDuration = 8;
    [DataField] public float EmoteInterval = 2.5f;
    [DataField] public int ImplantSlash = 5;
    [DataField] public int ImplantPiercing = 5;
    [DataField] public float EnsnareMultiplier = .25f;
    [DataField] public bool IgnorePuddles = true;
    [DataField] public float Duration = 40;
    [DataField] public float Cooldown = 90;
    [DataField] public float Cooling = 15;
    [DataField] public float Release = 12;
    [DataField] public float StaminaCrit = 8;
    [DataField] public float Post = 15;
    [DataField] public float TraumaTime = 12;
    [DataField] public float BloodPeriod = 5;
    [DataField] public float BloodDamage = 40;
    [DataField] public float TraumaRate = 8;
    [DataField] public float OverflowHeat = .5f;
    [DataField] public float HitRage = 8;
    [DataField] public float IncomingRage = .3f;
    [DataField] public float RedHeat = 3;
    [DataField] public float IdleHeat = 1;
    [DataField] public float ArmorHeat = 3;
    [DataField] public float Vent = 6;
    [DataField] public float ArmorVent = 2;
    [DataField] public float HitHeat = 2;
    [DataField] public float IncomingHeat = .5f;
    [DataField] public float DashRange = 6;
    [DataField] public float PulseRange = 2;
    [DataField] public float PulseDamage = 15;
    [DataField] public float[] Costs = [20, 40, 0, 35];
    [DataField] public float[] HeatCosts = [6, 6, -50, -20];
    [DataField] public float[] Delays = [6, 15, 12, 15];
    [DataField] public float[] Damage = [1.2f, 1.35f, 1.5f, 1.7f, 2, .5f, 2.2f];
    [DataField] public float[] Rates = [1.1f, 1.2f, 1.3f, 1.4f, 1.5f, .5f, 1.6f];
    [DataField] public float[] Movement = [1, 1.05f, 1.1f, 1.15f, 1.2f, .8f, 1.25f];
    [DataField] public HashSet<string> Exclude = ["Asphyxiation", "Bloodloss", "Poison", "Radiation", "Cold", "Cellular", "Caustic"];
    [DataField] public HashSet<string> Barriers = ["WallReinforced", "WallReinforcedDiagonal", "WindowReinforced", "Grille"];
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(fieldDeltas: true)]
public sealed partial class AstraComponent : Component
{
    [AutoNetworkedField] public bool Installed;
    [AutoNetworkedField] public float Boot;
    [AutoNetworkedField] public float BootDuration;
    [AutoNetworkedField] public float EnsnareMultiplier = 1;
    [AutoNetworkedField] public bool IgnorePuddles;
    [AutoNetworkedField] public AstraLimiterChoice Limiter;
    [AutoNetworkedField] public bool Locked;
    [AutoNetworkedField] public bool Armor;
    [AutoNetworkedField] public int Mode;
    [AutoNetworkedField] public int Instability;
    [AutoNetworkedField] public int Flash;
    [AutoNetworkedField] public float Rage;
    [AutoNetworkedField] public float Heat;
    [AutoNetworkedField] public float Trauma;
    [AutoNetworkedField] public float Remaining;
    [AutoNetworkedField] public float Phase;
    [AutoNetworkedField] public float Recovery;
    [AutoNetworkedField] public float Cooldown;
    [AutoNetworkedField] public float Blood;
    // Server countdown until the next required melee hit, independent of the total duration.
    [AutoNetworkedField] public double BloodHitSeconds;
    [AutoNetworkedField] public float Auto;
    [AutoNetworkedField] public float Spasm;
    [AutoNetworkedField] public float Heal;
    [AutoNetworkedField] public float Dash;
    [AutoNetworkedField] public float Pulse;
    [AutoNetworkedField] public float Pain;
    [AutoNetworkedField] public float Repair;
    [AutoNetworkedField] public float DebtTime;
    [AutoNetworkedField] public float Move = 1;
    [AutoNetworkedField] public float Rate = 1;
    [AutoNetworkedField] public float Power = 1;
    [AutoNetworkedField] public double PsychosisIn;
    public bool Arm => Limiter != AstraLimiterChoice.None;
    public float Decay => Engaged ? 1f : Stage switch { 3 => .9f, 4 => .75f, 5 => .5f, _ => 1f };
    public bool Engaged => Mode != 0;
    public bool Protected => Engaged;
    public bool Vision => Mode is 1 or 3;
    public int Stage => AstraRules.Stage(Instability);
}

[RegisterComponent]
public sealed partial class AstraCareComponent : Component
{
    [DataField] public int Amount = 15;
    [DataField] public float Delay = 4;
    [DataField] public bool SingleUse;
    [DataField] public bool Service;
}

[Serializable, Robust.Shared.Serialization.NetSerializable]
public sealed partial class AstraCareEvent : Content.Shared.DoAfter.SimpleDoAfterEvent;
