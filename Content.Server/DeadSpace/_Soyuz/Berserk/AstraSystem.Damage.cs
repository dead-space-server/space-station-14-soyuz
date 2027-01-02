using System.Linq;
using Content.Shared.Weapons.Melee.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DeadSpace._Soyuz.Berserk;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Server.DeadSpace._Soyuz.Berserk;

public sealed partial class AstraSystem
{
    private const int AstraDamageCap = 79;
    private const float AstraTraumaFraction = .5f;

    private void Swing(Entity<AstraBodyComponent> ent, ref MeleeAttackEvent args)
    {
        if (Comp<AstraComponent>(ent).Mode == 1)
            ent.Comp.VentIdle = 0;
    }

    // AttemptMeleeEvent runs before both light and heavy hit resolution.
    private void PrepareAstraHit(Entity<MeleeWeaponComponent> weapon, ref AttemptMeleeEvent args)
    {
        if (!args.Cancelled && !TerminatingOrDeleted(weapon.Owner))
            EnsureComp<AstraMeleeTrackerComponent>(weapon.Owner);
    }

    // MeleeHitEvent is raised on the weapon (or the bare-handed attacker).
    private void OnWeaponHit(Entity<AstraMeleeTrackerComponent> weapon, ref MeleeHitEvent args)
    {
        if (args.Handled || !TryComp<AstraBodyComponent>(args.User, out var b) ||
            !TryComp<AstraComponent>(args.User, out var a) || !a.Installed || (!a.Vision && a.Mode != 1))
            return;

        var uid = args.User;
        var hit = false;
        foreach (var target in args.HitEntities)
        {
            if (target == uid || TerminatingOrDeleted(target))
                continue;
            if (!HasComp<MobStateComponent>(target))
            {
                if (MetaData(target).EntityPrototype is { } p && b.Config.Barriers.Contains(p.ID)
                    && !b.Barriers.Contains(target))
                    b.Barriers.Add(target);
                continue;
            }
            if (!Alive(target))
                continue;
            hit = true;
            if (!b.Targets.Contains(target))
                b.Targets.Add(target);
        }

        if (!hit)
            return;
        if (b.BloodSeconds > 0)
            a.BloodHitSeconds = BloodHitWindow;
        b.HitIdle = b.VentIdle = 0;
        Gain(uid, a, b, b.Config.HitRage, b.Config.HitHeat);
        Dirty(uid, a);
    }

    // ChangeDamage raises BeforeDamageChangedEvent even when resistance checks are skipped.
    private void BeforeIncoming(Entity<AstraBodyComponent> ent, ref BeforeDamageChangedEvent ev)
    {
        ent.Comp.AwaitingDamage = !ent.Comp.Internal;
    }

    private void AfterIncoming(Entity<AstraBodyComponent> ent, ref DamageChangedEvent ev)
    {
        var (uid, b) = ent;
        var bypass = b.AwaitingDamage;
        b.AwaitingDamage = false;
        if (b.Internal || ev.DamageDelta is not { } delta || !ev.DamageIncreased ||
            !TryComp<AstraComponent>(uid, out var a) || !a.Engaged)
            return;

        // Also catch ignoreResistances hits and post-modifier amplification before mob thresholds.
        var excess = ev.Damageable.TotalDamage - FixedPoint2.New(AstraDamageCap);
        var coolingBypass = bypass && a.Mode == 2;
        var correction = new DamageSpecifier();
        var deferred = new DamageSpecifier();
        var retained = 0f;
        var amount = 0f;
        // Account for deferred damage before trimming a mixed hit to the cap.
        if (coolingBypass)
        {
            foreach (var (type, value) in delta.DamageDict)
            {
                if (value <= 0 || b.Config.Exclude.Contains(type))
                    continue;
                var part = value * AstraTraumaFraction;
                deferred.DamageDict[type] = part;
                excess -= part;
            }
        }
        foreach (var (type, value) in delta.DamageDict)
        {
            if (value <= 0)
                continue;
            var eligible = !b.Config.Exclude.Contains(type);
            var held = deferred.DamageDict.GetValueOrDefault(type);
            var trim = excess > 0 ? FixedPoint2.Min(value - held, excess) : FixedPoint2.Zero;
            if (eligible)
            {
                amount += value.Float();
                retained += (value - held - trim).Float();
            }
            if (trim + held <= 0)
                continue;
            correction.DamageDict[type] = -(trim + held);
            if (!coolingBypass || !eligible)
                deferred.DamageDict[type] = trim * AstraTraumaFraction;
            excess -= trim;
        }

        if (!correction.Empty)
        {
            Internal(uid, b, correction);
            AddDebt(a, b, deferred);
            Dirty(uid, a);
        }
        if (coolingBypass && amount > 0 && ev.Origin != uid)
            ExtendCooling(uid, a, b, amount);
        if (bypass && a.Mode == 1 && amount > 0)
            IncomingGain(uid, a, b, ev.Origin, amount, retained * b.Config.IncomingHeat);
    }

