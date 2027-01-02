using Content.Shared.Actions;
using Content.Shared.Cuffs;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DeadSpace._Soyuz.Berserk;
using Content.Shared.Implants;
using Content.Shared.DeadSpace.Body.Limbs;
using Content.Shared.DoAfter;
using Content.Shared.Rejuvenate;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Weapons.Melee.Components;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.DeadSpace.TheCircle.Geist;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using static Content.Shared.DeadSpace._Soyuz.Berserk.AstraRules;

namespace Content.Server.DeadSpace._Soyuz.Berserk;

// Remains on the body across extraction. Debt must outlive the implant.
[RegisterComponent]
public sealed partial class AstraBodyComponent : Component
{
    public EntityUid? Source;
    public AstraImplantComponent Config = default!;
    public readonly List<EntityUid> Actions = new();
    public DamageSpecifier Debt = new();
    public bool AwaitingDamage;
    public readonly List<EntityUid> Targets = new();
    public readonly List<EntityUid> Barriers = new();
    public int ExtensionsPaid, Discharges, HealTicks;
    public float NextPuff, NextShake, NextLaugh;
    public float Rest, VentIdle, HitIdle, RedTime, Earned, Strikes, Sync, Tick, DebtTick;
    public double BloodSeconds;
    // A zero timer is disarmed. Only Finish schedules the first check after use.
    public double AutoRollIn;
    public TimeSpan ReleaseDebtResume;
    public StunImmuneComponent? GrantedImmunity;
    public bool Internal;
}

