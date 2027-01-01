// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;

[RegisterComponent]
public sealed partial class FleetBatteryComponent : Component
{
    [DataField(required: true)] public EntProtoId ShotEffect;

    // The railgun has a separate single-round feed. The ion cannon uses BatteryAmmoProvider.
    [DataField] public float RailCost;
}

[RegisterComponent]
public sealed partial class FleetRoundComponent : Component
{
    [DataField(required: true)] public FleetRoundKind Kind;
}

public enum FleetRoundKind : byte { Breach, Pulse, Rocket }

[RegisterComponent]
public sealed partial class FleetBreachComponent : Component
{
    public TimeSpan Expires;
}

public sealed partial class FleetBatterySystem : EntitySystem
{
    [Dependency] private SharedGunSystem _guns = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private SharedEmpSystem _emp = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _time = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FleetBatteryComponent, InteractHandEvent>(Fire);
        SubscribeLocalEvent<FleetBatteryComponent, ShotAttemptedEvent>(CheckPower);
        SubscribeLocalEvent<FleetBatteryComponent, ExaminedEvent>(Examine);
        SubscribeLocalEvent<FleetRoundComponent, ProjectileShotEvent>(Launch);
        SubscribeLocalEvent<FleetRoundComponent, ProjectileHitEvent>(Impact);
    }

    private void Fire(Entity<FleetBatteryComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !Transform(ent).Anchored || !TryComp<GunComponent>(ent, out var gun))
            return;

        args.Handled = true;
        _guns.AttemptShoot((ent, gun));
    }

    private void Examine(Entity<FleetBatteryComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var charge = new GetChargeEvent();
        RaiseLocalEvent(ent.Owner, ref charge);
        if (charge.MaxCharge <= 0)
            return;

        args.PushMarkup(Loc.GetString("fleet-gun-charge",
            ("current", MathF.Floor(charge.CurrentCharge / 1000f) / 1000f),
            ("max", charge.MaxCharge / 1000000f)));
        if (ent.Comp.RailCost > 0)
            args.PushMarkup(Loc.GetString("fleet-gun-reserve", ("shots", (int)(charge.CurrentCharge / ent.Comp.RailCost))));
    }

    private void CheckPower(Entity<FleetBatteryComponent> ent, ref ShotAttemptedEvent args)
    {
        if (!Transform(ent).Anchored ||
            ent.Comp.RailCost > 0 && _battery.GetCharge(ent.Owner) < ent.Comp.RailCost)
            args.Cancel();
    }

    private void Launch(Entity<FleetRoundComponent> ent, ref ProjectileShotEvent args)
    {
        if (Comp<ProjectileComponent>(ent).Weapon is not { } gun ||
            !TryComp<FleetBatteryComponent>(gun, out var battery))
            return;

        // ShotAttemptedEvent may run twice or be cancelled. Only a launched slug costs energy.
        if (battery.RailCost > 0)
            _battery.UseCharge(gun, battery.RailCost);

        var offset = Vector2.Zero;
        if (ent.Comp.Kind == FleetRoundKind.Rocket)
        {
            // BallisticAmmoProvider removes the last loaded round first. Match the four RSI rails.
            var x = _guns.GetAmmoCount(gun) switch { 0 => -28, 1 => 28, 2 => -15, _ => 15 };
            offset = new Vector2(x / 32f, 0);
            var mount = Transform(gun);
            _transform.SetCoordinates(ent.Owner, mount.Coordinates.Offset(mount.LocalRotation.RotateVec(offset)));
        }

        SpawnAttachedTo(battery.ShotEffect, new EntityCoordinates(gun, offset));
    }

    private void Impact(Entity<FleetRoundComponent> ent, ref ProjectileHitEvent args)
    {
        var target = args.Target;
        if (TerminatingOrDeleted(target))
            return;

        switch (ent.Comp.Kind)
        {
            case FleetRoundKind.Breach:
                if (!Transform(target).Anchored)
                    return;
                // The first hit primes a stationary target. A second hit in the window consumes the mark.
                var mark = EnsureComp<FleetBreachComponent>(target);
                if (_time.CurTime < mark.Expires)
                {
                    mark.Expires = TimeSpan.Zero;
                    args.Damage *= 4;
                }
                else
                    mark.Expires = _time.CurTime + TimeSpan.FromSeconds(4);
                break;
            case FleetRoundKind.Pulse:
                _emp.EmpPulse(_transform.GetMapCoordinates(ent.Owner), 5f, 1500, TimeSpan.FromSeconds(4), args.Shooter);
                if (TryComp<FleetHullComponent>(target, out var hull) && hull.Engine)
                {
                    hull.Isolated = true;
                    Dirty(target, hull);
                }
                break;
        }
    }
}