    private void ExtendCooling(EntityUid uid, AstraComponent a, AstraBodyComponent b, float damage)
    {
        var duration = CoolingDuration(uid, a, b);
        if (duration <= 0f || a.Phase <= 0f || damage <= 0f)
            return;
        // Incoming damage is measured after resistance, before implant deferral.
        // Heat is the source of truth even if the slot changed between two combat ticks.
        var left = duration * a.Heat / 100f;
        a.Phase = Math.Min(duration, left + damage * .01f);
        a.Heat = Math.Clamp(100f * a.Phase / duration, 0f, 100f);
        Dirty(uid, a);
    }

    private void IncomingGain(EntityUid uid, AstraComponent a, AstraBodyComponent b,
        EntityUid? origin, float amount, float heat)
    {
        var external = origin != uid;
        if (external)
            b.HitIdle = b.VentIdle = 0;
        Gain(uid, a, b, external ? amount * b.Config.IncomingRage : 0f, heat);
    }

    private void Intercept(Entity<AstraBodyComponent> ent, ref DamageModifyEvent ev)
    {
        var (uid, b) = ent;
        b.AwaitingDamage = false; // Normal path, no second award on DamageChangedEvent.
        if (b.Internal || !TryComp<AstraComponent>(uid, out var a) || (!a.Installed && a.Blood <= 0) ||
            !TryComp<DamageableComponent>(uid, out var health))
            return;

        if (!a.Engaged && (b.AutoRollIn <= 0 || a.Stage < 4 || a.PsychosisIn > 0 ||
                           ev.Origin == null || ev.Origin == uid || !Ready(uid, a)))
            return;

        var c = b.Config;
        var eligible = new DamageSpecifier();
        foreach (var (type, value) in ev.Damage.DamageDict)
            if (value > 0 && !c.Exclude.Contains(type) && health.Damage.DamageDict.ContainsKey(type))
                eligible.DamageDict[type] = value;
        var amount = eligible.GetTotal().Float();
        if (!a.Engaged)
        {
            // At most five percentage points on the next roll, never an immediate activation.
            b.Strikes = Math.Min(50f, b.Strikes + amount);
            return;
        }

        // Normal combat keeps the 25% immediate / 50% deferred split.
        // Cooling defers half. Excluded types only use the cap.
        var split = new DamageSpecifier(ev.Damage);
        var budget = FixedPoint2.New(AstraDamageCap) - health.TotalDamage;
        if (budget < 0)
            budget = FixedPoint2.Zero;
        var overflow = 0f;

        var debt = new DamageSpecifier();
        foreach (var (type, value) in ev.Damage.DamageDict)
        {
            if (value <= 0 || !health.Damage.DamageDict.ContainsKey(type))
                continue;
            if (a.Mode == 2 && eligible.DamageDict.ContainsKey(type))
            {
                var deferred = value * AstraTraumaFraction;
                var immediate = FixedPoint2.Min(value - deferred, budget);
                split.DamageDict[type] = immediate;
                debt.DamageDict[type] = deferred;
                budget -= immediate;
                continue;
            }
            if (!eligible.DamageDict.ContainsKey(type))
            {
                var kept = FixedPoint2.Min(value, budget);
                split.DamageDict[type] = kept;
                if (value > kept)
                    debt.DamageDict[type] = (value - kept) * AstraTraumaFraction;
                budget -= kept;
                continue;
            }
            var regular = FixedPoint2.Min(value, budget * 4);
            var instant = FixedPoint2.Min(budget, regular * .25f);
            split.DamageDict[type] = instant;
            budget -= instant;
            overflow += (value - regular).Float();
            // Regular and excess portions both use the same resistance, once per type.
            debt.DamageDict[type] = value * AstraTraumaFraction;
        }
        ev.Damage = split;
        if (!debt.Empty)
            AddDebt(a, b, debt);
        if (a.Mode == 2 && amount > 0 && ev.Origin != uid)
            ExtendCooling(uid, a, b, amount);
        else if (a.Mode == 1 && amount > 0)
            IncomingGain(uid, a, b, ev.Origin, amount,
                Math.Max(0f, amount - overflow) * c.IncomingHeat);
        else
            Dirty(uid, a);
    }

