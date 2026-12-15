// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Linq;
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared.Atmos;
using Content.Shared.DeadSpace._Soyuz.RepairOrders;
using Content.Shared.Doors.Components;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.RepairOrders;

public sealed partial class RepairShuttleSaleSystem
{
    private const int MaxAppraisalTiles = 4096;
    private const int MaxAppraisalStructures = 16384;
    private const float ChargeTolerance = 1f;

    internal Inspection Inspect(Berth berth)
    {
        var counts = new Dictionary<string, int>();
        var batteries = new Dictionary<EntityUid, float>();
        if (!TryComp<MapGridComponent>(berth.Grid, out var mapGrid) ||
            !TryComp<ShuttleComponent>(berth.Grid, out var shuttle) ||
            !TryComp<GridAtmosphereComponent>(berth.Grid, out var atmosphere) ||
            !_prototypes.TryIndex(RepairShuttleSaleRules.ScoreProfile, out var score) || score.FloorTilePoints <= 0)
            return new Inspection(0, counts, batteries, "repair-shuttle-sale-ineligible");

        var cells = new Dictionary<Vector2i, HullCell>();
        var profiles = _prototypes.EnumeratePrototypes<RepairShuttleSaleProfilePrototype>().ToArray();
        var equipmentTypes = profiles.SelectMany(profile => profile.Equipment.Keys).ToHashSet();
        var aliases = new Dictionary<EntProtoId, EntProtoId>();
        foreach (var profile in profiles)
        {
            foreach (var (variant, canonical) in profile.Aliases)
                aliases.TryAdd(variant, canonical);
        }
        var equipmentFamily = new Dictionary<string, string[]>();
        var structures = new Dictionary<string, (int Value, int Count)>();
        var tileCounts = new int[(int) RepairTileLayer.Floor + 1];
        var values = _validation.GetValueCatalog();
        var grid = new Entity<MapGridComponent>(berth.Grid, mapGrid);
        var dockTransform = Transform(berth.ShipDock);
        var dockCell = _map.CoordinatesToTile(grid.Owner, grid.Comp, dockTransform.Coordinates);
        var inwardPoint = dockTransform.LocalPosition - dockTransform.LocalRotation.ToWorldVec() * grid.Comp.TileSize;
        var inwardCell = _map.CoordinatesToTile(grid.Owner, grid.Comp, new EntityCoordinates(grid.Owner, inwardPoint));
        var hasPilotConsole = false;
        var hasGeneration = false;
        var apcInvalid = false;
        var count = 0;
        var seen = new HashSet<EntityUid>();
        var tileEnumerator = _map.GetAllTilesEnumerator(grid.Owner, grid.Comp);
        while (tileEnumerator.MoveNext(out var tileRef))
        {
            if (tileRef is not { } tile)
                continue;
            if (cells.Count == MaxAppraisalTiles)
                return new Inspection(0, counts, batteries, "repair-shuttle-sale-too-large");

            var layer = RepairValueCatalog.GetTileLayer((ContentTileDefinition) _tiles[tile.Tile.TypeId]);
            tileCounts[(int) layer]++;
            var hasDoor = false;
            var anchored = _map.GetAnchoredEntitiesEnumerator(grid.Owner, grid.Comp, tile.GridIndices);
            while (anchored.MoveNext(out var entry))
            {
                var uid = entry.Value;
                if (!TryComp(uid, out TransformComponent? xform) || xform.ParentUid != grid.Owner || !xform.Anchored)
                    continue;

                hasDoor |= HasComp<DoorComponent>(uid);
                if (!seen.Add(uid))
                    continue;
                if (++count > MaxAppraisalStructures)
                    return new Inspection(0, counts, batteries, "repair-shuttle-sale-too-large");

                var powered = HasLocalPower(uid, grid.Owner);
                hasPilotConsole |= HasComp<ShuttleConsoleComponent>(uid) && powered;
                hasGeneration |= TryComp<PowerSupplierComponent>(uid, out var supply) &&
                    supply is { Enabled: true, Net: not null, MaxSupply: > 0 };
                if (TryComp<ApcComponent>(uid, out var apc) && apc.MainBreakerEnabled)
                {
                    if (TryReadBatteryCharge(uid, out var charge))
                        batteries.Add(uid, charge);
                    else
                        apcInvalid = true;
                }

                if (HasComp<MobStateComponent>(uid) || MetaData(uid).EntityPrototype is not { } prototype)
                    continue;

                if (powered)
                {
                    if (!equipmentFamily.TryGetValue(prototype.ID, out var matching))
                    {
                        matching = _prototypes.EnumerateAllParents<EntityPrototype>(prototype.ID, includeSelf: true)
                            .Select(parent => new EntProtoId(parent.id))
                            .Select(id => aliases.GetValueOrDefault(id, id))
                            .Where(equipmentTypes.Contains).Select(id => id.Id).Distinct().ToArray();
                        equipmentFamily.Add(prototype.ID, matching);
                    }
                    foreach (var id in matching)
                        counts[id] = counts.GetValueOrDefault(id) + 1;
                }

                if (!structures.TryGetValue(prototype.ID, out var appraisal))
                {
                    if (!values.IsExplicitlyExcluded(prototype.ID) && _protection.CanProcedurallyDamage(prototype))
                        appraisal.Value = values.TryResolve(prototype.ID, out var points) ? points : RepairShuttleSaleRules.DefaultStructureValue;
                    structures.Add(prototype.ID, appraisal);
                }
                if (appraisal.Value > 0 && !_protection.HasProtectedComponent(uid))
                {
                    appraisal.Count++;
                    structures[prototype.ID] = appraisal;
                }
            }

            var deck = layer >= RepairTileLayer.Plating;
            var open = new Entity<GridAtmosphereComponent?>(grid.Owner, atmosphere);
            var walkable = deck && !_collision.IsBlocked(grid, tile.GridIndices, collisionMask: (int) CollisionGroup.MobMask);
            cells.Add(tile.GridIndices, new HullCell(deck, walkable, hasDoor,
                _atmos.GetAirflowDirections(open, tile.GridIndices)));
        }

        var status = !hasPilotConsole ? "repair-shuttle-sale-pilot"
            : !shuttle.Enabled || !shuttle.LinearThrust.Any(thrust => thrust > 0) ? "repair-shuttle-sale-thruster"
            : !hasGeneration ? "repair-shuttle-sale-power-source"
            : apcInvalid || batteries.Count == 0 ? "repair-shuttle-sale-power-apc"
            : !HasAccessibleRoom(cells, inwardCell, dockCell) ? "repair-shuttle-sale-room"
            : "repair-shuttle-sale-ready";
        var appraisalEntries = new List<RepairShuttleSaleAppraisalEntry>();
        var floors = tileCounts[(int) RepairTileLayer.Floor];
        var plating = floors + tileCounts[(int) RepairTileLayer.Plating];
        var lattice = plating + tileCounts[(int) RepairTileLayer.Lattice];
        if (lattice > 0)
            appraisalEntries.Add(new RepairShuttleSaleAppraisalEntry(RepairValueCatalog.StandardLattice.Id, true, lattice, score.FloorTilePoints));
        if (plating > 0)
            appraisalEntries.Add(new RepairShuttleSaleAppraisalEntry(RepairValueCatalog.StandardPlating.Id, true, plating, score.FloorTilePoints));
        if (floors > 0)
            appraisalEntries.Add(new RepairShuttleSaleAppraisalEntry(RepairValueCatalog.StandardFloor.Id, true, floors, score.FloorTilePoints));

        foreach (var (id, appraisal) in structures)
        {
            if (appraisal.Count > 0)
                appraisalEntries.Add(new RepairShuttleSaleAppraisalEntry(id, false, appraisal.Count, appraisal.Value));
        }
        var price = appraisalEntries.Sum(entry => (long) entry.Count * entry.UnitValue);
        return new Inspection(price, counts, batteries, status, appraisalEntries.ToArray());
    }

