using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.Berserk;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Throwing;
using Robust.Shared.Map;

namespace Content.Server.DeadSpace._Soyuz.Berserk;

public sealed partial class AstraSystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    private bool CanUse(EntityUid uid, EntityUid item, int skill, [NotNullWhen(true)] out AstraComponent? a)
    {
        if (!TryComp(uid, out a) ||
            !TryComp<AstraBodyComponent>(uid, out var b) || b.Source != item)
            return false;
        if (skill == 4)
            return AstraRules.CanToggleLimiter(a, Alive(uid));
        if (a.Mode != 1 || !Alive(uid) || a.Rage < b.Config.Costs[skill])
            return false;
        return skill switch
        {
            0 => a.Dash <= 0,
            1 => a.Pulse <= 0,
            2 => a.Pain <= 0 && a.Trauma >= 70,
            3 => a.Repair <= 0 && a.Rage >= 75 && a.Stage < 4,
            _ => false,
        };
    }

    private void Spend(EntityUid uid, AstraComponent a, int skill)
    {
        var b = Comp<AstraBodyComponent>(uid);
        var delay = skill == 3 ? 7.5f : b.Config.Delays[skill];
        switch (skill)
        {
            case 0: a.Dash = delay; break;
            case 1: a.Pulse = delay; break;
            case 2:
                a.Pain = delay;
                Instability(a, -8);
                break;
            case 3:
                a.Repair = delay;
                a.Heal = 5;
                b.Tick = b.HealTicks = 0;
                break;
        }
        Gain(uid, a, b, (skill == 2 ? 35 : 0) - b.Config.Costs[skill], b.Config.HeatCosts[skill]);
    }

    private void Override(Entity<AstraImplantComponent> implant, ref AstraOverrideEvent ev)
    {
        if (ev.Handled || !CanUse(ev.Performer, implant, 4, out var a))
            return;
        a.Limiter = a.Arm ? AstraLimiterChoice.None : AstraLimiterChoice.Manual;
        Dirty(ev.Performer, a);
        ev.Handled = true;
    }

    private void Pain(Entity<AstraImplantComponent> implant, ref AstraPainEvent ev)
    {
        if (!ev.Handled && CanUse(ev.Performer, implant, 2, out var a))
        {
            Spend(ev.Performer, a, 2);
            ev.Handled = true;
        }
    }

    private void Repair(Entity<AstraImplantComponent> implant, ref AstraRepairEvent ev)
    {
        if (!ev.Handled && CanUse(ev.Performer, implant, 3, out var a))
        {
            Spend(ev.Performer, a, 3);
            ev.Handled = true;
        }
    }

    private void Dash(Entity<AstraImplantComponent> implant, ref AstraDashEvent ev)
    {
        var uid = ev.Performer;
        if (ev.Handled || !CanUse(uid, implant, 0, out var a))
            return;
        var start = _transform.GetMapCoordinates(uid);
        var end = _transform.ToMapCoordinates(ev.Target);
        var delta = end.Position - start.Position;
        if (end.MapId != start.MapId || delta.LengthSquared() < .04f || !float.IsFinite(delta.LengthSquared()))
            return;
        var direction = Vector2.Normalize(delta);
        var distance = Math.Min(implant.Comp.DashRange, delta.Length());
        var destination = start;
        EntityUid? hit = null;
        var nearby = _lookup.GetEntitiesInRange<MobStateComponent>(start, distance + 1);
        for (var step = 1; step <= Math.Ceiling(distance * 5); step++)
        {
            var point = new MapCoordinates(start.Position + direction * Math.Min(step * .2f, distance), start.MapId);
            if (!_interaction.InRangeUnobstructed(uid, point, distance + .1f))
                break;
            foreach (var target in nearby)
            {
                if (target.Owner == uid || !Alive(target.Owner) ||
                    Vector2.DistanceSquared(point.Position, _transform.GetWorldPosition(target.Owner)) > .36f ||
                    !_interaction.InRangeUnobstructed(uid, target.Owner, distance + .6f))
                    continue;
                hit = target.Owner;
                break;
            }
            if (hit != null)
                break;
            destination = point;
        }
        if (destination == start && hit == null)
            return;
        if (hit is { } victim)
            _stun.TryKnockdown(victim, TimeSpan.FromSeconds(1));
        if (destination != start)
            _transform.SetMapCoordinates(uid, destination);
        Spend(uid, a, 0);
        ev.Handled = true;
    }

    private void Pulse(Entity<AstraImplantComponent> implant, ref AstraPulseEvent ev)
    {
        var uid = ev.Performer;
        if (ev.Handled || !CanUse(uid, implant, 1, out var a))
            return;
        var start = _transform.GetMapCoordinates(uid);
        var range = implant.Comp.PulseRange;
        Spend(uid, a, 1);
        foreach (var target in _lookup.GetEntitiesInRange<MobStateComponent>(start, range))
        {
            if (target.Owner == uid || !_interaction.InRangeUnobstructed(uid, target.Owner, range))
                continue;
            var diff = _transform.GetWorldPosition(target.Owner) - start.Position;
            _damage.TryChangeDamage(target.Owner, DirectType(target.Owner, implant.Comp.PulseDamage), origin: uid);
            if (diff.LengthSquared() > .001f)
                _throwing.TryThrow(target.Owner, Vector2.Normalize(diff) * 2, 6, uid, recoil: false);
        }
        ev.Handled = true;
    }

    private void Care(Entity<AstraCareComponent> item, ref AfterInteractEvent ev)
    {
        if (ev.Handled || !ev.CanReach || ev.Target is not { } target ||
            !TryComp<AstraComponent>(target, out var a) || a.Engaged ||
            item.Comp.Service && target == ev.User)
            return;
        ev.Handled = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ev.User,
            item.Comp.Delay, new AstraCareEvent(), item.Owner, target: target, used: item.Owner)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
        });
    }

    private void Treated(Entity<AstraCareComponent> item, ref AstraCareEvent ev)
    {
        if (ev.Cancelled || ev.Handled || ev.Target is not { } uid || !TryComp<AstraComponent>(uid, out var a)
            || a.Engaged || TerminatingOrDeleted(item.Owner))
            return;
        Instability(a, -item.Comp.Amount);
        if (item.Comp.Service)
            a.Locked = false;
        if (a.Stage < 4)
            ResetAutoStart(a, Comp<AstraBodyComponent>(uid));
        a.Spasm = 0;
        Refresh(uid, a, Comp<AstraBodyComponent>(uid));
        _popup.PopupEntity(Loc.GetString("astra-treated", ("value", a.Instability)), uid);
        if (item.Comp.SingleUse)
            QueueDel(item.Owner);
        ev.Handled = true;
    }
}
