
using Content.Server.Body.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.DeadSpace._Soyuz.Cyberware;
using Content.Shared.FixedPoint;
using Content.Shared.Movement.Events;
using Content.Shared.Temperature.Components;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;

namespace Content.Server.DeadSpace._Soyuz.Cyberware;

/// <summary>Базовые значения тела, запомненные до первого влияния имплантов.</summary>
[RegisterComponent]
public sealed partial class SoyuzCyberwareBaseValuesComponent : Component
{
    [ViewVariables]
    public FixedPoint2? BaseCrit;

    [ViewVariables]
    public FixedPoint2? BaseDead;

    [ViewVariables]
    public float? BaseBleedReduction;

    [ViewVariables]
    public float? BaseMaxSaturation;

    [ViewVariables]
    public float? BaseHeatThreshold;

    [ViewVariables]
    public float? BaseColdThreshold;

    [ViewVariables]
    public FixedPoint2? BaseBloodRefresh;

    [ViewVariables]
    public float? BaseBloodlossThreshold;
}

/// <summary>Исходная вместимость метаболизатора органа.</summary>
[RegisterComponent]
public sealed partial class SoyuzCyberwareMetabolizerBaseComponent : Component
{
    [ViewVariables]
    public int Base;
}

/// <summary>Применяет параметры имплантов к порогам урона, кровотечению и метаболизаторам.</summary>
public sealed class SoyuzCyberwareBodyParametersSystem : EntitySystem
{
    [Dependency] private readonly MobThresholdSystem _thresholds = default!;
    [Dependency] private readonly SharedBodySystem _body = default!;

    private const string SoyuzSilentStepPath = "/Audio/Effects/Footsteps/asteroid1.ogg";

    public override void Initialize()
    {
        SubscribeLocalEvent<SoyuzCyberwareImplantedComponent, SoyuzCyberwareParametersChangedEvent>(OnChanged);
        SubscribeLocalEvent<SoyuzCyberwareImplantedComponent, GetFootstepSoundEvent>(SoyuzOnGetFootstep);
        SubscribeLocalEvent<SoyuzCyberwareImplantedComponent, GetMeleeAttackRateEvent>(SoyuzOnGetMeleeAttackRate);
    }

    private void SoyuzOnGetFootstep(Entity<SoyuzCyberwareImplantedComponent> ent, ref GetFootstepSoundEvent args)
    {
        if (ent.Comp.Aggregate.Get(SoyuzCyberwareParameters.SilentSteps, 0f) <= 0f)
            return;

        args.Sound = new SoundPathSpecifier(SoyuzSilentStepPath, AudioParams.Default.WithVolume(-80f));
    }

    private void SoyuzOnGetMeleeAttackRate(Entity<SoyuzCyberwareImplantedComponent> ent, ref GetMeleeAttackRateEvent args)
    {
        args.Multipliers *= ent.Comp.Aggregate.Get(SoyuzCyberwareParameters.AttackRate, 1f);
    }

    private void OnChanged(Entity<SoyuzCyberwareImplantedComponent> ent, ref SoyuzCyberwareParametersChangedEvent args)
    {
        var uid = ent.Owner;
        var baseValues = EnsureComp<SoyuzCyberwareBaseValuesComponent>(uid);

        try
        {
            ApplyThresholds(uid, baseValues, args.Aggregate);
        }
        catch (Exception e)
        {
            Log.Error($"Cyberware thresholds failed for {ToPrettyString(uid)}: {e}");
        }

        try
        {
            ApplyBleeding(uid, baseValues, args.Aggregate);
        }
        catch (Exception e)
        {
            Log.Error($"Cyberware bleeding failed for {ToPrettyString(uid)}: {e}");
        }

        try
        {
            SoyuzApplyRespirator(uid, baseValues, args.Aggregate);
            SoyuzApplyTemperature(uid, baseValues, args.Aggregate);
            SoyuzApplyBlood(uid, baseValues, args.Aggregate);
        }
        catch (Exception e)
        {
            Log.Error($"Cyberware extra parameters failed for {ToPrettyString(uid)}: {e}");
        }

        try
        {
            ApplyMetabolizers(uid, args.Aggregate);
        }
        catch (Exception e)
        {
            Log.Error($"Cyberware metabolizers failed for {ToPrettyString(uid)}: {e}");
        }
    }