    private static void AddDebt(AstraComponent a, AstraBodyComponent b, DamageSpecifier part)
    {
        b.Debt += part;
        a.Trauma = b.Debt.GetTotal().Float();
        b.Earned += part.GetTotal().Float();
        while (b.Earned >= 200)
        {
            Instability(a, 8);
            b.Earned -= 200;
        }
    }

    private DamageSpecifier DirectType(EntityUid uid, float amount)
    {
        var result = new DamageSpecifier();
        if (TryComp<DamageableComponent>(uid, out var health))
        {
            var types = health.Damage.DamageDict;
            var key = types.ContainsKey("Blunt") ? "Blunt" : types.Keys.FirstOrDefault();
            if (key != null)
                result.DamageDict[key] = amount;
        }
        return result;
    }

    private void Internal(EntityUid uid, AstraBodyComponent b, DamageSpecifier part)
    {
        if (part.Empty || TerminatingOrDeleted(uid))
            return;
        b.Internal = true;
        try
        {
            _damage.ChangeDamage(uid, part, ignoreResistances: true, interruptsDoAfters: false, ignoreGlobalModifiers: true);
        }
        finally
        {
            b.Internal = false;
        }
    }

    private void Pay(EntityUid uid, AstraComponent a, AstraBodyComponent b, float fraction)
    {
        if (a.Trauma <= 0)
            return;
        var due = fraction >= 1 ? b.Debt : b.Debt * fraction;
        b.Debt = fraction >= 1 ? new DamageSpecifier() : b.Debt - due;
        a.Trauma = b.Debt.GetTotal().Float();
        Internal(uid, b, due);
    }

    private static DamageSpecifier TakeTrauma(AstraComponent a, AstraBodyComponent b, FixedPoint2 limit)
    {
        var due = new DamageSpecifier();
        var total = b.Debt.GetTotal();
        if (total <= 0 || limit <= 0)
            return due;

        var left = FixedPoint2.Min(limit, total);
        foreach (var (type, amount) in b.Debt.DamageDict)
        {
            if (amount <= 0)
                continue;
            var value = amount >= total ? left :
                FixedPoint2.Min(left, FixedPoint2.Min(amount, FixedPoint2.New(left.Float() * amount.Float() / total.Float())));
            if (value > 0)
                due.DamageDict[type] = value;
            total -= amount;
            left -= value;
            if (left <= 0)
                break;
        }
        b.Debt -= due;
        a.Trauma = b.Debt.GetTotal().Float();
        return due;
    }

    private void Heal(EntityUid uid, AstraComponent a, AstraBodyComponent b, float dt)
    {
        a.Heal = AstraRules.Remaining(a.Heal, dt);
        b.Tick += dt;
        while (b.Tick >= 1 || a.Heal == 0 && b.HealTicks < 5)
        {
            if (b.HealTicks >= 5)
                break;
            b.Tick -= 1;
            b.HealTicks++;
            TakeTrauma(a, b, FixedPoint2.New(6));
            var parts = new DamageSpecifier();
            var remain = FixedPoint2.New(6);
            var damage = Comp<DamageableComponent>(uid).Damage;
            foreach (var type in Treatable)
            {
                var value = FixedPoint2.Min(damage.DamageDict.GetValueOrDefault(type), remain);
                if (value <= 0)
                    continue;
                parts.DamageDict[type] = -value;
                remain -= value;
            }
            Internal(uid, b, parts);
        }
    }

    private static readonly string[] Treatable = ["Blunt", "Slash", "Piercing", "Heat", "Shock", "Cold"];
}

