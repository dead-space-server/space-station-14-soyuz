using Content.Shared.Prototypes;
using Content.Shared.Movement.Systems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.Berserk;

public sealed partial class SharedAstraSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _protos = default!;
    [Dependency] private IComponentFactory _factory = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AstraComponent, RefreshMovementSpeedModifiersEvent>(Move);
        SubscribeLocalEvent<MeleeWeaponComponent, GetMeleeDamageEvent>(WeaponDamage);
        SubscribeLocalEvent<AstraComponent, GetMeleeAttackRateEvent>(Rate);
        SubscribeLocalEvent<AstraComponent, ThrowAttemptEvent>(Throw);
        SubscribeLocalEvent<GunComponent, ShotAttemptedEvent>(Shoot);
        SubscribeLocalEvent<AstraComponent, ShotAttemptedEvent>(BlockShooter);
        SubscribeLocalEvent<AstraComponent, KnockDownAttemptEvent>(Fall);
        SubscribeLocalEvent<AstraComponent, BeforeStatusEffectAddedEvent>(Status);
        SubscribeLocalEvent<AstraComponent, Content.Shared.StatusEffect.BeforeOldStatusEffectAddedEvent>(Legacy);
    }

    private void Move(Entity<AstraComponent> ent, ref RefreshMovementSpeedModifiersEvent ev) =>
        ev.ModifySpeed(ent.Comp.Move);

    private void WeaponDamage(Entity<MeleeWeaponComponent> weapon, ref GetMeleeDamageEvent ev)
    {
        if (TryComp<AstraComponent>(ev.User, out var a) && a.Engaged)
            ev.Damage *= a.Power;
    }

    // Soyuz forwards the attack rate query to the wielder for held weapons.
    private void Rate(Entity<AstraComponent> ent, ref GetMeleeAttackRateEvent ev)
    {
        if (ev.User == ent.Owner)
            ev.Multipliers *= ent.Comp.Rate;
    }

    private void Throw(Entity<AstraComponent> ent, ref ThrowAttemptEvent ev)
    {
        if (ent.Comp.Engaged)
            ev.Cancel();
    }

    private void Shoot(Entity<GunComponent> ent, ref ShotAttemptedEvent ev)
    {
        if (TryComp<AstraComponent>(ev.User, out var a) && a.Engaged)
            ev.Cancel();
    }

    private void BlockShooter(Entity<AstraComponent> ent, ref ShotAttemptedEvent ev)
    {
        if (ent.Owner == ev.User && ent.Comp.Engaged)
            ev.Cancel();
    }

    private void Fall(Entity<AstraComponent> ent, ref KnockDownAttemptEvent ev)
    {
        if (ent.Comp.Engaged)
            ev.Cancelled = true;
    }

    private void Legacy(Entity<AstraComponent> ent, ref Content.Shared.StatusEffect.BeforeOldStatusEffectAddedEvent ev)
    {
        if (ent.Comp.Engaged && (ev.EffectKey == "Stun" || ev.EffectKey == "Knockdown" || ev.EffectKey == "Paralyze"))
            ev.Cancelled = true;
    }

    private void Status(Entity<AstraComponent> ent, ref BeforeStatusEffectAddedEvent ev)
    {
        if (ent.Comp.Engaged && _protos.TryIndex<EntityPrototype>(ev.Effect, out var proto)
            && (proto.HasComponent<StunnedStatusEffectComponent>(_factory)
                || proto.HasComponent<KnockdownStatusEffectComponent>(_factory)))
            ev.Cancelled = true;
    }
}
