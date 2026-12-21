// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Popups;
using Content.Shared.DeadSpace._Soyuz.Cyberware;
using Content.Shared.Jittering;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Cyberware;

public sealed partial class SoyuzHumanitySystem : EntitySystem
{
    private static readonly TimeSpan EffectInterval = TimeSpan.FromSeconds(2);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SoyuzCyberpsychosisSystem _psychosis = default!;
    [Dependency] private SoyuzCyberwareProfileSystem _profile = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<SoyuzHumanityComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<SoyuzHumanityComponent, ComponentStartup>(SoyuzOnStartup);
    }

    private void SoyuzOnStartup(Entity<SoyuzHumanityComponent> ent, ref ComponentStartup args)
    {
        Recalculate(ent.Owner, ent.Comp);
    }

    /// <summary>Максимум человечности тела с учётом профиля сущности или расы и бонуса имплантов.</summary>
    public float SoyuzGetMax(EntityUid uid, SoyuzHumanityComponent comp)
    {
        return Math.Max((_profile.SoyuzGetMaxHumanity(uid) ?? comp.Max) + comp.MaxBonus, 0f);
    }

    private void OnRefreshSpeed(EntityUid uid, SoyuzHumanityComponent comp, RefreshMovementSpeedModifiersEvent args)
    {
        if (!comp.Enabled || comp.Current <= 0f || comp.StageIndex < 0 || comp.StageIndex >= comp.Stages.Count)
            return;

        var stage = comp.Stages[comp.StageIndex];
        var resist = SoyuzGetResist(uid);
        args.ModifySpeed(1f - (1f - stage.WalkModifier) * (1f - resist), 1f - (1f - stage.SprintModifier) * (1f - resist));
    }

    /// <summary>Единственное место, где пересчитывается человечность: Max - цена имплантов - безвозвратные потери.</summary>
    public void Recalculate(EntityUid uid, SoyuzHumanityComponent? comp = null)
    {
        if (!Resolve(uid, ref comp, false))
            return;

        var total = TryComp<SoyuzCyberwareImplantedComponent>(uid, out var implanted) ? implanted.TotalCost : 0f;
        var max = SoyuzGetMax(uid, comp);
        comp.Enabled = _profile.SoyuzIsHumanityEnabled(uid);
        comp.Current = comp.Enabled ? Math.Clamp(max - total - comp.PermanentLoss, 0f, max) : max;

        var oldBelow = GetBelow(comp, comp.StageIndex);
        comp.StageIndex = comp.Enabled ? GetStageIndex(comp) : -1;
        Dirty(uid, comp);

        _movement.RefreshMovementSpeedModifiers(uid);

        if (comp.StageIndex >= 0 && GetBelow(comp, comp.StageIndex) < oldBelow)
            ShowStageMessage(uid, comp.Stages[comp.StageIndex]);

        _psychosis.Refresh(uid);
    }

    private float SoyuzGetResist(EntityUid uid)
    {
        if (!TryComp<SoyuzCyberwareImplantedComponent>(uid, out var implanted))
            return 0f;

        return Math.Clamp(implanted.Aggregate.Get(SoyuzCyberwareParameters.HumanityResist, 0f), 0f, 0.95f);
    }

    private static int GetStageIndex(SoyuzHumanityComponent comp)
    {
        var index = -1;
        var best = float.MaxValue;

        for (var i = 0; i < comp.Stages.Count; i++)
        {
            var below = comp.Stages[i].Below;
            if (comp.Current < below && below < best)
            {
                best = below;
                index = i;
            }
        }

        return index;
    }

    private static float GetBelow(SoyuzHumanityComponent comp, int index)
    {
        return index >= 0 && index < comp.Stages.Count ? comp.Stages[index].Below : float.MaxValue;
    }

    private void ShowStageMessage(EntityUid uid, SoyuzHumanityStage stage)
    {
        if (string.IsNullOrEmpty(stage.Message))
            return;

        var text = Loc.TryGetString(stage.Message, out var localized) ? localized : stage.Message;
        _popup.PopupEntity(text, uid, uid, PopupType.SmallCaution);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<SoyuzHumanityComponent>();

        while (query.MoveNext(out var uid, out var comp))
        {
            if (!comp.Enabled || comp.StageIndex < 0 || comp.StageIndex >= comp.Stages.Count || now < comp.NextEffectTime)
                continue;

            comp.NextEffectTime = now + EffectInterval;

            if (!_mobState.IsAlive(uid))
                continue;

            var stage = comp.Stages[comp.StageIndex];
            var amplitude = stage.JitterAmplitude * (1f - SoyuzGetResist(uid));

            if (amplitude > 0.01f)
                _jitter.DoJitter(uid, TimeSpan.FromSeconds(3), true, amplitude, stage.JitterFrequency);
        }
    }
}
