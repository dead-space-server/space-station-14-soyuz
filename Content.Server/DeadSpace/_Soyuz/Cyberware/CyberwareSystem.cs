// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using Content.Server.Popups;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Body.Events;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle.Components;
using Content.Shared.DeadSpace._Soyuz.Cyberware;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.Cyberware;

public sealed class CyberwareSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly AccessReaderSystem _access = default!;
    [Dependency] private readonly ActionBlockerSystem _blocker = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly MovementSpeedModifierSystem _movement = default!;
    [Dependency] private readonly SharedMetabolizerSystem _metabolizer = default!;
    [Dependency] private readonly HumanitySystem _humanity = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<CyberwareCapsuleComponent, ComponentInit>(OnCapsuleInit);
        SubscribeLocalEvent<CyberwareCapsuleComponent, StrappedEvent>(OnStrapped);
        SubscribeLocalEvent<CyberwareCapsuleComponent, UnstrappedEvent>(OnUnstrapped);
        SubscribeLocalEvent<CyberwareCapsuleComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<CyberwareCapsuleComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<CyberwareCapsuleComponent, CyberwareInstallMessage>(OnInstallMessage);
        SubscribeLocalEvent<CyberwareCapsuleComponent, CyberwareRemoveMessage>(OnRemoveMessage);
        SubscribeLocalEvent<CyberwareCapsuleComponent, CyberwareEjectMessage>(OnEjectMessage);

        SubscribeLocalEvent<CyberwareImplantedComponent, ComponentInit>(OnImplantedInit);
        SubscribeLocalEvent<CyberwareImplantedComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<CyberwareImplantedComponent, GetMetabolicMultiplierEvent>(OnGetMetabolic);
    }

    private void OnCapsuleInit(Entity<CyberwareCapsuleComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<Container>(ent, CyberwareCapsuleComponent.StorageContainerId);
    }

    private void OnImplantedInit(Entity<CyberwareImplantedComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<Container>(ent, CyberwareImplantedComponent.ContainerId);
    }

    private void OnRefreshSpeed(EntityUid uid, CyberwareImplantedComponent comp, RefreshMovementSpeedModifiersEvent args)
    {
        args.ModifySpeed(
            comp.Aggregate.Get(CyberwareParameters.WalkSpeed, 1f),
            comp.Aggregate.Get(CyberwareParameters.SprintSpeed, 1f));
    }

    private void OnGetMetabolic(Entity<CyberwareImplantedComponent> ent, ref GetMetabolicMultiplierEvent args)
    {
        args.Multiplier *= ent.Comp.Aggregate.Get(CyberwareParameters.MetabolismInterval, 1f);
    }

    private void OnStrapped(Entity<CyberwareCapsuleComponent> ent, ref StrappedEvent args)
    {
        var patient = args.Buckle.Owner;
        EnsureComp<HumanityComponent>(patient);

        if (HasComp<ActorComponent>(patient))
            _ui.OpenUi(ent.Owner, CyberwareCapsuleUiKey.Key, patient);

        UpdateUi(ent.Owner);
    }

    private void OnUnstrapped(Entity<CyberwareCapsuleComponent> ent, ref UnstrappedEvent args)
    {
        _ui.CloseUi(ent.Owner, CyberwareCapsuleUiKey.Key, args.Buckle.Owner);
        UpdateUi(ent.Owner);
    }

    private void OnUiOpened(EntityUid uid, CyberwareCapsuleComponent comp, BoundUIOpenedEvent args)
    {
        UpdateUi(uid);
    }

    private void OnInteractUsing(EntityUid uid, CyberwareCapsuleComponent comp, InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<CyberwareImplantComponent>(args.Used))
            return;

        args.Handled = true;

        if (!_container.TryGetContainer(uid, CyberwareCapsuleComponent.StorageContainerId, out var storage))
            return;

        if (storage.ContainedEntities.Count >= comp.StorageCapacity)
        {
            _popup.PopupEntity(Loc.GetString("cyberware-storage-full"), uid, args.User);
            return;
        }

        if (_container.TryGetContainingContainer(args.Used, out var old) && !_container.Remove(args.Used, old))
            return;

        _container.Insert(args.Used, storage);
        UpdateUi(uid);
    }

    private void OnInstallMessage(EntityUid uid, CyberwareCapsuleComponent comp, CyberwareInstallMessage args)
    {
        if (!CanUseUi(uid, args.Actor))
            return;

        var patient = GetPatient(uid);
        if (patient == null || !CanControl(args.Actor, uid, patient.Value))
        {
            _popup.PopupEntity(Loc.GetString("cyberware-no-permission"), uid, args.Actor);
            return;
        }

        TryInstall((uid, comp), patient.Value, GetEntity(args.Implant), args.Actor);
    }

    private void OnRemoveMessage(EntityUid uid, CyberwareCapsuleComponent comp, CyberwareRemoveMessage args)
    {
        if (!CanUseUi(uid, args.Actor))
            return;

        var patient = GetPatient(uid);
        if (patient == null || !CanControl(args.Actor, uid, patient.Value))
        {
            _popup.PopupEntity(Loc.GetString("cyberware-no-permission"), uid, args.Actor);
            return;
        }

        TryRemove((uid, comp), patient.Value, GetEntity(args.Implant), args.Actor);
    }

    private void OnEjectMessage(EntityUid uid, CyberwareCapsuleComponent comp, CyberwareEjectMessage args)
    {
        if (!CanUseUi(uid, args.Actor))
            return;

        var implant = GetEntity(args.Implant);
        if (!_container.TryGetContainer(uid, CyberwareCapsuleComponent.StorageContainerId, out var storage)
            || !storage.Contains(implant)
            || !_container.Remove(implant, storage))
        {
            return;
        }

        _hands.TryPickupAnyHand(args.Actor, implant);
        UpdateUi(uid);
    }

    private bool CanUseUi(EntityUid capsule, EntityUid actor)
    {
        return !TerminatingOrDeleted(capsule)
            && !TerminatingOrDeleted(actor)
            && HasComp<ActorComponent>(actor)
            && _ui.IsUiOpen(capsule, CyberwareCapsuleUiKey.Key, actor)
            && _blocker.CanInteract(actor, capsule)
            && _interaction.InRangeUnobstructed(actor, capsule);
    }

    /// <summary>Пациент управляет сам, пока в сознании; мёртвым пациентом может управлять любой; живым — только доступ медблока.</summary>
    private bool CanControl(EntityUid actor, EntityUid capsule, EntityUid patient)
    {
        if (actor == patient)
            return !_mobState.IsIncapacitated(actor);

        if (_mobState.IsDead(patient))
            return true;

        return TryComp<AccessReaderComponent>(capsule, out var reader) && _access.IsAllowed(actor, capsule, reader);
    }

    private EntityUid? GetPatient(EntityUid capsule)
    {
        if (!TryComp<StrapComponent>(capsule, out var strap))
            return null;

        foreach (var buckled in strap.BuckledEntities)
        {
            return buckled;
        }

        return null;
    }

    private bool TryInstall(Entity<CyberwareCapsuleComponent> capsule, EntityUid patient, EntityUid implant, EntityUid actor)
    {
        if (!TryComp<CyberwareImplantComponent>(implant, out var imp)
            || !_container.TryGetContainer(capsule, CyberwareCapsuleComponent.StorageContainerId, out var storage)
            || !storage.Contains(implant)
            || !_proto.TryIndex(imp.SlotType, out var slot))
        {
            return false;
        }

        EnsureComp<CyberwareImplantedComponent>(patient);
        EnsureComp<HumanityComponent>(patient);
        var body = _container.EnsureContainer<Container>(patient, CyberwareImplantedComponent.ContainerId);

        if (CountInSlot(body, imp.SlotType) >= slot.Capacity - slot.LockedSlots)
        {
            _popup.PopupEntity(Loc.GetString("cyberware-slot-full"), capsule, actor);
            return false;
        }

        if (!_container.Remove(implant, storage))
            return false;

        if (!_container.Insert(implant, body))
        {
            _container.Insert(implant, storage);
            return false;
        }

        foreach (var effect in imp.Effects)
        {
            effect.Apply(patient, EntityManager);
        }

        Refresh(patient);
        _popup.PopupEntity(Loc.GetString("cyberware-installed", ("implant", Name(implant))), patient, actor, PopupType.Medium);
        UpdateUi(capsule);
        return true;
    }

    private bool TryRemove(Entity<CyberwareCapsuleComponent> capsule, EntityUid patient, EntityUid implant, EntityUid actor)
    {
        if (!TryComp<CyberwareImplantComponent>(implant, out var imp)
            || !_container.TryGetContainer(patient, CyberwareImplantedComponent.ContainerId, out var body)
            || !body.Contains(implant))
        {
            return false;
        }

        if (imp.RemovalMode == CyberwareRemovalMode.Locked)
        {
            _popup.PopupEntity(Loc.GetString("cyberware-remove-locked"), capsule, actor);
            return false;
        }

        _container.TryGetContainer(capsule, CyberwareCapsuleComponent.StorageContainerId, out var storage);
        var fragile = imp.RemovalMode == CyberwareRemovalMode.Fragile;

        if (!fragile && (storage == null || storage.ContainedEntities.Count >= capsule.Comp.StorageCapacity))
        {
            _popup.PopupEntity(Loc.GetString("cyberware-storage-full"), capsule, actor);
            return false;
        }

        if (!_container.Remove(implant, body))
            return false;

        foreach (var effect in imp.Effects)
        {
            effect.Remove(patient, EntityManager);
        }

        if (TryComp<HumanityComponent>(patient, out var humanity))
        {
            humanity.PermanentLoss += imp.HumanityCost * (1f - Math.Clamp(imp.RefundFraction, 0f, 1f));
            Dirty(patient, humanity);
        }

        var name = Name(implant);

        if (fragile)
        {
            QueueDel(implant);
            _popup.PopupEntity(Loc.GetString("cyberware-removed-broken", ("implant", name)), patient, actor, PopupType.MediumCaution);
        }
        else
        {
            _container.Insert(implant, storage!);
            _popup.PopupEntity(Loc.GetString("cyberware-removed", ("implant", name)), patient, actor, PopupType.Medium);
        }

        Refresh(patient);
        UpdateUi(capsule);
        return true;
    }

    private int CountInSlot(BaseContainer body, string slotType)
    {
        var count = 0;
        foreach (var item in body.ContainedEntities)
        {
            if (TryComp<CyberwareImplantComponent>(item, out var imp) && imp.SlotType == slotType)
                count++;
        }

        return count;
    }

    /// <summary>Пересчитывает суммарные параметры имплантов тела и обновляет человечность.</summary>
    public void Refresh(EntityUid patient)
    {
        if (!TryComp<CyberwareImplantedComponent>(patient, out var implanted))
            return;

        var cost = 0f;
        implanted.Aggregate.Clear();

        if (_container.TryGetContainer(patient, CyberwareImplantedComponent.ContainerId, out var body))
        {
            foreach (var item in body.ContainedEntities)
            {
                if (!TryComp<CyberwareImplantComponent>(item, out var imp))
                    continue;

                cost += imp.HumanityCost;

                foreach (var effect in imp.Effects)
                {
                    effect.Collect(implanted.Aggregate);
                }
            }
        }

        implanted.TotalCost = cost;

        if (TryComp<HumanityComponent>(patient, out var humanity))
        {
            humanity.MaxBonus = implanted.Aggregate.Get(CyberwareParameters.HumanityMax, 0f);
            Dirty(patient, humanity);
        }

        var ev = new CyberwareParametersChangedEvent(patient, implanted.Aggregate);
        RaiseLocalEvent(patient, ref ev);

        _movement.RefreshMovementSpeedModifiers(patient);
        _metabolizer.UpdateMetabolicMultiplier(patient);
        _humanity.Recalculate(patient);
    }

    private void UpdateUi(EntityUid capsule)
    {
        if (!_ui.HasUi(capsule, CyberwareCapsuleUiKey.Key))
            return;

        var installed = new List<CyberwareImplantInfo>();
        var stored = new List<CyberwareImplantInfo>();
        var patient = GetPatient(capsule);
        var humanity = 100f;
        var maxHumanity = 100f;
        var stageText = string.Empty;
        var psychosis = false;
        var thresholds = new List<float>();

        if (patient is { } p)
        {
            if (TryComp<HumanityComponent>(p, out var comp))
            {
                humanity = comp.Current;
                maxHumanity = comp.Max + comp.MaxBonus;

                if (comp.StageIndex >= 0 && comp.StageIndex < comp.Stages.Count)
                    stageText = comp.Stages[comp.StageIndex].Message;

                foreach (var stage in comp.Stages)
                {
                    thresholds.Add(stage.Below);
                }
            }

            psychosis = HasComp<CyberpsychosisComponent>(p);

            if (_container.TryGetContainer(p, CyberwareImplantedComponent.ContainerId, out var body))
                AddInfos(body, installed);
        }

        if (_container.TryGetContainer(capsule, CyberwareCapsuleComponent.StorageContainerId, out var storage))
            AddInfos(storage, stored);

        var state = new CyberwareCapsuleBuiState(
            patient != null,
            patient == null ? null : GetNetEntity(patient.Value),
            humanity,
            maxHumanity,
            thresholds,
            stageText,
            psychosis,
            installed,
            stored);
        _ui.SetUiState(capsule, CyberwareCapsuleUiKey.Key, state);
    }

    private void AddInfos(BaseContainer container, List<CyberwareImplantInfo> list)
    {
        foreach (var item in container.ContainedEntities)
        {
            if (!TryComp<CyberwareImplantComponent>(item, out var imp))
                continue;

            list.Add(new CyberwareImplantInfo(
                GetNetEntity(item), Name(item), imp.SlotType.Id, imp.HumanityCost, imp.Class, imp.RemovalMode));
        }
    }
}
