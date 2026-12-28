// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using Content.Shared.Examine;
using Content.Shared.Wires;
using Robust.Shared.Map.Components;
using static Content.Server.DeadSpace._Soyuz.Fusion.FusionPhysics;

namespace Content.Server.DeadSpace._Soyuz.Fusion;

/// <summary>Bind the four contacts and publish only prepaid energy before each network solve.</summary>
public sealed partial class FusionPowerSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;

    [Dependency] private SharedWiresSystem _wires = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;

    private const string CoilSlot = "fusion-coil";
    private const string LiningSlot = "fusion-lining";
    private const string InsertSlot = "fusion-insert";

    private void SetSlotLock(EntityUid uid, string slot, bool locked)
    {
        if (TryComp(uid, out ItemSlotsComponent? slots))
            _slots.SetLock(uid, slot, locked, slots);
    }

    private void LockChamber(EntityUid uid, bool locked)
    {
        SetSlotLock(uid, CoilSlot, locked);
        SetSlotLock(uid, LiningSlot, locked);
    }

    public override void Initialize()
    {
        UpdatesBefore.Add(typeof(PowerNetSystem));
        SubscribeLocalEvent<FusionChamberComponent, ExaminedEvent>(OnExamineChamber);
        SubscribeLocalEvent<NeutronConverterComponent, ExaminedEvent>(OnExamineModule);
        SubscribeLocalEvent<FusionChamberComponent, MapInitEvent>((uid, _, _) =>
            LockChamber(uid, !_wires.IsPanelOpen(uid)));
        SubscribeLocalEvent<NeutronConverterComponent, MapInitEvent>((uid, _, _) =>
            SetSlotLock(uid, InsertSlot, !_wires.IsPanelOpen(uid)));
        SubscribeLocalEvent<FusionChamberComponent, PanelChangedEvent>(
            (Entity<FusionChamberComponent> ent, ref PanelChangedEvent ev) => LockChamber(ent.Owner, !ev.Open));
        SubscribeLocalEvent<NeutronConverterComponent, PanelChangedEvent>(
            (Entity<NeutronConverterComponent> ent, ref PanelChangedEvent ev) =>
                SetSlotLock(ent.Owner, InsertSlot, !ev.Open));
    }

    private string PartName(EntityUid uid, string slot, string fallback) =>
        _slots.GetItemOrNull(uid, slot) is {} part ? Name(part) : Loc.GetString(fallback);

    private void OnExamineChamber(Entity<FusionChamberComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;
        args.PushText(Loc.GetString("fusion-examine-ports"));
        args.PushText(Loc.GetString("fusion-examine-chamber",
            ("coil", PartName(ent.Owner, CoilSlot, "fusion-coil-standard")),
            ("lining", PartName(ent.Owner, LiningSlot, "fusion-lining-bare"))));
    }

    private void OnExamineModule(Entity<NeutronConverterComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushText(Loc.GetString("fusion-examine-module",
                ("insert", PartName(ent.Owner, InsertSlot, "fusion-insert-standard"))));
    }

    private void ReadChamberParts(EntityUid uid, FusionChamberComponent chamber)
    {
        chamber.Coil = _slots.GetItemOrNull(uid, CoilSlot) is {} coilId && TryComp(coilId, out FusionCoilComponent? coil)
            ? coil.Kind : FusionCoil.Standard;
        chamber.Lining = _slots.GetItemOrNull(uid, LiningSlot) is {} liningId && TryComp(liningId, out FusionLiningComponent? lining)
            ? lining.Kind : FusionLining.Bare;
    }

    public override void Update(float frameTime)
    {
        if (frameTime <= 0)
            return;

        var separators = EntityQueryEnumerator<IsotopeSeparatorComponent, PowerConsumerComponent>();
        while (separators.MoveNext(out var uid, out var s, out var power))
            power.DrawRate = s.Enabled && Transform(uid).Anchored ? s.Demand : 0;

        var modules = EntityQueryEnumerator<NeutronConverterComponent, PowerSupplierComponent>();
        while (modules.MoveNext(out var moduleUid, out var m, out var supply))
        {
            m.Insert = _slots.GetItemOrNull(moduleUid, InsertSlot) is {} part && TryComp(part, out FusionInsertComponent? insert)
                ? insert.Kind : FusionInsert.Standard;
            m.Chamber = null;
            supply.MaxSupply = 0;
        }

        var cores = EntityQueryEnumerator<FusionChamberComponent, PowerConsumerComponent, TransformComponent>();
        while (cores.MoveNext(out var uid, out var c, out var load, out var xform))
        {
            ReadChamberParts(uid, c);
            Array.Clear(c.Slots);
            var online = xform.Anchored && !_wires.IsPanelOpen(uid);
            if (!online || xform.GridUid is not { } gridUid ||
                !TryComp(gridUid, out MapGridComponent? grid))
            {
                load.DrawRate = 0;
                continue;
            }

            var localSupply = 0f;
            var center = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
            for (var i = 0; i < c.Slots.Length; i++)
            {
                var cell = center + (Vector2i) (Directions[i] * 3);
                foreach (var id in _map.GetAnchoredEntities(gridUid, grid, cell))
                {
                    if (!TryComp(id, out NeutronConverterComponent? module) || module.Chamber != null ||
                        !TryComp(id, out PowerSupplierComponent? supplier) || TerminatingOrDeleted(id) ||
                        _wires.IsPanelOpen(id))
                        continue;
                    var transform = Transform(id);
                    if (!transform.Anchored || transform.ParentUid != xform.ParentUid ||
                        !Fits(transform.LocalPosition - xform.LocalPosition, transform.LocalRotation.RotateVec(-Vector2.UnitY), i))
                        continue;

                    c.Slots[i] = id;
                    module.Chamber = uid;
                    if (module.Enabled && module.Integrity > 0)
                    {
                        // Only the last step's prepaid electrical energy may enter the grid.
                        supplier.MaxSupply = Positive(module.Pending / frameTime * Mega);
                        supplier.SupplyRampTolerance = supplier.MaxSupply;
                        if (supplier.Enabled && load.Net != null && supplier.Net == load.Net)
                            localSupply += supplier.MaxSupply / Mega;
                    }
                    break;
                }
            }
            Regulate(c, localSupply, frameTime);
            load.DrawRate = Positive(c.Demand * Mega);
        }
    }
}
