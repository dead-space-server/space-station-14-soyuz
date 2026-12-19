// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using Content.Server.Cargo.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DeadSpace._Soyuz.Upgrader;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Upgrader;

/// <summary>
/// Оценка вложенного, расчёт шанса, вращение колеса и выдача приза.
/// </summary>
public sealed class UpgraderSystem : EntitySystem
{
    [Dependency] private readonly PricingSystem _pricing = default!;
    [Dependency] private readonly ItemSlotsSystem _itemSlots = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<UpgraderComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<UpgraderComponent, EntRemovedFromContainerMessage>(OnRemoved);

        Subs.BuiEvents<UpgraderComponent>(UpgraderUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<UpgraderSelectMultiplierMessage>(OnSelectMultiplier);
            subs.Event<UpgraderSelectTargetMessage>(OnSelectTarget);
            subs.Event<UpgraderStartMessage>(OnStart);
            subs.Event<UpgraderEjectMessage>(OnEject);
        });
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<UpgraderComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Spinning && _timing.CurTime >= comp.SpinEnd)
                Finish(uid, comp);
        }
    }

    private void OnOpened(EntityUid uid, UpgraderComponent comp, BoundUIOpenedEvent args)
    {
        UpdateUi(uid, comp);
    }

    private void OnInserted(EntityUid uid, UpgraderComponent comp, EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != UpgraderComponent.InputSlotId)
            return;

        comp.SelectedTarget = null;
        comp.Result = UpgraderResult.None;
        UpdateUi(uid, comp);
    }

    private void OnRemoved(EntityUid uid, UpgraderComponent comp, EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != UpgraderComponent.InputSlotId)
            return;

        comp.SelectedTarget = null;
        UpdateUi(uid, comp);
    }

    private void OnSelectMultiplier(EntityUid uid, UpgraderComponent comp, UpgraderSelectMultiplierMessage msg)
    {
        if (comp.Spinning || msg.Index < 0 || msg.Index >= comp.Multipliers.Count)
            return;

        comp.SelectedMultiplier = msg.Index;
        comp.SelectedTarget = null;
        comp.Result = UpgraderResult.None;
        UpdateUi(uid, comp);
    }

    private void OnSelectTarget(EntityUid uid, UpgraderComponent comp, UpgraderSelectTargetMessage msg)
    {
        if (comp.Spinning || !IsValidTarget(uid, comp, msg.Proto))
            return;

        comp.SelectedTarget = msg.Proto;
        comp.Result = UpgraderResult.None;
        UpdateUi(uid, comp);
    }

    private void OnStart(EntityUid uid, UpgraderComponent comp, UpgraderStartMessage msg)
    {
        if (comp.Spinning || comp.SelectedTarget == null || !IsValidTarget(uid, comp, comp.SelectedTarget))
            return;

        comp.Won = _random.Prob(GetChance(comp));
        comp.Roll = _random.NextFloat();
        comp.SpinStart = _timing.CurTime;
        comp.SpinEnd = comp.SpinStart + TimeSpan.FromSeconds(comp.SpinSeconds);
        comp.Spinning = true;
        comp.Result = UpgraderResult.None;

        _itemSlots.SetLock(uid, UpgraderComponent.InputSlotId, true);
        UpdateUi(uid, comp);
    }

    private void OnEject(EntityUid uid, UpgraderComponent comp, UpgraderEjectMessage msg)
    {
        if (comp.Spinning)
            return;

        _itemSlots.TryEject(uid, UpgraderComponent.InputSlotId, msg.Actor, out _);
    }

    private void Finish(EntityUid uid, UpgraderComponent comp)
    {
        comp.Spinning = false;
        _itemSlots.SetLock(uid, UpgraderComponent.InputSlotId, false);

        var item = _itemSlots.GetItemOrNull(uid, UpgraderComponent.InputSlotId);
        if (item != null)
            QueueDel(item.Value);

        if (comp.Won && comp.SelectedTarget is { } target)
        {
            Spawn(target, Transform(uid).Coordinates);
            var name = _proto.TryIndex<EntityPrototype>(target, out var proto) ? proto.Name : target;
            _popup.PopupEntity(Loc.GetString("soyuz-upgrader-popup-win", ("item", name)), uid, PopupType.Large);
            comp.Result = UpgraderResult.Won;
        }
        else
        {
            _popup.PopupEntity(Loc.GetString("soyuz-upgrader-popup-lose"), uid, PopupType.MediumCaution);
            comp.Result = UpgraderResult.Lost;
        }

        comp.SelectedTarget = null;
        UpdateUi(uid, comp);
    }

    private float GetChance(UpgraderComponent comp)
    {
        if (comp.Multipliers.Count == 0)
            return 0f;

        var mult = comp.Multipliers[Math.Clamp(comp.SelectedMultiplier, 0, comp.Multipliers.Count - 1)];
        return Math.Clamp(comp.HouseEdge / mult, 0.01f, 0.95f);
    }

    private double GetStake(EntityUid uid)
    {
        var item = _itemSlots.GetItemOrNull(uid, UpgraderComponent.InputSlotId);
        return item == null ? 0 : _pricing.GetPrice(item.Value);
    }

    private bool InBand(UpgraderComponent comp, double stake, double price)
    {
        if (stake <= 0 || comp.Multipliers.Count == 0)
            return false;

        var mult = comp.Multipliers[Math.Clamp(comp.SelectedMultiplier, 0, comp.Multipliers.Count - 1)];
        var max = stake * mult;
        return price > stake && price <= max && price >= max / comp.PrizeBand;
    }

    private bool IsValidTarget(EntityUid uid, UpgraderComponent comp, string protoId)
    {
        if (!comp.Targets.Contains(protoId) || !_proto.TryIndex<EntityPrototype>(protoId, out var proto))
            return false;

        return InBand(comp, GetStake(uid), _pricing.GetEstimatedPrice(proto));
    }

    private void UpdateUi(EntityUid uid, UpgraderComponent comp)
    {
        if (!_ui.HasUi(uid, UpgraderUiKey.Key))
            return;

        var item = _itemSlots.GetItemOrNull(uid, UpgraderComponent.InputSlotId);
        var stake = item == null ? 0 : _pricing.GetPrice(item.Value);

        var multipliers = new List<UpgraderMultiplierEntry>();
        var saved = comp.SelectedMultiplier;
        for (var i = 0; i < comp.Multipliers.Count; i++)
        {
            comp.SelectedMultiplier = i;
            multipliers.Add(new UpgraderMultiplierEntry(comp.Multipliers[i], GetChance(comp)));
        }
        comp.SelectedMultiplier = saved;

        var targets = new List<UpgraderTargetEntry>();
        foreach (var id in comp.Targets)
        {
            if (!_proto.TryIndex<EntityPrototype>(id, out var proto))
                continue;

            var price = _pricing.GetEstimatedPrice(proto);
            if (InBand(comp, stake, price))
                targets.Add(new UpgraderTargetEntry(id, proto.Name, price));
        }

        var state = new UpgraderBoundUserInterfaceState
        {
            Title = comp.Title,
            ItemName = item == null ? null : MetaData(item.Value).EntityName,
            StakePrice = stake,
            Multipliers = multipliers,
            SelectedMultiplier = comp.SelectedMultiplier,
            Targets = targets,
            SelectedTarget = comp.SelectedTarget,
            Chance = GetChance(comp),
            Spinning = comp.Spinning,
            SpinStart = comp.SpinStart,
            SpinEnd = comp.SpinEnd,
            Won = comp.Won,
            Roll = comp.Roll,
            Result = comp.Result,
        };

        _ui.SetUiState(uid, UpgraderUiKey.Key, state);
    }
}
