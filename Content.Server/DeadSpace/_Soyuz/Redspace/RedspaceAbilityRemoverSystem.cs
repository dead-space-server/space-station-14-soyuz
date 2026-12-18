// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Power.EntitySystems;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// The machine that strips redspace abilities from the person who uses it.
/// </summary>
public sealed class RedspaceAbilityRemoverSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly PowerReceiverSystem _power = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly RedspaceAbilitySystem _abilities = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RedspaceAbilityRemoverComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<RedspaceAbilityRemoverComponent, RedspaceAbilityRemoveDoAfterEvent>(OnRemoveDoAfter);
    }

    private void OnActivate(Entity<RedspaceAbilityRemoverComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var user = args.User;

        if (!_power.IsPowered(ent.Owner))
        {
            _popup.PopupEntity(Loc.GetString("redspace-remover-no-power"), ent.Owner, user);
            return;
        }

        if (_timing.CurTime < ent.Comp.NextUse)
        {
            _popup.PopupEntity(Loc.GetString("redspace-remover-cooldown"), ent.Owner, user);
            return;
        }

        if (!TryComp(user, out RedspaceAbilityHolderComponent? holder) || holder.Abilities.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("redspace-remover-nothing"), ent.Owner, user);
            return;
        }

        var doAfter = new DoAfterArgs(EntityManager, user, ent.Comp.RemoveTime,
            new RedspaceAbilityRemoveDoAfterEvent(), ent.Owner, ent.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        };

        if (_doAfter.TryStartDoAfter(doAfter))
            _popup.PopupEntity(Loc.GetString("redspace-remover-start"), ent.Owner, user);
    }

    private void OnRemoveDoAfter(Entity<RedspaceAbilityRemoverComponent> ent, ref RedspaceAbilityRemoveDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;

        if (!_power.IsPowered(ent.Owner))
        {
            _popup.PopupEntity(Loc.GetString("redspace-remover-no-power"), ent.Owner, args.User);
            return;
        }

        var removed = ent.Comp.RemoveAll
            ? _abilities.RevokeAll(args.User) > 0
            : _abilities.RevokeRandom(args.User);

        ent.Comp.NextUse = _timing.CurTime + ent.Comp.UseCooldown;

        if (removed)
            _popup.PopupEntity(Loc.GetString("redspace-remover-done"), ent.Owner, args.User, PopupType.Medium);
    }
}