    private bool HasLocalPower(EntityUid uid, EntityUid grid)
    {
        if (!TryComp<ApcPowerReceiverComponent>(uid, out var receiver))
            return true;
        return _power.IsPowered(uid, receiver) &&
            (!receiver.NeedsPower || receiver.Provider is { } provider &&
                Transform(provider.Owner).GridUid == grid);
    }

    private bool TryReadBatteryCharge(EntityUid uid, out float charge)
    {
        charge = 0;
        if (!TryComp<PowerNetworkBatteryComponent>(uid, out var battery) ||
            !battery.Enabled || battery.NetworkBattery.Capacity <= 0)
            return false;

        charge = battery.NetworkBattery.CurrentStorage;
        return float.IsFinite(charge);
    }

    private bool TryFinishPowerSample(EntityUid grid, Dictionary<EntityUid, float> previous,
        out Dictionary<EntityUid, float> current)
    {
        current = new Dictionary<EntityUid, float>(previous.Count);
        foreach (var uid in previous.Keys)
        {
            if (!TryComp<ApcComponent>(uid, out var apc) || !apc.MainBreakerEnabled ||
                !TryComp(uid, out TransformComponent? xform) || !xform.Anchored || xform.ParentUid != grid ||
                !TryReadBatteryCharge(uid, out var charge))
                return false;

            current.Add(uid, charge);
        }
        return StablePower(previous, current);
    }

