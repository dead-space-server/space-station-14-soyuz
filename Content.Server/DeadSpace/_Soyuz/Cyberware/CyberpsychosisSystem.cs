// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Ghost;
using Content.Server.NPC;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server.Popups;
using Content.Shared.DeadSpace._Soyuz.Cyberware;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Robust.Server.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Cyberware;

public sealed class SoyuzCyberpsychosisSystem : EntitySystem
{
    private const string RootTask = "SoyuzCyberpsychoCompound";
    private static readonly TimeSpan RetargetInterval = TimeSpan.FromSeconds(0.5);

    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly NPCSystem _npc = default!;
    [Dependency] private readonly GhostSystem _ghost = default!;
    [Dependency] private readonly SharedMindSystem _mind = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly MovementSpeedModifierSystem _movement = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly TransformSystem _transform = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<SoyuzHumanityComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<SoyuzCyberpsychosisComponent, PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<SoyuzCyberpsychosisComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
    }

    private void OnMobStateChanged(EntityUid uid, SoyuzHumanityComponent comp, MobStateChangedEvent args)
    {
        Refresh(uid);
    }

    private void OnPlayerAttached(EntityUid uid, SoyuzCyberpsychosisComponent comp, PlayerAttachedEvent args)
    {
        if (comp.Active)
            KickPlayer(uid, comp);
    }

    private void OnRefreshSpeed(EntityUid uid, SoyuzCyberpsychosisComponent comp, RefreshMovementSpeedModifiersEvent args)
    {
        if (comp.Active)
            args.ModifySpeed(comp.SpeedModifier);
    }

    /// <summary>Запускает или останавливает киберпсихоз: он идёт, пока человечность не больше нуля и тело живо.</summary>
    public void Refresh(EntityUid uid)
    {
        if (!TryComp<SoyuzHumanityComponent>(uid, out var humanity))
            return;

        if (humanity.Current <= 0f && _mobState.IsAlive(uid))
            Start(uid);
        else
            Stop(uid);
    }

    private void Start(EntityUid uid)
    {
        var comp = EnsureComp<SoyuzCyberpsychosisComponent>(uid);
        if (comp.Active)
            return;

        comp.Active = true;
        _popup.PopupEntity(Loc.GetString("cyberware-psychosis-start", ("target", uid)), uid, PopupType.LargeCaution);

        KickPlayer(uid, comp);

        var htn = EnsureComp<HTNComponent>(uid);
        htn.RootTask = new HTNCompoundTask { Task = RootTask };
        htn.Blackboard.SetValue(NPCBlackboard.Owner, uid);
        htn.Blackboard.SetValue("VisionRadius", comp.SearchRange);
        htn.Blackboard.SetValue("AggroVisionRadius", comp.SearchRange);
        _npc.WakeNPC(uid, htn);

        _movement.RefreshMovementSpeedModifiers(uid);
    }

    private void Stop(EntityUid uid)
    {
        if (!TryComp<SoyuzCyberpsychosisComponent>(uid, out var comp) || !comp.Active)
            return;

        comp.Active = false;

        if (TryComp<HTNComponent>(uid, out var htn))
            _npc.SleepNPC(uid, htn);

        RemCompDeferred<HTNComponent>(uid);
        ReturnMind(uid, comp);
        _movement.RefreshMovementSpeedModifiers(uid);
        RemCompDeferred<SoyuzCyberpsychosisComponent>(uid);
    }

    private void KickPlayer(EntityUid uid, SoyuzCyberpsychosisComponent comp)
    {
        if (!HasComp<ActorComponent>(uid) || !_mind.TryGetMind(uid, out var mindId, out var mind))
            return;

        comp.MindId = mindId;
        _ghost.SpawnGhost((mindId, mind), uid);
    }

    private void ReturnMind(EntityUid uid, SoyuzCyberpsychosisComponent comp)
    {
        if (comp.MindId is not { } mindId || !TryComp<MindComponent>(mindId, out var mind))
            return;

        comp.MindId = null;

        if (mind.OwnedEntity is not { } owned || owned == uid || !HasComp<GhostComponent>(owned))
            return;

        _mind.TransferTo(mindId, uid, ghostCheckOverride: true, mind: mind);

        if (!TerminatingOrDeleted(owned) && HasComp<GhostComponent>(owned))
            QueueDel(owned);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<SoyuzCyberpsychosisComponent, HTNComponent>();

        while (query.MoveNext(out var uid, out var comp, out var htn))
        {
            if (!comp.Active || now < comp.NextRetarget)
                continue;

            comp.NextRetarget = now + RetargetInterval;

            if (FindTarget(uid, comp) is { } target)
                htn.Blackboard.SetValue(NPCBlackboard.CurrentOrderedTarget, target);
            else
                htn.Blackboard.Remove<EntityUid>(NPCBlackboard.CurrentOrderedTarget);
        }
    }

    private EntityUid? FindTarget(EntityUid uid, SoyuzCyberpsychosisComponent comp)
    {
        EntityUid? best = null;
        var bestControlled = false;
        var bestDistance = float.MaxValue;
        var origin = _transform.GetMapCoordinates(uid);

        foreach (var ent in _lookup.GetEntitiesInRange<MobStateComponent>(origin, comp.SearchRange))
        {
            var target = ent.Owner;
            if (target == uid || _mobState.IsDead(target))
                continue;

            var controlled = HasComp<ActorComponent>(target);
            var distance = (_transform.GetWorldPosition(target) - origin.Position).LengthSquared();

            if (best != null)
            {
                if (bestControlled && !controlled)
                    continue;

                if (bestControlled == controlled && distance >= bestDistance)
                    continue;
            }

            best = target;
            bestControlled = controlled;
            bestDistance = distance;
        }

        return best;
    }
}