    private void ApplyThresholds(EntityUid uid, SoyuzCyberwareBaseValuesComponent baseValues, SoyuzCyberwareAggregate aggregate)
    {
        if (baseValues.BaseCrit == null && _thresholds.TryGetThresholdForState(uid, MobState.Critical, out var crit))
            baseValues.BaseCrit = crit;

        if (baseValues.BaseDead == null && _thresholds.TryGetThresholdForState(uid, MobState.Dead, out var dead))
            baseValues.BaseDead = dead;

        if (baseValues.BaseCrit is { } baseCrit)
        {
            var bonus = FixedPoint2.New(aggregate.Get(SoyuzCyberwareParameters.CritThresholdBonus, 0f));
            _thresholds.SetMobStateThreshold(uid, baseCrit + bonus, MobState.Critical);
        }

        if (baseValues.BaseDead is { } baseDead)
        {
            var bonus = FixedPoint2.New(aggregate.Get(SoyuzCyberwareParameters.DeadThresholdBonus, 0f));
            _thresholds.SetMobStateThreshold(uid, baseDead + bonus, MobState.Dead);
        }
    }

#pragma warning disable RA0002
    private void ApplyBleeding(EntityUid uid, SoyuzCyberwareBaseValuesComponent baseValues, SoyuzCyberwareAggregate aggregate)
    {
        if (!TryComp<BloodstreamComponent>(uid, out var blood))
            return;

        baseValues.BaseBleedReduction ??= blood.BleedReductionAmount;
        blood.BleedReductionAmount = baseValues.BaseBleedReduction.Value * aggregate.Get(SoyuzCyberwareParameters.BleedReduction, 1f);
        Dirty(uid, blood);
    }

    private void ApplyMetabolizers(EntityUid uid, SoyuzCyberwareAggregate aggregate)
    {
        var bonus = (int) MathF.Round(aggregate.Get(SoyuzCyberwareParameters.MaxReagentsProcessable, 0f));

        foreach (var organ in _body.GetBodyOrganEntityComps<MetabolizerComponent>(uid))
        {
            var marker = EnsureComp<SoyuzCyberwareMetabolizerBaseComponent>(organ.Owner);

            if (marker.Base == 0)
                marker.Base = organ.Comp1.MaxReagentsProcessable;

            organ.Comp1.MaxReagentsProcessable = marker.Base + bonus;
        }
    }

    private void SoyuzApplyRespirator(EntityUid uid, SoyuzCyberwareBaseValuesComponent baseValues, SoyuzCyberwareAggregate aggregate)
    {
        if (!TryComp<RespiratorComponent>(uid, out var respirator))
            return;

        baseValues.BaseMaxSaturation ??= respirator.MaxSaturation;
        respirator.MaxSaturation = baseValues.BaseMaxSaturation.Value + aggregate.Get(SoyuzCyberwareParameters.RespiratorSaturation, 0f);
    }

    private void SoyuzApplyTemperature(EntityUid uid, SoyuzCyberwareBaseValuesComponent baseValues, SoyuzCyberwareAggregate aggregate)
    {
        if (!TryComp<TemperatureDamageComponent>(uid, out var temperature))
            return;

        baseValues.BaseHeatThreshold ??= temperature.HeatDamageThreshold;
        baseValues.BaseColdThreshold ??= temperature.ColdDamageThreshold;
        temperature.HeatDamageThreshold = baseValues.BaseHeatThreshold.Value + aggregate.Get(SoyuzCyberwareParameters.HeatThresholdBonus, 0f);
        temperature.ColdDamageThreshold = baseValues.BaseColdThreshold.Value + aggregate.Get(SoyuzCyberwareParameters.ColdThresholdBonus, 0f);
    }

    private void SoyuzApplyBlood(EntityUid uid, SoyuzCyberwareBaseValuesComponent baseValues, SoyuzCyberwareAggregate aggregate)
    {
        if (!TryComp<BloodstreamComponent>(uid, out var blood))
            return;

        baseValues.BaseBloodRefresh ??= blood.BloodRefreshAmount;
        baseValues.BaseBloodlossThreshold ??= blood.BloodlossThreshold;
        blood.BloodRefreshAmount = baseValues.BaseBloodRefresh.Value * FixedPoint2.New(aggregate.Get(SoyuzCyberwareParameters.BloodRefresh, 1f));
        blood.BloodlossThreshold = baseValues.BaseBloodlossThreshold.Value + aggregate.Get(SoyuzCyberwareParameters.BloodlossThresholdShift, 0f);
    }
#pragma warning restore RA0002
}