    internal static bool StablePower(Dictionary<EntityUid, float> previous, Dictionary<EntityUid, float> current)
        => previous.Count > 0 && previous.Count == current.Count &&
            previous.All(sample => current.TryGetValue(sample.Key, out var charge) && charge + ChargeTolerance >= sample.Value);

    internal static bool HasAccessibleRoom(Dictionary<Vector2i, HullCell> cells, Vector2i entrance, Vector2i dock)
    {
        if (!cells.TryGetValue(entrance, out var entry) || !entry.Walkable && !entry.Door)
            return false;

        // Walk through openable interior doors, then measure each independent air volume.
        var access = new Queue<Vector2i>();
        var reached = new HashSet<Vector2i> { entrance };
        var checkedAir = new HashSet<Vector2i>();
        var air = new Queue<Vector2i>();
        access.Enqueue(entrance);
        while (access.TryDequeue(out var position))
        {
            var cell = cells[position];
            foreach (var direction in Directions)
            {
                var next = position + direction.CardinalToIntVec();
                if (next != dock && cells.TryGetValue(next, out var nextCell) && nextCell.Deck &&
                    (cell.Airflow.IsFlagSet(direction) || cell.Door || nextCell.Door) &&
                    (nextCell.Walkable || nextCell.Door) && reached.Add(next))
                    access.Enqueue(next);
            }
        }

        foreach (var position in reached)
        {
            var cell = cells[position];
            if (cell.Walkable && checkedAir.Add(position))
            {
                var free = 0;
                var exposed = false;
                air.Enqueue(position);
                while (air.TryDequeue(out var airPosition))
                {
                    var airCell = cells[airPosition];
                    if (airCell.Walkable && reached.Contains(airPosition))
                        free++;
                    foreach (var direction in Directions)
                    {
                        if (!airCell.Airflow.IsFlagSet(direction))
                            continue;
                        var next = airPosition + direction.CardinalToIntVec();
                        // The docking airlock must be allowed to close and seal the hull.
                        if (next == dock)
                            continue;
                        if (!cells.TryGetValue(next, out var nextCell) || !nextCell.Deck)
                            exposed = true;
                        else if (checkedAir.Add(next))
                            air.Enqueue(next);
                    }
                }
                if (!exposed && free >= 6)
                    return true;
            }
        }
        return false;
    }

    internal readonly record struct HullCell(bool Deck, bool Walkable, bool Door, AtmosDirection Airflow);
}