public sealed partial class AstraSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private MobThresholdSystem _threshold = default!;
    [Dependency] private MovementSpeedModifierSystem _move = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _time = default!;

    public override void Initialize()
    {
        base.Initialize();
        InitializeBloodlust();
        SubscribeLocalEvent<BerserkInjectorComponent, DoAfterAttemptEvent<ImplantEvent>>(Injecting);
        SubscribeLocalEvent<AstraBodyComponent, RejuvenateEvent>(Revived);
        SubscribeLocalEvent<AstraImplantComponent, ImplantImplantedEvent>(Installed);
        SubscribeLocalEvent<AstraImplantComponent, ImplantRemovedEvent>(Removed);
        SubscribeLocalEvent<AstraImplantComponent, ComponentShutdown>(ShutdownImplant);
        SubscribeLocalEvent<AstraImplantComponent, AstraStartEvent>(Start);
        // Process ordinary incoming damage through the native event. Never subscribe to both hooks.
        SubscribeLocalEvent<AstraBodyComponent, DamageModifyEvent>(Intercept, after: new[] { typeof(InventorySystem) });
        SubscribeLocalEvent<AstraBodyComponent, BeforeDamageChangedEvent>(BeforeIncoming);
        SubscribeLocalEvent<AstraBodyComponent, DamageChangedEvent>(AfterIncoming, before: new[] { typeof(MobThresholdSystem) });
        SubscribeLocalEvent<MeleeWeaponComponent, AttemptMeleeEvent>(PrepareAstraHit);
        SubscribeLocalEvent<AstraMeleeTrackerComponent, MeleeHitEvent>(OnWeaponHit, after: new[] { typeof(Content.Server.DeadSpace.Sandevistan.SandevistanSystem) });
        SubscribeLocalEvent<AstraBodyComponent, MeleeAttackEvent>(Swing);
        SubscribeLocalEvent<AstraBodyComponent, AstraDashEvent>(OnBodyDash);
        SubscribeLocalEvent<AstraBodyComponent, AstraPulseEvent>(OnBodyPulse);
        SubscribeLocalEvent<AstraBodyComponent, AstraPainEvent>(OnBodyPain);
        SubscribeLocalEvent<AstraBodyComponent, AstraRepairEvent>(OnBodyRepair);
        SubscribeLocalEvent<AstraBodyComponent, AstraOverrideEvent>(OnBodyOverride);
        SubscribeLocalEvent<AstraCareComponent, Content.Shared.Interaction.AfterInteractEvent>(Care);
        SubscribeLocalEvent<AstraCareComponent, AstraCareEvent>(Treated);
    }

    private void Installed(Entity<AstraImplantComponent> implant, ref ImplantImplantedEvent ev)
    {
        var uid = ev.Implanted;
        var body = EnsureComp<AstraBodyComponent>(uid);
        if (body.Source != null || body.BloodSeconds > 0)
            return;
        body.Source = implant.Owner;
        body.Config = implant.Comp;
        var a = EnsureComp<AstraComponent>(uid);
        a.Installed = true;
        Connect(uid, body, a);
        Cue(uid, AstraCue.Inject);
        Dirty(uid, a);
    }

    private void Removed(Entity<AstraImplantComponent> implant, ref ImplantRemovedEvent ev) =>
        Extract(ev.Implanted, implant.Owner);

    private void ShutdownImplant(Entity<AstraImplantComponent> implant, ref ComponentShutdown ev)
    {
        if (TryComp<LimbImplantComponent>(implant, out var item) && item.Host is { } uid)
            Extract(uid, implant.Owner);
    }

    private void Extract(EntityUid uid, EntityUid item)
    {
        if (TerminatingOrDeleted(uid) || !TryComp<AstraBodyComponent>(uid, out var b) || b.Source != item)
            return;
        var a = Comp<AstraComponent>(uid);
        b.Source = null;
        ResetAutoStart(a, b);
        a.PsychosisIn = 0;
        a.Installed = false;
        a.Boot = 0;
        if (a.Blood <= 0)
            Finish(uid, a, b);
        Dirty(uid, a);
    }

    private bool Alive(EntityUid uid) => TryComp<MobStateComponent>(uid, out var m)
        && m.CurrentState == MobState.Alive;

    private bool Ready(EntityUid uid, AstraComponent a) =>
        a.Installed && a.Boot <= 0 && !a.Locked && !a.Engaged && a.PsychosisIn <= 0 &&
        a.Instability < BloodlustThreshold && a.Cooldown <= 0 && a.Recovery <= 0 && a.DebtTime <= 0 && Alive(uid);

    private void Start(Entity<AstraImplantComponent> implant, ref AstraStartEvent ev)
    {
        var uid = ev.Performer;
        if (ev.Handled || !TryComp<AstraBodyComponent>(uid, out var b) || b.Source != implant.Owner ||
            !TryComp<AstraComponent>(uid, out var a) || !Ready(uid, a))
            return;
        Begin(uid, a, b, false);
        ev.Handled = true;
    }

    private void OnBodyDash(Entity<AstraBodyComponent> body, ref AstraDashEvent ev)
    {
        if (ev.Performer == body.Owner && body.Comp.Source is { } source && !TerminatingOrDeleted(source))
            Dash((source, body.Comp.Config), ref ev);
    }

    private void OnBodyPulse(Entity<AstraBodyComponent> body, ref AstraPulseEvent ev)
    {
        if (ev.Performer == body.Owner && body.Comp.Source is { } source && !TerminatingOrDeleted(source))
            Pulse((source, body.Comp.Config), ref ev);
    }

    private void OnBodyPain(Entity<AstraBodyComponent> body, ref AstraPainEvent ev)
    {
        if (ev.Performer == body.Owner && body.Comp.Source is { } source && !TerminatingOrDeleted(source))
            Pain((source, body.Comp.Config), ref ev);
    }

    private void OnBodyRepair(Entity<AstraBodyComponent> body, ref AstraRepairEvent ev)
    {
        if (ev.Performer == body.Owner && body.Comp.Source is { } source && !TerminatingOrDeleted(source))
            Repair((source, body.Comp.Config), ref ev);
    }

    private void OnBodyOverride(Entity<AstraBodyComponent> body, ref AstraOverrideEvent ev)
    {
        if (ev.Performer == body.Owner && body.Comp.Source is { } source && !TerminatingOrDeleted(source))
            Override((source, body.Comp.Config), ref ev);
    }

    private static readonly string[] Skills = ["AstraDash", "AstraPulse", "AstraPain", "AstraRepair", "AstraOverride"];

    private void Begin(EntityUid uid, AstraComponent a, AstraBodyComponent b, bool auto)
    {
        a.Mode = 1;
        if (!HasComp<StunImmuneComponent>(uid))
            b.GrantedImmunity = EnsureComp<StunImmuneComponent>(uid);
        a.Rage = auto ? 50 : 25;
        a.Heat = auto ? 20 : 0;
        a.Remaining = b.Config.Duration;
        ResetAutoStart(a, b);
        a.Limiter = auto && a.PsychosisIn <= 0 && a.Instability < BloodlustThreshold
            ? AstraLimiterChoice.Automatic
            : AstraLimiterChoice.None;
        a.Dash = a.Repair = a.Pain = a.Pulse = a.Heal = a.Phase = 0;
        a.Spasm = b.Sync = b.Tick = b.HitIdle = b.VentIdle = b.RedTime = b.Earned = b.Rest = 0;
        b.ExtensionsPaid = Extensions(a.Rage);
        a.Blood = 0;
        if (!auto)
            Instability(a, 8);
        if (a.Instability < BloodlustThreshold && a.PsychosisIn <= 0)
            Cue(uid, AstraCue.Start);
        foreach (var skill in Skills)
            if (_actions.AddAction(uid, skill, uid) is { } id)
                b.Actions.Add(id);
        Refresh(uid, a, b);
    }

    private static void Instability(AstraComponent a, int amount)
    {
        a.Instability = Math.Clamp(a.Instability + amount, 0, BloodlustThreshold);
        SchedulePsychosis(a);
        if (a.Stage >= 4)
            a.Heal = 0;
    }

    private void Refresh(EntityUid uid, AstraComponent a, AstraBodyComponent b)
    {
        var old = a.Move;
        if (a.Engaged)
        {
            var i = a.Mode switch { 2 => 5, 3 => 6, _ => Tier(a.Rage) };
            a.Move = b.Config.Movement[i];
            a.Power = b.Config.Damage[i];
            a.Rate = b.Config.Rates[i];
        }
        else
        {
            a.Power = 1;
            (a.Move, a.Rate) = a.Stage switch
            {
                3 => (.95f, .95f),
                4 => (.85f, .85f),
                5 => (.7f, .75f),
                _ => (1f, 1f),
            };
            if (a.Recovery > 0)
            {
                a.Move = Math.Min(.75f, a.Move);
                a.Rate = Math.Min(.8f, a.Rate);
            }
        }
        if (old != a.Move)
            _move.RefreshMovementSpeedModifiers(uid);
        Dirty(uid, a);
    }

    private void Gain(EntityUid uid, AstraComponent a, AstraBodyComponent b, float rage, float heat)
    {
        if (a.Mode != 1)
            return;
        a.Rage = Math.Clamp(a.Rage + rage, 0, 100);
        var paid = Extensions(a.Rage);
        if (paid > b.ExtensionsPaid)
        {
            a.Remaining += 5 * (paid - b.ExtensionsPaid);
            b.ExtensionsPaid = paid;
        }
        a.Heat = Math.Clamp(a.Heat + heat, 0, 100);
        if (a.Heat >= 100 && a.Blood <= 0)
        {
            SpawnAtPosition("EffectSparks", Transform(uid).Coordinates);
            b.NextPuff = 0;
            if (a.Arm)
            {
                a.Mode = 3;
                b.Discharges = 0;
                a.Phase = b.Config.Release;
                a.Rage = 100;
                a.Heal = b.Tick = 0;
                Instability(a, ReleaseInstability);
            }
            else
            {
                a.Mode = 2;
                Cue(uid, AstraCue.Cool);
                a.Phase = CoolingDuration(uid, a, b);
            }
            a.Limiter = AstraLimiterChoice.None;
        }
        Refresh(uid, a, b);
    }

    private void Finish(EntityUid uid, AstraComponent a, AstraBodyComponent b)
    {
        if (!a.Engaged)
            return;
        var release = a.Mode == 3 && a.Phase <= 0;
        ResetAutoStart(a, b);
        b.BloodSeconds = a.BloodHitSeconds = 0;
        a.Mode = 0;
        if (b.GrantedImmunity is { } granted && TryComp<StunImmuneComponent>(uid, out var current)
            && ReferenceEquals(granted, current))
            RemComp<StunImmuneComponent>(uid);
        b.GrantedImmunity = null;
        // A pending transition survives shutdown, including the end of Limiter Release.
        a.Locked |= a.Blood > 0;
        a.Rage = a.Heat = a.Heal = a.Phase = a.Remaining = a.Blood = 0;
        a.Limiter = AstraLimiterChoice.None;
        a.Cooldown = b.Config.Cooldown;
        a.Recovery = b.Config.Post;
        b.DebtTick = 0;
        foreach (var id in b.Actions)
            if (!TerminatingOrDeleted(id))
            {
                _actions.RemoveAction(uid, id);
                QueueDel(id);
            }
        b.Actions.Clear();
        b.AwaitingDamage = false;
        b.Targets.Clear();
        b.Barriers.Clear();
        Refresh(uid, a, b);
        // Release never converts the initial 20% of trauma into an instant hit.
        // Do not carry our own paralysis into the five-second hit window.
        var penalty = a.PsychosisIn > 0 ? Math.Min(8.0, a.PsychosisIn) : 8.0;
        var releaseDuration = TimeSpan.FromSeconds(penalty);
        b.ReleaseDebtResume = release ? _time.CurTime + releaseDuration : TimeSpan.Zero;
        if (!release && a.PsychosisIn <= 0)
            Pay(uid, a, b, .2f);
        if (Alive(uid))
            _threshold.VerifyThresholds(uid);
        a.DebtTime = a.Trauma > 0 ? b.Config.TraumaTime : 0;
        if (release && Alive(uid) && TryComp<StaminaComponent>(uid, out var stamina))
        {
            var duration = releaseDuration;
            stamina.Critical = true;
            stamina.StaminaDamage = stamina.CritThreshold;
            _stun.TryUpdateParalyzeDuration(uid, duration);
            stamina.NextUpdate = _time.CurTime + duration;
            EnsureComp<ActiveStaminaComponent>(uid);
            Dirty(uid, stamina);
            var crit = new StaminaCritEnteredEvent();
            RaiseLocalEvent(uid, ref crit);
        }
        if (CanScheduleAutoStart(uid, a, b))
            b.AutoRollIn = _random.Next(AutoMinSeconds, AutoMaxSeconds + 1);
        Dirty(uid, a);
    }

    private static void ResetAutoStart(AstraComponent a, AstraBodyComponent b)
    {
        b.AutoRollIn = 0;
        b.Strikes = a.Auto = 0;
    }

    private bool CanScheduleAutoStart(EntityUid uid, AstraComponent a, AstraBodyComponent b) =>
        !a.Engaged && a.Installed && b.Source != null && a.Boot <= 0 && !a.Locked &&
        a.Stage >= 4 && a.Instability < BloodlustThreshold && a.PsychosisIn <= 0 && Alive(uid);

    private bool TryPeriodicStart(EntityUid uid, AstraComponent a, AstraBodyComponent b, float dt)
    {
        if (b.AutoRollIn <= 0 && a.Auto <= 0)
            return false;
        if (!CanScheduleAutoStart(uid, a, b))
        {
            ResetAutoStart(a, b);
            Dirty(uid, a);
            return false;
        }

        if (a.Auto > 0)
        {
            a.Auto = Remaining(a.Auto, dt);
            if (a.Auto > 0)
                return false;

            // A successful involuntary roll still bypasses charge and recovery.
            a.Cooldown = a.Recovery = 0;
            Begin(uid, a, b, true);
            return true;
        }

        b.AutoRollIn -= dt;
        if (b.AutoRollIn > .00001)
            return false;

        var chance = Chance(a.Stage, b.Strikes);
        b.Strikes = 0;
        if (_random.Prob(chance))
        {
            b.AutoRollIn = 0;
            a.Auto = 2;
            Dirty(uid, a);
        }
        else
            b.AutoRollIn = _random.Next(AutoMinSeconds, AutoMaxSeconds + 1);
        return false;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<AstraBodyComponent, AstraComponent>();
        while (query.MoveNext(out var uid, out var b, out var a))
        {
            if (Paused(uid) || TerminatingOrDeleted(uid))
                continue;
            if (a.Blood > 0 && !TickBloodlust(uid, a, b, frameTime))
                continue;
            if (a.Blood <= 0 && TickPsychosisDelay(uid, a, b, frameTime))
                continue;
            if (TryPeriodicStart(uid, a, b, frameTime))
                continue;
            // Throttle HUD updates and retain the fraction for the next tick.
            b.Sync += frameTime;
            if (b.Sync < .1f)
                continue;
            var dt = b.Sync;
            b.Sync = 0;
            if (TryComp<MobStateComponent>(uid, out var mob) && mob.CurrentState == MobState.Dead)
            {
                if (a.Boot > 0)
                {
                    a.Boot = 0;
                    Dirty(uid, a);
                }
                Finish(uid, a, b);
                if (a.DebtTime > 0)
                {
                    Pay(uid, a, b, 1);
                    a.DebtTime = 0;
                    Dirty(uid, a);
                }
                ResetAutoStart(a, b);
                continue;
            }
            if (a.Boot > 0)
                BootTick(uid, b, a, dt);
            if (a.Installed && a.Stage >= 3 && a.Boot <= 0 && (b.NextShake -= dt) <= 0)
            {
                b.NextShake = .2f;
                Shake(uid, a.Stage switch { 3 => .25f, 4 => .60f, _ => 1f });
            }
            if (!a.Engaged)
            {
                Idle(uid, a, b, dt);
                continue;
            }
            if ((a.Mode == 2 || a.Heat >= 75) && (b.NextPuff -= dt) <= 0)
            {
                b.NextPuff = a.Mode == 2 ? 1f : 2f;
                SpawnAtPosition("AstraVentPuff", Transform(uid).Coordinates);
            }
            if (a.Mode == 2)
            {
                // Recheck the slot during cooling. Preserve heat when equipment changes.
                var duration = CoolingDuration(uid, a, b);
                var left = duration * a.Heat / 100f;
                a.Phase = left <= dt + .0001f ? 0f : Remaining(left, dt);
                a.Heat = left > 0f ? a.Heat * (a.Phase / left) : 0f;
                if (a.Phase <= 0)
                    a.Mode = 1;
                Refresh(uid, a, b);
                continue;
            }

            dt = Math.Min(dt, a.Mode == 3 ? a.Phase : a.Remaining);
            if (a.Mode == 1)
                Combat(uid, a, b, dt);
            else
            {
                a.Phase = Remaining(a.Phase, dt);
                var elapsed = b.Config.Release - a.Phase;
                var count = (int) (elapsed + .00001f) - b.Discharges;
                if (count > 0)
                {
                    b.Discharges += count;
                    AddDebt(a, b, DirectType(uid, count * b.Config.TraumaRate));
                }
                Dirty(uid, a);
            }
            if (a.Blood <= 0 && (a.Mode == 3 && a.Phase <= 0 || a.Mode == 1 && a.Remaining <= 0))
                Finish(uid, a, b);
        }
    }

    private float CoolingDuration(EntityUid uid, AstraComponent a, AstraBodyComponent b)
    {
        a.Armor = _inventory.TryGetSlotEntity(uid, "outerClothing", out _);
        return Math.Min(a.Armor ? 15f : 10f, b.Config.Cooling);
    }

    private void Combat(EntityUid uid, AstraComponent a, AstraBodyComponent b, float dt)
    {
        var c = b.Config;
        a.Armor = _inventory.TryGetSlotEntity(uid, "outerClothing", out _);
        a.Dash = Remaining(a.Dash, dt);
        a.Pulse = Remaining(a.Pulse, dt);
        a.Pain = Remaining(a.Pain, dt);
        a.Repair = Remaining(a.Repair, dt);
        a.Remaining = a.Blood > 0 ? a.Blood : Remaining(a.Remaining, dt);
        b.HitIdle += dt;
        b.VentIdle += dt;
        var heat = a.Armor ? 2f * c.ArmorHeat : c.IdleHeat;
        if (a.Rage >= 100)
        {
            heat += c.RedHeat;
            b.RedTime += dt;
            while (b.RedTime >= 10)
            {
                b.RedTime -= 10;
                Instability(a, 3);
            }
        }
        if (a.Stage >= 4)
            heat += 2;
        if (a.Heal > 0)
            Heal(uid, a, b, dt);
        var change = heat * dt - Math.Clamp(b.VentIdle - 3, 0, dt) *
            (a.Armor ? c.ArmorVent : c.Vent) * VentFactor(a.Stage);
        var rage = a.Stage >= 4 ? 0 : -5 * Math.Clamp(b.HitIdle - 4, 0, dt);
        foreach (var target in b.Targets)
            if (!Alive(target))
                rage += 20;
        b.Targets.Clear();
        foreach (var target in b.Barriers)
            if (TerminatingOrDeleted(target))
                rage += 5;
        b.Barriers.Clear();
        Gain(uid, a, b, rage, change);
    }

    private void Idle(EntityUid uid, AstraComponent a, AstraBodyComponent b, float dt)
    {
        var syncing = a.Cooldown > 0 || a.Recovery > 0 || a.DebtTime > 0 || a.Auto > 0 || a.Spasm > 0 || a.PsychosisIn > 0;
        a.Cooldown = Remaining(a.Cooldown, dt);
        a.Recovery = Remaining(a.Recovery, dt);
        if (a.DebtTime > 0 && a.PsychosisIn <= 0 && _time.CurTime >= b.ReleaseDebtResume)
        {
            b.DebtTick += dt;
            while (a.DebtTime > 0 && b.DebtTick + .00001f >= Math.Min(1f, a.DebtTime))
            {
                var seconds = Math.Min(1f, a.DebtTime);
                Pay(uid, a, b, seconds / a.DebtTime);
                a.DebtTime = Remaining(a.DebtTime, seconds);
                b.DebtTick = Math.Max(0f, b.DebtTick - seconds);
            }
        }
        if (a.Instability is > 0 and < 50 && (b.Rest += dt) >= 120)
        {
            b.Rest -= 120;
            Instability(a, -4);
            syncing = true;
        }
        if (a.PsychosisIn <= 0 && a.Stage >= 3 && Alive(uid) &&
            (!TryComp<StaminaComponent>(uid, out var s) || !s.Critical))
        {
            if (a.Spasm <= 0)
                a.Spasm = a.Stage switch { 3 => _random.Next(90, 151), 4 => _random.Next(45, 91), _ => _random.Next(20, 46) };
            a.Spasm -= dt;
            if (a.Spasm <= 0)
            {
                a.Spasm = 0;
                _stun.TryKnockdown(uid, TimeSpan.FromSeconds(a.Stage - 2));
                _stamina.TakeStaminaDamage(uid, 10 + 15 * (a.Stage - 3));
                _popup.PopupEntity(Loc.GetString("astra-spasm"), uid);
            }
            syncing = true;
        }
        if (syncing)
            Refresh(uid, a, b);
    }
}

