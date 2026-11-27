// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Explosion.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Stabilizer machines: negative drift modifier, efficiency falloff, overload, breakdowns and repair.
/// </summary>
public sealed class RedspaceStabilizerSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly PowerReceiverSystem _power = default!;
    [Dependency] private readonly ItemSlotsSystem _itemSlots = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SharedToolSystem _tool = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly ExplosionSystem _explosion = default!;
    [Dependency] private readonly RedspaceInstabilitySystem _instability = default!;
    [Dependency] private readonly RedspaceHistorySystem _history = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RedspaceStabilizerComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<RedspaceStabilizerComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<RedspaceStabilizerComponent, RedspaceStabilizerRepairDoAfterEvent>(OnRepaired);
        SubscribeLocalEvent<RedspaceStabilizerComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<RedspaceModifierQueryEvent>(OnModifierQuery);
    }

    private void OnStartup(Entity<RedspaceStabilizerComponent> ent, ref ComponentStartup args)
    {
        var now = _timing.CurTime;
        ent.Comp.LastUpdate = now;
        ent.Comp.NextUpdate = now + ent.Comp.UpdateInterval;
        _appearance.SetData(ent.Owner, RedspaceStabilizerVisuals.Broken, false);

        if (TryComp(ent.Owner, out SharedApcPowerReceiverComponent? receiver))
            _power.SetLoad(new Entity<SharedApcPowerReceiverComponent?>(ent.Owner, receiver), ent.Comp.PowerDraw);
    }

    private void OnModifierQuery(ref RedspaceModifierQueryEvent args)
    {
        if (!TryComp(args.Scale, out RedspaceInstabilityComponent? scale))
            return;

        var query = EntityQueryEnumerator<RedspaceStabilizerComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!IsWorking(uid, comp, out _))
                continue;

            var efficiency = RedspaceStabilizerMath.ComputeEfficiency(
                scale.Level, comp.MaxInputLevel, comp.OverloadThreshold, comp.MinEfficiency);

            args.Add(-comp.StabilizationRatePerMinute * efficiency);
        }
    }

    public override void Update(float frameTime)
    {
        if (!_instability.TryGetGlobal(out var scale))
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<RedspaceStabilizerComponent>();

        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextUpdate)
                continue;

            var delta = Math.Min((float) (now - comp.LastUpdate).TotalSeconds, comp.MaxDeltaSeconds);
            comp.LastUpdate = now;
            comp.NextUpdate = now + comp.UpdateInterval;

            if (!IsWorking(uid, comp, out var consumable))
            {
                comp.OverloadTimer = 0f;
                continue;
            }

            TickWorking((uid, comp), scale, consumable, delta);
        }
    }

    private void TickWorking(
        Entity<RedspaceStabilizerComponent> ent,
        Entity<RedspaceInstabilityComponent> scale,
        EntityUid? consumable,
        float delta)
    {
        var comp = ent.Comp;
        var level = scale.Comp.Level;

        if (consumable != null && TryComp(consumable, out RedspaceStabilizerConsumableComponent? core))
            core.Charge = MathF.Max(0f, core.Charge - comp.ConsumptionPerMinute * delta / 60f);

        var chance = comp.BreakdownChancePerMinute * delta / 60f;
        if (level > comp.MaxInputLevel)
            chance *= comp.OverstressBreakdownMultiplier;

        if (chance > 0f && _random.Prob(Math.Min(chance, 1f)))
        {
            Break(ent, scale, "redspace-marker-stabilizer-broken");
            return;
        }

        if (level >= comp.OverloadThreshold)
            comp.OverloadTimer += delta;
        else
            comp.OverloadTimer = MathF.Max(0f, comp.OverloadTimer - delta);

        if (comp.OverloadTimer >= comp.OverloadGrace.TotalSeconds)
            Overload(ent, scale);
    }

    private void Break(Entity<RedspaceStabilizerComponent> ent, Entity<RedspaceInstabilityComponent> scale, string markerKey)
    {
        ent.Comp.Broken = true;
        ent.Comp.OverloadTimer = 0f;
        _appearance.SetData(ent.Owner, RedspaceStabilizerVisuals.Broken, true);
        _history.AddMarker(scale.Owner, RedspaceMarkerKind.Event, markerKey, Name(ent.Owner));
    }

    private void Overload(Entity<RedspaceStabilizerComponent> ent, Entity<RedspaceInstabilityComponent> scale)
    {
        var comp = ent.Comp;

        Break(ent, scale, "redspace-marker-stabilizer-overload");
        _popup.PopupEntity(Loc.GetString("redspace-stabilizer-overload-popup"), ent.Owner, PopupType.LargeCaution);
        _instability.AddLevel(scale, comp.OverloadRelease);

        if (comp.OverloadExplosionType is { } explosionType)
        {
            _explosion.QueueExplosion(
                ent.Owner,
                explosionType.Id,
                comp.ExplosionTotalIntensity,
                comp.ExplosionSlope,
                comp.ExplosionMaxTileIntensity);
        }
    }

    private bool IsWorking(EntityUid uid, RedspaceStabilizerComponent comp, out EntityUid? consumable)
    {
        return GetIdleReason(uid, comp, out consumable) == null;
    }

    private string? GetIdleReason(EntityUid uid, RedspaceStabilizerComponent comp, out EntityUid? consumable)
    {
        consumable = null;

        if (comp.Broken)
            return "redspace-stabilizer-idle-broken";

        if (!Transform(uid).Anchored)
            return "redspace-stabilizer-idle-unanchored";

        if (!_power.IsPowered(uid))
            return "redspace-stabilizer-idle-unpowered";

        if (comp.RequiresConsumable)
        {
            consumable = _itemSlots.GetItemOrNull(uid, comp.ConsumableSlot);
            if (consumable == null ||
                !TryComp(consumable, out RedspaceStabilizerConsumableComponent? core) ||
                core.Charge <= 0f)
            {
                return "redspace-stabilizer-idle-no-consumable";
            }
        }

        return null;
    }

    #region Repair

    private void OnInteractUsing(Entity<RedspaceStabilizerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !ent.Comp.Broken)
            return;

        if (!_tool.HasQuality(args.Used, ent.Comp.RepairQuality))
            return;

        var doAfter = new DoAfterArgs(EntityManager, args.User, ent.Comp.RepairTime,
            new RedspaceStabilizerRepairDoAfterEvent(), ent.Owner, ent.Owner, args.Used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        args.Handled = _doAfter.TryStartDoAfter(doAfter);
    }

    private void OnRepaired(Entity<RedspaceStabilizerComponent> ent, ref RedspaceStabilizerRepairDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        ent.Comp.Broken = false;
        ent.Comp.OverloadTimer = 0f;
        _appearance.SetData(ent.Owner, RedspaceStabilizerVisuals.Broken, false);
        args.Handled = true;

        _popup.PopupEntity(Loc.GetString("redspace-stabilizer-repaired"), ent.Owner, args.User);
    }

    #endregion

    private void OnExamined(EntityUid uid, RedspaceStabilizerComponent comp, ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var reason = GetIdleReason(uid, comp, out var consumable);

        if (reason == "redspace-stabilizer-idle-broken")
        {
            args.PushMarkup(Loc.GetString("redspace-stabilizer-examine-broken"));
        }
        else if (reason != null)
        {
            args.PushMarkup(Loc.GetString("redspace-stabilizer-examine-idle", ("reason", Loc.GetString(reason))));
        }
        else if (_instability.TryGetGlobal(out var scale))
        {
            var efficiency = RedspaceStabilizerMath.ComputeEfficiency(
                scale.Comp.Level, comp.MaxInputLevel, comp.OverloadThreshold, comp.MinEfficiency);

            args.PushMarkup(Loc.GetString("redspace-stabilizer-examine-working",
                ("efficiency", (int) MathF.Round(efficiency * 100f))));
        }

        if (comp.RequiresConsumable &&
            consumable != null &&
            TryComp(consumable, out RedspaceStabilizerConsumableComponent? core))
        {
            args.PushMarkup(Loc.GetString("redspace-stabilizer-examine-charge",
                ("charge", (int) MathF.Round(core.Charge * 100f))));
        }
    }
}
