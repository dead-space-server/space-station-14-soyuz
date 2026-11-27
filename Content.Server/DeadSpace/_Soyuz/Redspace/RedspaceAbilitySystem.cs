// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Chat.Managers;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Localization;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Grants and revokes redspace abilities, hands them out to random crew, applies side effects
/// and feeds the instability growth (the feedback loop).
/// </summary>
public sealed class RedspaceAbilitySystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly ILocalizationManager _loc = default!;
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly RedspaceInstabilitySystem _instability = default!;
    [Dependency] private readonly RedspaceHistorySystem _history = default!;
    [Dependency] private readonly RedspaceEventSchedulerSystem _scheduler = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RedspaceAbilityDirectorComponent, ComponentStartup>(OnDirectorStartup);
        SubscribeLocalEvent<RedspaceModifierQueryEvent>(OnModifierQuery);
    }

    private void OnDirectorStartup(Entity<RedspaceAbilityDirectorComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.NextRoll = _timing.CurTime + ent.Comp.Interval;
    }

    private void OnModifierQuery(ref RedspaceModifierQueryEvent args)
    {
        var query = EntityQueryEnumerator<RedspaceAbilityHolderComponent>();
        while (query.MoveNext(out var uid, out var holder))
        {
            if (_mobState.IsDead(uid))
                continue;

            foreach (var held in holder.Abilities)
            {
                if (!_proto.TryIndex(held.Ability, out var proto))
                    continue;

                args.Add(held.IsPermanent ? proto.PermanentFeedbackPerMinute : proto.FeedbackPerMinute);
            }
        }
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;

        var directors = EntityQueryEnumerator<RedspaceAbilityDirectorComponent, RedspaceInstabilityComponent>();
        while (directors.MoveNext(out var uid, out var director, out var instability))
        {
            if (director.Paused || now < director.NextRoll)
                continue;

            director.NextRoll = now + director.Interval;

            if (instability.Level < director.MinInstability || !_random.Prob(director.ChancePerInterval))
                continue;

            TryGrantRandom(director, instability.Level, now);
        }

        var holders = EntityQueryEnumerator<RedspaceAbilityHolderComponent>();
        while (holders.MoveNext(out var uid, out var holder))
        {
            UpdateHolder((uid, holder), now);
        }
    }

    #region Public API

    public bool TryGrant(
        EntityUid target,
        ProtoId<RedspaceAbilityPrototype> id,
        bool permanent,
        TimeSpan? duration = null)
    {
        if (!_proto.TryIndex(id, out var proto) || Deleted(target))
            return false;

        var holder = EnsureComp<RedspaceAbilityHolderComponent>(target);
        if (holder.Abilities.Exists(a => a.Ability == id))
            return false;

        var now = _timing.CurTime;
        if (holder.Abilities.Count == 0)
            holder.NextEffect = now + holder.EffectInterval;

        var held = new RedspaceHeldAbility
        {
            Ability = id,
            IsPermanent = permanent,
            ExpiresAt = permanent ? null : now + (duration ?? TimeSpan.FromMinutes(5)),
        };

        foreach (var actionProto in proto.Actions)
        {
            EntityUid? action = null;
            if (_actions.AddAction(target, ref action, actionProto) && action != null)
                held.Actions.Add(action.Value);
        }

        if (proto.Components.Count > 0)
            EntityManager.AddComponents(target, proto.Components, false);

        holder.Abilities.Add(held);

        var abilityName = RedspaceLoc.Resolve(_loc, proto.Name);
        _popup.PopupEntity(Loc.GetString("redspace-ability-gained-popup", ("ability", abilityName)), target, target, PopupType.Medium);

        var kind = Loc.GetString(permanent ? "redspace-ability-kind-permanent" : "redspace-ability-kind-temporary");
        AddMarker(RedspaceMarkerKind.AbilityGained, Loc.GetString("redspace-marker-ability-gained",
            ("name", Name(target)), ("ability", abilityName), ("kind", kind)));

        var ev = new RedspaceAbilityGrantedEvent(target, id);
        RaiseLocalEvent(target, ref ev, true);
        return true;
    }

    public bool Revoke(EntityUid target, ProtoId<RedspaceAbilityPrototype> id)
    {
        if (!TryComp(target, out RedspaceAbilityHolderComponent? holder))
            return false;

        var index = holder.Abilities.FindIndex(a => a.Ability == id);
        if (index < 0)
            return false;

        RemoveAt((target, holder), index);
        return true;
    }

    /// <summary>Takes away every ability. Returns how many were removed.</summary>
    public int RevokeAll(EntityUid target)
    {
        if (!TryComp(target, out RedspaceAbilityHolderComponent? holder))
            return 0;

        var count = 0;
        while (holder.Abilities.Count > 0)
        {
            RemoveAt((target, holder), holder.Abilities.Count - 1);
            count++;
        }

        return count;
    }

    /// <summary>Takes away one random ability. Returns false if there was none.</summary>
    public bool RevokeRandom(EntityUid target)
    {
        if (!TryComp(target, out RedspaceAbilityHolderComponent? holder) || holder.Abilities.Count == 0)
            return false;

        RemoveAt((target, holder), _random.Next(holder.Abilities.Count));
        return true;
    }

    #endregion

    private void RemoveAt(Entity<RedspaceAbilityHolderComponent> ent, int index)
    {
        var held = ent.Comp.Abilities[index];
        ent.Comp.Abilities.RemoveAt(index);

        foreach (var action in held.Actions)
        {
            _actions.RemoveAction(ent.Owner, action);
        }

        if (_proto.TryIndex(held.Ability, out var proto))
        {
            if (proto.Components.Count > 0)
                EntityManager.RemoveComponents(ent.Owner, proto.Components);

            var abilityName = RedspaceLoc.Resolve(_loc, proto.Name);
            _popup.PopupEntity(Loc.GetString("redspace-ability-lost-popup", ("ability", abilityName)), ent.Owner, ent.Owner);
            AddMarker(RedspaceMarkerKind.AbilityLost, Loc.GetString("redspace-marker-ability-lost",
                ("name", Name(ent.Owner)), ("ability", abilityName)));
        }

        var ev = new RedspaceAbilityRevokedEvent(ent.Owner, held.Ability);
        RaiseLocalEvent(ent.Owner, ref ev, true);

        if (ent.Comp.Abilities.Count == 0)
            RemCompDeferred<RedspaceAbilityHolderComponent>(ent.Owner);
    }

    private void AddMarker(RedspaceMarkerKind kind, string text)
    {
        if (_instability.TryGetGlobal(out var scale))
            _history.AddMarker(scale.Owner, kind, text);
    }

    #region Handing out abilities

    private void TryGrantRandom(RedspaceAbilityDirectorComponent director, float level, TimeSpan now)
    {
        var holderCount = 0;
        var holders = EntityQueryEnumerator<RedspaceAbilityHolderComponent>();
        while (holders.MoveNext(out _, out _))
        {
            holderCount++;
        }

        if (holderCount >= director.MaxHolders)
            return;

        var abilities = new List<RedspaceAbilityPrototype>();
        var totalWeight = 0f;
        foreach (var proto in _proto.EnumeratePrototypes<RedspaceAbilityPrototype>())
        {
            if (proto.Weight <= 0f || level < proto.MinInstability)
                continue;

            abilities.Add(proto);
            totalWeight += proto.Weight;
        }

        if (abilities.Count == 0)
            return;

        var roll = _random.NextFloat() * totalWeight;
        var picked = abilities[^1];
        foreach (var proto in abilities)
        {
            roll -= proto.Weight;
            if (roll < 0f)
            {
                picked = proto;
                break;
            }
        }

        var targets = new List<EntityUid>();
        var players = EntityQueryEnumerator<ActorComponent, MobStateComponent>();
        while (players.MoveNext(out var uid, out _, out var mobState))
        {
            if (!_mobState.IsAlive(uid, mobState))
                continue;

            if (TryComp(uid, out RedspaceAbilityHolderComponent? holder) && holder.Abilities.Exists(a => a.Ability == picked.ID))
                continue;

            targets.Add(uid);
        }

        if (targets.Count == 0)
            return;

        var permanent = _random.Prob(director.PermanentChance);
        var seconds = _random.NextFloat((float) director.MinDuration.TotalSeconds, (float) director.MaxDuration.TotalSeconds);

        TryGrant(_random.Pick(targets), picked.ID, permanent, TimeSpan.FromSeconds(seconds));
    }

    #endregion

    #region Holder updates

    private void UpdateHolder(Entity<RedspaceAbilityHolderComponent> ent, TimeSpan now)
    {
        for (var i = ent.Comp.Abilities.Count - 1; i >= 0; i--)
        {
            var held = ent.Comp.Abilities[i];
            if (!held.IsPermanent && held.ExpiresAt is { } expires && now >= expires)
                RemoveAt(ent, i);
        }

        if (ent.Comp.Abilities.Count == 0 || now < ent.Comp.NextEffect)
            return;

        ent.Comp.NextEffect = now + ent.Comp.EffectInterval;

        if (_mobState.IsDead(ent.Owner))
            return;

        ApplyEffects(ent, now);
    }

    private void ApplyEffects(Entity<RedspaceAbilityHolderComponent> ent, TimeSpan now)
    {
        var minutes = (float) ent.Comp.EffectInterval.TotalMinutes;
        var damage = new DamageSpecifier();
        var attraction = 0f;

        foreach (var held in ent.Comp.Abilities)
        {
            if (!_proto.TryIndex(held.Ability, out var proto))
                continue;

            damage += proto.DamagePerMinute * minutes;
            attraction += proto.DemonAttraction;

            if (proto.MutationComponents.Count > 0 && _random.Prob(proto.MutationChancePerMinute * minutes))
            {
                EntityManager.AddComponents(ent.Owner, proto.MutationComponents, false);
                _popup.PopupEntity(Loc.GetString("redspace-ability-mutation-popup"), ent.Owner, ent.Owner, PopupType.MediumCaution);
            }
        }

        if (!damage.Empty)
        {
            _damageable.TryChangeDamage(ent.Owner, damage, true);
            _popup.PopupEntity(Loc.GetString("redspace-ability-headache-popup"), ent.Owner, ent.Owner, PopupType.SmallCaution);
        }

        if (attraction > 0f)
            TryAttractDemons(attraction, now);
    }

    private void TryAttractDemons(float attraction, TimeSpan now)
    {
        if (!_instability.TryGetGlobal(out var scale) ||
            !TryComp(scale.Owner, out RedspaceAbilityDirectorComponent? director) ||
            director.DemonEvent is not { } demonEvent ||
            now < director.NextDemon)
        {
            return;
        }

        if (!_random.Prob(Math.Min(1f, attraction * director.DemonChancePerAttraction)))
            return;

        if (_scheduler.TryStartEvent(scale.Owner, demonEvent, RedspaceMarkerKind.Demon))
            director.NextDemon = now + director.DemonCooldown;
    }

    #endregion
}
