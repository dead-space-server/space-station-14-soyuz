using System.Numerics;
using Content.Server.DeadSpace._Soyuz.MilitiaOperations; // DS14-Soyuz
using Content.Server.NPC.Components;
using Content.Shared.Prototypes;
using Content.Shared.CombatMode;
using Content.Shared.Interaction;
using Content.Shared.Physics;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.NPC.Systems;

public sealed partial class NPCCombatSystem
{
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private RotateToFaceSystem _rotate = default!;

    private EntityQuery<CombatModeComponent> _combatQuery;
    private EntityQuery<NPCSteeringComponent> _steeringQuery;
    private EntityQuery<RechargeBasicEntityAmmoComponent> _rechargeQuery;
    private EntityQuery<PhysicsComponent> _physicsQuery;
    private EntityQuery<TransformComponent> _xformQuery;

    private const float FallbackProjectileLeadSpeed = 20f;

    /// <summary>
    /// Cooldown on raycasting to check LOS.
    /// </summary>
    public const float UnoccludedCooldown = 0.2f;

    private void InitializeRanged()
    {
        _combatQuery = GetEntityQuery<CombatModeComponent>();
        _physicsQuery = GetEntityQuery<PhysicsComponent>();
        _rechargeQuery = GetEntityQuery<RechargeBasicEntityAmmoComponent>();
        _steeringQuery = GetEntityQuery<NPCSteeringComponent>();
        _xformQuery = GetEntityQuery<TransformComponent>();

        SubscribeLocalEvent<NPCRangedCombatComponent, ComponentStartup>(OnRangedStartup);
        SubscribeLocalEvent<NPCRangedCombatComponent, ComponentShutdown>(OnRangedShutdown);
    }

    private void OnRangedStartup(EntityUid uid, NPCRangedCombatComponent component, ComponentStartup args)
    {
        if (TryComp<CombatModeComponent>(uid, out var combat))
        {
            _combat.SetInCombatMode(uid, true, combat);
        }
        else
        {
            component.Status = CombatStatus.Unspecified;
        }
    }

    private void OnRangedShutdown(EntityUid uid, NPCRangedCombatComponent component, ComponentShutdown args)
    {
        if (TryComp<CombatModeComponent>(uid, out var combat))
        {
            _combat.SetInCombatMode(uid, false, combat);
        }
    }

