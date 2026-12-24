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

public sealed partial class SoyuzCyberwareSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private SharedMetabolizerSystem _metabolizer = default!;
    [Dependency] private SoyuzHumanitySystem _humanity = default!;
    [Dependency] private SoyuzCyberwareProfileSystem _profile = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<SoyuzCyberwareCapsuleComponent, ComponentInit>(OnCapsuleInit);
        SubscribeLocalEvent<SoyuzCyberwareCapsuleComponent, StrappedEvent>(OnStrapped);
        SubscribeLocalEvent<SoyuzCyberwareCapsuleComponent, UnstrappedEvent>(OnUnstrapped);
        SubscribeLocalEvent<SoyuzCyberwareCapsuleComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<SoyuzCyberwareCapsuleComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<SoyuzCyberwareCapsuleComponent, SoyuzCyberwareInstallMessage>(OnInstallMessage);
        SubscribeLocalEvent<SoyuzCyberwareCapsuleComponent, SoyuzCyberwareRemoveMessage>(OnRemoveMessage);
        SubscribeLocalEvent<SoyuzCyberwareCapsuleComponent, SoyuzCyberwareEjectMessage>(OnEjectMessage);

        SubscribeLocalEvent<SoyuzCyberwareProfileComponent, MapInitEvent>(SoyuzOnProfileMapInit);
        SubscribeLocalEvent<SoyuzCyberwareImplantedComponent, ComponentInit>(OnImplantedInit);
        SubscribeLocalEvent<SoyuzCyberwareImplantedComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<SoyuzCyberwareImplantedComponent, GetMetabolicMultiplierEvent>(OnGetMetabolic);
    }

    private void SoyuzOnProfileMapInit(Entity<SoyuzCyberwareProfileComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Pending = ent.Comp.Implants.Count > 0;
    }

    public override void Update(float frameTime)
    {
        List<EntityUid>? pending = null;
        var query = EntityQueryEnumerator<SoyuzCyberwareProfileComponent>();

        while (query.MoveNext(out var uid, out var comp))
        {
            if (!comp.Pending)
                continue;

            comp.Pending = false;
            pending ??= new List<EntityUid>();
            pending.Add(uid);
        }

        if (pending == null)
            return;

        foreach (var uid in pending)
        {
            if (!TerminatingOrDeleted(uid) && TryComp<SoyuzCyberwareProfileComponent>(uid, out var comp))
                SoyuzInstallDefaults((uid, comp));
        }
    }

    /// <summary>Ставит импланты из профиля сущности без капсулы. Выполняется на тик позже появления, когда у тела уже есть органы.</summary>
    private void SoyuzInstallDefaults(Entity<SoyuzCyberwareProfileComponent> ent)
    {
        EnsureComp<SoyuzCyberwareImplantedComponent>(ent);
        EnsureComp<SoyuzHumanityComponent>(ent);
        var body = _container.EnsureContainer<Container>(ent, SoyuzCyberwareImplantedComponent.ContainerId);
        var coordinates = Transform(ent).Coordinates;

        foreach (var id in ent.Comp.Implants)
        {
            var implant = Spawn(id, coordinates);

            if (!TryComp<SoyuzCyberwareImplantComponent>(implant, out var imp) || !_proto.TryIndex(imp.SlotType, out var slot))
            {
                Log.Error($"Cyberware profile: {id} is not a cyberware implant (entity {ToPrettyString(ent)})");
                Del(implant);
                continue;
            }

            var (capacity, locked) = _profile.SoyuzGetSlot(ent, slot);

            if (CountInSlot(body, imp.SlotType) >= capacity - locked || !_container.Insert(implant, body))
            {
                Log.Warning($"Cyberware profile: no free slot {imp.SlotType} for {id} on {ToPrettyString(ent)}");
                Del(implant);
                continue;
            }

            foreach (var effect in imp.Effects)
            {
                effect.Apply(ent, EntityManager);
            }
        }

        Refresh(ent);
    }

    private void OnCapsuleInit(Entity<SoyuzCyberwareCapsuleComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<Container>(ent, SoyuzCyberwareCapsuleComponent.StorageContainerId);
    }

    private void OnImplantedInit(Entity<SoyuzCyberwareImplantedComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<Container>(ent, SoyuzCyberwareImplantedComponent.ContainerId);
    }

    private void OnRefreshSpeed(EntityUid uid, SoyuzCyberwareImplantedComponent comp, RefreshMovementSpeedModifiersEvent args)
    {
        args.ModifySpeed(
            comp.Aggregate.Get(SoyuzCyberwareParameters.WalkSpeed, 1f),
            comp.Aggregate.Get(SoyuzCyberwareParameters.SprintSpeed, 1f));
    }

    private void OnGetMetabolic(Entity<SoyuzCyberwareImplantedComponent> ent, ref GetMetabolicMultiplierEvent args)
    {
        args.Multiplier *= ent.Comp.Aggregate.Get(SoyuzCyberwareParameters.MetabolismInterval, 1f);
    }

    private void OnStrapped(Entity<SoyuzCyberwareCapsuleComponent> ent, ref StrappedEvent args)
    {
        var patient = args.Buckle.Owner;
        EnsureComp<SoyuzHumanityComponent>(patient);

        if (HasComp<ActorComponent>(patient))
            _ui.OpenUi(ent.Owner, SoyuzCyberwareCapsuleUiKey.Key, patient);

        UpdateUi(ent.Owner);
    }

    private void OnUnstrapped(Entity<SoyuzCyberwareCapsuleComponent> ent, ref UnstrappedEvent args)
    {
        _ui.CloseUi(ent.Owner, SoyuzCyberwareCapsuleUiKey.Key, args.Buckle.Owner);
        UpdateUi(ent.Owner);
    }

    private void OnUiOpened(EntityUid uid, SoyuzCyberwareCapsuleComponent comp, BoundUIOpenedEvent args)
    {
        UpdateUi(uid);
    }

    private void OnInteractUsing(EntityUid uid, SoyuzCyberwareCapsuleComponent comp, InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<SoyuzCyberwareImplantComponent>(args.Used))
            return;

        args.Handled = true;

        if (!_container.TryGetContainer(uid, SoyuzCyberwareCapsuleComponent.StorageContainerId, out var storage))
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

    private void OnInstallMessage(EntityUid uid, SoyuzCyberwareCapsuleComponent comp, SoyuzCyberwareInstallMessage args)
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

    private void OnRemoveMessage(EntityUid uid, SoyuzCyberwareCapsuleComponent comp, SoyuzCyberwareRemoveMessage args)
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

    private void OnEjectMessage(EntityUid uid, SoyuzCyberwareCapsuleComponent comp, SoyuzCyberwareEjectMessage args)
    {
        if (!CanUseUi(uid, args.Actor))
            return;

        var implant = GetEntity(args.Implant);
        if (!_container.TryGetContainer(uid, SoyuzCyberwareCapsuleComponent.StorageContainerId, out var storage)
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
            && _ui.IsUiOpen(capsule, SoyuzCyberwareCapsuleUiKey.Key, actor)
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

    private bool TryInstall(Entity<SoyuzCyberwareCapsuleComponent> capsule, EntityUid patient, EntityUid implant, EntityUid actor)
    {
        if (!TryComp<SoyuzCyberwareImplantComponent>(implant, out var imp)
            || !_container.TryGetContainer(capsule, SoyuzCyberwareCapsuleComponent.StorageContainerId, out var storage)
            || !storage.Contains(implant)
            || !_proto.TryIndex(imp.SlotType, out var slot))
        {
            return false;
        }

        EnsureComp<SoyuzCyberwareImplantedComponent>(patient);
        EnsureComp<SoyuzHumanityComponent>(patient);
        var body = _container.EnsureContainer<Container>(patient, SoyuzCyberwareImplantedComponent.ContainerId);

        var (capacity, locked) = _profile.SoyuzGetSlot(patient, slot);

        if (CountInSlot(body, imp.SlotType) >= capacity - locked)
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

        Log.Info($"Cyberware install: {ToPrettyString(implant)} on {ToPrettyString(patient)}, effects: {imp.Effects.Count}");

        foreach (var effect in imp.Effects)
        {
            effect.Apply(patient, EntityManager);
        }

        Refresh(patient);
        _popup.PopupEntity(Loc.GetString("cyberware-installed", ("implant", Name(implant))), patient, actor, PopupType.Medium);
        UpdateUi(capsule);
        return true;
    }

    private bool TryRemove(Entity<SoyuzCyberwareCapsuleComponent> capsule, EntityUid patient, EntityUid implant, EntityUid actor)
    {
        if (!TryComp<SoyuzCyberwareImplantComponent>(implant, out var imp)
            || !_container.TryGetContainer(patient, SoyuzCyberwareImplantedComponent.ContainerId, out var body)
            || !body.Contains(implant))
        {
            return false;
        }

        if (imp.RemovalMode == SoyuzCyberwareRemovalMode.Locked)
        {
            _popup.PopupEntity(Loc.GetString("cyberware-remove-locked"), capsule, actor);
            return false;
        }

        _container.TryGetContainer(capsule, SoyuzCyberwareCapsuleComponent.StorageContainerId, out var storage);
        var fragile = imp.RemovalMode == SoyuzCyberwareRemovalMode.Fragile;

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

        if (TryComp<SoyuzHumanityComponent>(patient, out var humanity))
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
            if (TryComp<SoyuzCyberwareImplantComponent>(item, out var imp) && imp.SlotType == slotType)
                count++;
        }

        return count;
    }

    /// <summary>Пересчитывает суммарные параметры имплантов тела и обновляет человечность.</summary>
    public void Refresh(EntityUid patient)
    {
        if (!TryComp<SoyuzCyberwareImplantedComponent>(patient, out var implanted))
            return;

        var cost = 0f;
        implanted.Aggregate.Clear();

        if (_container.TryGetContainer(patient, SoyuzCyberwareImplantedComponent.ContainerId, out var body))
        {
            foreach (var item in body.ContainedEntities)
            {
                if (!TryComp<SoyuzCyberwareImplantComponent>(item, out var imp))
                    continue;

                cost += imp.HumanityCost;
                implanted.Aggregate.Strength = imp.Quality;

                foreach (var effect in imp.Effects)
                {
                    effect.Collect(implanted.Aggregate);
                }
            }
        }

        implanted.Aggregate.Strength = 1f;
        implanted.TotalCost = cost;

        if (TryComp<SoyuzHumanityComponent>(patient, out var humanity))
        {
            humanity.MaxBonus = implanted.Aggregate.Get(SoyuzCyberwareParameters.HumanityMax, 0f);
            Dirty(patient, humanity);
        }

        var ev = new SoyuzCyberwareParametersChangedEvent(patient, implanted.Aggregate);
        RaiseLocalEvent(patient, ref ev);

        _movement.RefreshMovementSpeedModifiers(patient);
        _metabolizer.UpdateMetabolicMultiplier(patient);
        _humanity.Recalculate(patient);
    }

    private void UpdateUi(EntityUid capsule)
    {
        if (!_ui.HasUi(capsule, SoyuzCyberwareCapsuleUiKey.Key))
            return;

        var installed = new List<SoyuzCyberwareImplantInfo>();
        var stored = new List<SoyuzCyberwareImplantInfo>();
        var patient = GetPatient(capsule);
        var humanity = 100f;
        var maxHumanity = 100f;
        var stageText = string.Empty;
        var psychosis = false;
        var thresholds = new List<float>();
        var humanityEnabled = true;

        if (patient is { } p)
        {
            humanityEnabled = _profile.SoyuzIsHumanityEnabled(p);

            if (TryComp<SoyuzHumanityComponent>(p, out var comp))
            {
                humanity = comp.Current;
                maxHumanity = _humanity.SoyuzGetMax(p, comp);

                if (comp.StageIndex >= 0 && comp.StageIndex < comp.Stages.Count)
                    stageText = comp.Stages[comp.StageIndex].Message;

                foreach (var stage in comp.Stages)
                {
                    thresholds.Add(stage.Below);
                }
            }

            psychosis = HasComp<SoyuzCyberpsychosisComponent>(p);

            if (_container.TryGetContainer(p, SoyuzCyberwareImplantedComponent.ContainerId, out var body))
                AddInfos(body, installed);
        }

        if (_container.TryGetContainer(capsule, SoyuzCyberwareCapsuleComponent.StorageContainerId, out var storage))
            AddInfos(storage, stored);

        var state = new SoyuzCyberwareCapsuleBuiState(
            patient != null,
            patient == null ? null : GetNetEntity(patient.Value),
            humanity,
            maxHumanity,
            thresholds,
            stageText,
            psychosis,
            installed,
            stored,
            humanityEnabled,
            SoyuzBuildSlotStates(patient));
        _ui.SetUiState(capsule, SoyuzCyberwareCapsuleUiKey.Key, state);
    }

    private List<SoyuzCyberwareSlotState> SoyuzBuildSlotStates(EntityUid? patient)
    {
        var list = new List<SoyuzCyberwareSlotState>();

        foreach (var slot in _proto.EnumeratePrototypes<SoyuzCyberwareSlotPrototype>())
        {
            var (capacity, locked) = patient is { } body
                ? _profile.SoyuzGetSlot(body, slot)
                : (slot.Capacity, slot.LockedSlots);

            list.Add(new SoyuzCyberwareSlotState(slot.ID, capacity, locked));
        }

        return list;
    }

    private void AddInfos(BaseContainer container, List<SoyuzCyberwareImplantInfo> list)
    {
        foreach (var item in container.ContainedEntities)
        {
            if (!TryComp<SoyuzCyberwareImplantComponent>(item, out var imp))
                continue;

            var effects = new List<string>();

            foreach (var effect in imp.Effects)
            {
                effect.AppendDescription(effects);
            }

            if (imp.Quality != 1f)
                effects.Add(Loc.GetString("soyuz-assembly-effect-strength", ("percent", (int) MathF.Round(imp.Quality * 100f))));

            list.Add(new SoyuzCyberwareImplantInfo(
                GetNetEntity(item),
                Name(item),
                Description(item),
                imp.SlotType.Id,
                imp.HumanityCost,
                imp.Class,
                imp.RemovalMode,
                effects));
        }
    }
}