    private void UpdateRanged(float frameTime)
    {
        var query = EntityQueryEnumerator<NPCRangedCombatComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (comp.Status == CombatStatus.Unspecified)
                continue;

            // DS14-Soyuz-start
            if (IsInactiveMechTarget(comp.Target))
            {
                comp.Status = CombatStatus.TargetUnreachable;
                comp.ShootAccumulator = 0f;
                continue;
            }
            // DS14-Soyuz-end

            // DS14-Soyuz-start: militia validates every shot independently of its movement path.
            if (_steeringQuery.TryGetComponent(uid, out var steering) && steering.Status == SteeringStatus.NoPath &&
                !HasComp<MilitiaOperationActorComponent>(uid))
            {
                comp.Status = CombatStatus.TargetUnreachable;
                comp.ShootAccumulator = 0f;
                continue;
            }
            // DS14-Soyuz-end

            if (!_xformQuery.TryGetComponent(comp.Target, out var targetXform) ||
                !_physicsQuery.TryGetComponent(comp.Target, out var targetBody))
            {
                comp.Status = CombatStatus.TargetUnreachable;
                comp.ShootAccumulator = 0f;
                continue;
            }

            if (targetXform.MapID != xform.MapID)
            {
                comp.Status = CombatStatus.TargetUnreachable;
                comp.ShootAccumulator = 0f;
                continue;
            }

            if (_combatQuery.TryGetComponent(uid, out var combatMode))
            {
                _combat.SetInCombatMode(uid, true, combatMode);
            }

            if (!_gun.TryGetGun(uid, out var gun))
            {
                comp.Status = CombatStatus.NoWeapon;
                comp.ShootAccumulator = 0f;
                continue;
            }

            var ammoEv = new GetAmmoCountEvent();
            RaiseLocalEvent(gun, ref ammoEv);

            if (ammoEv.Count == 0)
            {
                // Recharging then?
                if (_rechargeQuery.HasComponent(gun))
                {
                    continue;
                }

                comp.Status = CombatStatus.Unspecified;
                comp.ShootAccumulator = 0f;
                continue;
            }

            comp.LOSAccumulator -= frameTime;

            var worldPos = _transform.GetWorldPosition(xform);
            var targetPos = _transform.GetWorldPosition(targetXform);

            // We'll work out the projected spot of the target and shoot there instead of where they are.
            var distance = (targetPos - worldPos).Length();
            var oldInLos = comp.TargetInLOS;

            // TODO: Should be doing these raycasts in parallel
            // Ideally we'd have 2 steps, 1. to go over the normal details for shooting and then 2. to handle beep / rotate / shoot
            if (comp.LOSAccumulator < 0f)
            {
                comp.LOSAccumulator += UnoccludedCooldown;

                // For consistency with NPC steering.
                var collisionGroup = comp.UseOpaqueForLOSChecks ? CollisionGroup.Opaque : (CollisionGroup.Impassable | CollisionGroup.InteractImpassable);
                comp.TargetInLOS = _interaction.InRangeUnobstructed(uid, comp.Target, distance + 0.1f, collisionGroup);
            }

            if (!comp.TargetInLOS)
            {
                comp.ShootAccumulator = 0f;
                comp.Status = CombatStatus.NotInSight;

                if (TryComp(uid, out steering))
                {
                    steering.ForceMove = true;
                }

                continue;
            }

            if (!oldInLos && comp.SoundTargetInLOS != null)
            {
                _audio.PlayPvs(comp.SoundTargetInLOS, uid);
            }

            comp.ShootAccumulator += frameTime;

            // DS14-Soyuz-start: remember partial aim only for the current militia target and weapon.
            if (TryComp<MilitiaOperationActorComponent>(uid, out var actor) &&
                actor.RecentRangedAim.Target == comp.Target && actor.RecentRangedAim.Weapon == gun.Owner)
            {
                var now = _timing.CurTime;
                ref var memory = ref actor.RecentRangedAim;
                if (!oldInLos && memory.Until > now)
                    comp.ShootAccumulator += memory.Elapsed;

                memory.Elapsed = MathF.Min(comp.ShootAccumulator, MilitiaOperationSystem.MaximumRememberedAim);
                memory.Until = now + MilitiaOperationSystem.RecentContactDuration;
            }
            // DS14-Soyuz-end

            if (comp.ShootAccumulator < comp.ShootDelay)
            {
                continue;
            }

            // DS14-Soyuz-start
            var targetSpot = GetRangedTargetSpot(gun, targetPos, targetBody.LinearVelocity, distance);
            if (targetSpot != targetPos && actor != null &&
                AimDirectlyAtErraticTarget(actor, comp.Target, targetXform.Coordinates))
                targetSpot = targetPos;
            // DS14-Soyuz-end

            // If we have a max rotation speed then do that.
            var goalRotation = (targetSpot - worldPos).ToWorldAngle();
            var rotationSpeed = comp.RotationSpeed;

            if (!_rotate.TryRotateTo(uid, goalRotation, frameTime, comp.AccuracyThreshold, rotationSpeed?.Theta ?? double.MaxValue, xform))
            {
                continue;
            }

            // TODO: LOS
            // TODO: Ammo checks
            // TODO: Burst fire
            // TODO: Cycling
            // Max rotation speed

            // TODO: Check if we can face

            if (!Enabled || !_gun.CanShoot(gun))
                continue;

            // DS14-Soyuz-start
            var burstActor = comp.HoldAutomaticTrigger && actor is { UsesFireBursts: true } && gun.Owner == actor.PrimaryWeapon
                ? actor : null;
            if (burstActor != null && !burstActor.FireBurst.CanFire(distance, _timing.CurTime))
                continue;
            // DS14-Soyuz-end

            EntityCoordinates targetCordinates;

            if (_map.TryFindGridAt(xform.MapID, targetSpot, out var gridUid, out var mapGrid))
            {
                targetCordinates = new EntityCoordinates(gridUid, _map.WorldToLocal(gridUid, mapGrid, targetSpot));
            }
            else
            {
                targetCordinates = new EntityCoordinates(xform.MapUid!.Value, targetSpot);
            }

            comp.Status = CombatStatus.Normal;

            // DS14-Soyuz-start
            var previousShots = gun.Comp.ShotCounter;
            if (_gun.AttemptShoot(uid, gun, targetCordinates, comp.Target, holdTrigger: comp.HoldAutomaticTrigger) &&
                burstActor != null &&
                burstActor.FireBurst.RecordShots(distance, gun.Comp.ShotCounter - previousShots, _timing.CurTime, _random))
                _gun.StopExecutionShooting(gun);
            // DS14-Soyuz-end
        }
    }

    private Vector2 GetRangedTargetSpot(Entity<GunComponent> gun, Vector2 targetPos, Vector2 targetVelocity, float distance)
    {
        if (UsesHitscanAmmo(gun))
            return targetPos;

        var projectileSpeed = gun.Comp.ProjectileSpeedModified > 0f
            ? gun.Comp.ProjectileSpeedModified
            : FallbackProjectileLeadSpeed;

        return targetPos + targetVelocity * distance / projectileSpeed;
    }

    // DS14-Soyuz-start
    private bool AimDirectlyAtErraticTarget(MilitiaOperationActorComponent actor, EntityUid target, EntityCoordinates position)
    {
        var now = _timing.CurTime;
        ref var aim = ref actor.RangedAim;
        if (aim.Target != target || aim.Position.EntityId != position.EntityId)
        {
            aim = (target, position, now, Vector2.Zero, TimeSpan.Zero);
            return false;
        }

        // Tiny steps can report normal walking velocity despite nearly zero displacement.
        var movement = position.Position - aim.Position.Position;
        var minimumMovement = (float) (now - aim.SampledAt).TotalSeconds * 0.5f;
        aim.Position = position;
        aim.SampledAt = now;
        if (movement.LengthSquared() <= minimumMovement * minimumMovement)
            return true;

        if (Vector2.Dot(aim.LastMovement, movement) < 0f)
            aim.DirectUntil = now + TimeSpan.FromSeconds(0.35);

        aim.LastMovement = movement;
        return aim.DirectUntil > now;
    }
    // DS14-Soyuz-end

    private bool UsesHitscanAmmo(Entity<GunComponent> gun)
    {
        if (TryGetNextHitscanAmmo(gun, out var hitscan)) return hitscan; // DS14-Soyuz
        if (TryComp<BatteryAmmoProviderComponent>(gun.Owner, out var battery))
            return IsHitscanAmmoPrototype(battery.Prototype);

        if (TryComp<BasicEntityAmmoProviderComponent>(gun.Owner, out var basic))
            return IsHitscanAmmoPrototype(basic.Proto);

        if (TryComp<BallisticAmmoProviderComponent>(gun.Owner, out var ballistic))
            return BallisticProviderUsesHitscanAmmo(ballistic);

        return false;
    }

    private bool BallisticProviderUsesHitscanAmmo(BallisticAmmoProviderComponent ballistic)
    {
        if (ballistic.Entities.Count > 0)
            return IsHitscanAmmoEntity(ballistic.Entities[^1]);

        return ballistic.UnspawnedCount > 0 && IsHitscanAmmoPrototype(ballistic.Proto);
    }

    private bool IsHitscanAmmoEntity(EntityUid ammo)
    {
        if (HasComp<HitscanAmmoComponent>(ammo))
            return true;

        return TryComp<CartridgeAmmoComponent>(ammo, out var cartridge) &&
               IsHitscanAmmoPrototype(cartridge.Prototype);
    }

    private bool IsHitscanAmmoPrototype(string? protoId, int depth = 0)
    {
        if (depth > 8 ||
            string.IsNullOrEmpty(protoId) ||
            !_prototype.TryIndex<EntityPrototype>(protoId, out var prototype))
        {
            return false;
        }

        if (prototype.HasComponent<HitscanAmmoComponent>(_componentFactory))
            return true;

        return prototype.TryGetComponent<CartridgeAmmoComponent>(out var cartridge, _componentFactory) &&
               IsHitscanAmmoPrototype(cartridge.Prototype, depth + 1);
    }

    private Vector2 GetRangedTargetSpot(Entity<GunComponent> gun, Vector2 targetPos, Vector2 targetVelocity, float distance)
    {
        if (UsesHitscanAmmo(gun))
            return targetPos;

        var projectileSpeed = gun.Comp.ProjectileSpeedModified > 0f
            ? gun.Comp.ProjectileSpeedModified
            : FallbackProjectileLeadSpeed;

        return targetPos + targetVelocity * distance / projectileSpeed;
    }

    private bool UsesHitscanAmmo(Entity<GunComponent> gun)
    {
        if (TryComp<BatteryAmmoProviderComponent>(gun.Owner, out var battery))
            return IsHitscanAmmoPrototype(battery.Prototype);

        if (TryComp<BasicEntityAmmoProviderComponent>(gun.Owner, out var basic))
            return IsHitscanAmmoPrototype(basic.Proto);

        if (TryComp<BallisticAmmoProviderComponent>(gun.Owner, out var ballistic))
            return BallisticProviderUsesHitscanAmmo(ballistic);

        return false;
    }

    private bool BallisticProviderUsesHitscanAmmo(BallisticAmmoProviderComponent ballistic)
    {
        if (ballistic.Entities.Count > 0)
            return IsHitscanAmmoEntity(ballistic.Entities[^1]);

        return ballistic.UnspawnedCount > 0 && IsHitscanAmmoPrototype(ballistic.Proto);
    }

    private bool IsHitscanAmmoEntity(EntityUid ammo)
    {
        if (HasComp<HitscanAmmoComponent>(ammo))
            return true;

        return TryComp<CartridgeAmmoComponent>(ammo, out var cartridge) &&
               IsHitscanAmmoPrototype(cartridge.Prototype);
    }

    private bool IsHitscanAmmoPrototype(string? protoId, int depth = 0)
    {
        if (depth > 8 ||
            string.IsNullOrEmpty(protoId) ||
            !_prototype.TryIndex<EntityPrototype>(protoId, out var prototype))
        {
            return false;
        }

        if (prototype.HasComponent<HitscanAmmoComponent>(_componentFactory))
            return true;

        return prototype.TryGetComponent<CartridgeAmmoComponent>(out var cartridge, _componentFactory) &&
               IsHitscanAmmoPrototype(cartridge.Prototype, depth + 1);
    }
}
