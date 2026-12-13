// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using System.Numerics;
using System.Linq;
using Content.Server.Construction;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.DeadSpace._Soyuz.RepairOrders;
using Content.Shared.Maps;
using Content.Shared.Tag;
using Robust.Server.Physics;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.RepairOrders;

/// <summary>
/// Builds immutable repair blueprints and incrementally validates only affected grid cells.
/// </summary>
public sealed partial class RepairOrderValidationSystem : EntitySystem
{
    [Dependency] private readonly ILogManager _logManager = default!;
    [Dependency] private readonly MapLoaderSystem _loader = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly IPrototypeManager _prototype = default!;
    [Dependency] private readonly SharedAtmosPipeLayersSystem _pipeLayers = default!;
    [Dependency] private readonly RepairOrderSystem _repairOrders = default!;
    [Dependency] private readonly TagSystem _tag = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly ITileDefinitionManager _tileDefinitions = default!;

    private readonly Dictionary<EntityUid, HashSet<Vector2i>> _dirtyCells = new();
    private readonly Dictionary<EntityUid, RepairScoreLookup> _scoreLookups = new();
    private readonly Dictionary<EntityUid, MapId> _temporaryTargetMaps = new();
    private readonly HashSet<EntityUid> _blueprintsShuttingDown = new();
    private RepairValueCatalog? _valueCatalog;
    private ISawmill _sawmill = default!;

    public override void Initialize()
    {
        base.Initialize();

        _sawmill = _logManager.GetSawmill("repair_orders");

        SubscribeLocalEvent<RepairBlueprintComponent, ComponentShutdown>(OnBlueprintShutdown);
        SubscribeLocalEvent<RepairBlueprintComponent, GridSplitEvent>(OnGridSplit);
        SubscribeLocalEvent<TransformComponent, EntityTerminatingEvent>(OnTransformTerminating);
        SubscribeLocalEvent<TransformComponent, AfterConstructionChangeEntityEvent>(OnConstructionChanged);
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
        SubscribeLocalEvent<AnchorStateChangedEvent>(OnAnchorStateChanged);
        SubscribeLocalEvent<TransformComponent, TrySetNextPipeLayerCompletedEvent>(OnPipeLayerCycled);
        SubscribeLocalEvent<TransformComponent, TrySettingPipeLayerCompletedEvent>(OnPipeLayerSet);
        _transform.OnGlobalMoveEvent += OnMove;
        _prototype.PrototypesReloaded += OnPrototypesReloaded;
    }

    public override void Shutdown()
    {
        _transform.OnGlobalMoveEvent -= OnMove;
        _prototype.PrototypesReloaded -= OnPrototypesReloaded;
        _valueCatalog = null;
        _dirtyCells.Clear();
        _scoreLookups.Clear();
        _temporaryTargetMaps.Clear();
        _blueprintsShuttingDown.Clear();
        base.Shutdown();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        _valueCatalog = null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_dirtyCells.Count == 0)
            return;

        var pending = _dirtyCells.ToArray();
        _dirtyCells.Clear();

        foreach (var (gridUid, cells) in pending)
        {
            if (!TryComp<RepairBlueprintComponent>(gridUid, out var blueprint) || !blueprint.Ready)
                continue;
            if (blueprint.ReconstructionPending)
            {
                if (!_dirtyCells.TryGetValue(gridUid, out var deferred))
                    _dirtyCells[gridUid] = deferred = new HashSet<Vector2i>();
                deferred.UnionWith(cells);
                continue;
            }
            RevalidateDirtyCells((gridUid, blueprint), cells);
        }
    }

    /// <summary>Flushes existing cell invalidations without rescanning the entire grid for a tablet quote.</summary>
    public bool RefreshDirtyCells(EntityUid grid)
    {
        if (!TryComp<RepairBlueprintComponent>(grid, out var blueprint) || !blueprint.Ready || blueprint.ReconstructionPending)
            return false;
        if (_dirtyCells.Remove(grid, out var cells))
            RevalidateDirtyCells((grid, blueprint), cells);
        return true;
    }

    private void RevalidateDirtyCells(Entity<RepairBlueprintComponent> grid, HashSet<Vector2i> cells)
    {
        var previousWorklist = GetWorklist(grid);
        var changed = false;
        foreach (var cell in cells)
            changed |= RevalidateCell(grid, cell);
        if (!changed)
            return;
        RecalculateProgress(grid.Comp, initializeMaxPoints: false);
        SyncProgress(grid, forceUiRefresh: WorklistChanged(previousWorklist, GetWorklist(grid)));
    }

    public void PublishReconstructionResult(EntityUid grid)
    {
        if (TryComp<RepairBlueprintComponent>(grid, out var blueprint) && blueprint.Ready)
            SyncProgress((grid, blueprint), forceUiRefresh: true);
    }

    /// <summary>
    /// Builds and validates all runtime state required by an order before it is published as active.
    /// On failure, no validation components or deferred dirty-cell state are retained on the damaged grid.
    /// </summary>
    public bool TryPrepareSession(
        EntityUid stationUid,
        int runtimeId,
        ProtoId<RepairOrderPrototype> orderPrototype,
        EntityUid gridUid,
        out ActiveRepairOrder preparedSession,
        RepairValueCatalog? values = null)
    {
        preparedSession = new ActiveRepairOrder(runtimeId, orderPrototype, gridUid);
        var runtimeAttached = false;
        var prepared = false;

        try
        {
            if (!TryComp<RepairOrderStationComponent>(stationUid, out var station) || station.Active != null)
            {
                _sawmill.Error(
                    $"Cannot prepare repair session for station {stationUid}: station state is missing or already active.");
                return false;
            }

            if (!TryComp<MapGridComponent>(gridUid, out _))
            {
                _sawmill.Error(
                    $"Cannot prepare repair session for station {stationUid}: damaged grid {gridUid} is invalid.");
                return false;
            }

            if (!TryGetOrderPrototype(orderPrototype, out var order))
                return false;

            var blueprint = EnsureComp<RepairBlueprintComponent>(gridUid);
            runtimeAttached = true;
            ResetBlueprintRuntime(blueprint, stationUid, orderPrototype);

            if (!TryBuildBlueprint((gridUid, blueprint), order, values ?? GetValueCatalog()))
                return false;

            blueprint.Ready = true;
            if (!RevalidateAll(gridUid))
            {
                _sawmill.Error(
                    $"Cannot prepare repair session for order {orderPrototype} on grid {gridUid}: initial validation failed.");
                return false;
            }

            preparedSession.CompletedTasks = blueprint.CompletedTasks;
            preparedSession.TotalTasks = blueprint.TotalTasks;
            preparedSession.BlueprintReady = blueprint.Ready;
            preparedSession.CurrentPoints = blueprint.CurrentPoints;
            preparedSession.Exclusions = RepairTechnicalExclusionSnapshot.Capture(blueprint);
            preparedSession.MaxPoints = blueprint.MaxPoints;
            _sawmill.Info(
                $"Prepared repair blueprint for order {orderPrototype} on grid {gridUid}: " +
                $"{blueprint.TotalTasks} target requirements, {blueprint.CompletedTasks} initially correct.");
            prepared = true;
            return true;
        }
        catch (Exception exception)
        {
            _sawmill.Error(
                $"Cannot prepare repair session for order {orderPrototype} on grid {gridUid}: {exception}");
            return false;
        }
        finally
        {
            if (!prepared && runtimeAttached)
                DiscardPreparedSession(gridUid);
        }
    }

    private static void ResetBlueprintRuntime(
        RepairBlueprintComponent blueprint,
        EntityUid stationUid,
        ProtoId<RepairOrderPrototype> orderPrototype)
    {
        blueprint.Station = stationUid;
        blueprint.OrderPrototype = orderPrototype;
        blueprint.TasksByCell.Clear();
        blueprint.RequirementIds.Clear();
        blueprint.WaivedRequirements.Clear();
        blueprint.NextRequirementId = 1;
        blueprint.MaxWaivedPoints = 0;
        blueprint.CanComplete = false;
        blueprint.ExpectedCells.Clear();
        blueprint.UnexpectedBaselineCells.Clear();
        blueprint.EntityIdentityRules.Clear();
        blueprint.TotalTasks = 0;
        blueprint.CompletedTasks = 0;
        blueprint.MaxPoints = 0;
        blueprint.CurrentPoints = 0;
        blueprint.Ready = false;
        blueprint.BaselineInitialized = false;
        blueprint.FullyMatchesTarget = false;
    }

    /// <summary>
    /// Removes validation state owned by an activation attempt which was not committed.
    /// </summary>
    public void DiscardPreparedSession(EntityUid gridUid)
    {
        _dirtyCells.Remove(gridUid);
        _scoreLookups.Remove(gridUid);
        DeleteTemporaryTargetMap(gridUid);
        if (!Exists(gridUid))
            return;

        if (MetaData(gridUid).EntityLifeStage < EntityLifeStage.Terminating &&
            !_blueprintsShuttingDown.Contains(gridUid))
        {
            RemComp<RepairBlueprintComponent>(gridUid);
        }
    }

    private bool TryGetOrderPrototype(
        ProtoId<RepairOrderPrototype> prototype,
        out RepairOrderPrototype order)
    {
        if (_prototype.TryIndex<RepairOrderPrototype>(prototype, out order!))
        {
            return true;
        }

        _sawmill.Error($"Cannot build repair blueprint: order prototype {prototype} no longer exists.");
        return false;
    }

    private bool TryBuildBlueprint(
        Entity<RepairBlueprintComponent> blueprint,
        RepairOrderPrototype order,
        RepairValueCatalog values)
    {
        MapId? temporaryMapId = null;

        try
        {
            if (!TryComp<MapGridComponent>(blueprint.Owner, out var repairGrid))
            {
                _sawmill.Error($"Cannot build repair blueprint for {order.ID}: damaged grid {blueprint.Owner} no longer exists.");
                return false;
            }

            var temporaryMap = _map.CreateMap(out var mapId);
            temporaryMapId = mapId;
            _temporaryTargetMaps[blueprint.Owner] = mapId;
            _map.SetPaused(temporaryMap, true);

            if (!_loader.TryLoadGrid(mapId, order.TargetGridPath, out var loadedTarget))
            {
                _sawmill.Error($"Cannot build repair blueprint for {order.ID}: target grid {order.TargetGridPath} failed to load or does not contain exactly one grid.");
                return false;
            }

            var target = loadedTarget.Value;
            var scoreLookup = BuildScoreLookup(order, blueprint.Owner, values);
            _scoreLookups[blueprint.Owner] = scoreLookup;
            blueprint.Comp.EntityIdentityRules.Clear();
            blueprint.Comp.EntityIdentityRules.AddRange(scoreLookup.EntityIdentityRules);
            BuildExpectedTarget(blueprint, target, scoreLookup);
            return true;
        }
        catch (Exception exception)
        {
            blueprint.Comp.TasksByCell.Clear();
            blueprint.Comp.ExpectedCells.Clear();
            blueprint.Comp.UnexpectedBaselineCells.Clear();
            blueprint.Comp.EntityIdentityRules.Clear();
            blueprint.Comp.TotalTasks = 0;
            blueprint.Comp.CompletedTasks = 0;
            blueprint.Comp.MaxPoints = 0;
            blueprint.Comp.CurrentPoints = 0;
            blueprint.Comp.BaselineInitialized = false;
            blueprint.Comp.FullyMatchesTarget = false;
            _scoreLookups.Remove(blueprint.Owner);
            _sawmill.Error($"Cannot build repair blueprint for {order.ID}: {exception}");
            return false;
        }
        finally
        {
            DeleteTemporaryTargetMap(blueprint.Owner, temporaryMapId);
        }
    }

    private void DeleteTemporaryTargetMap(EntityUid repairGrid, MapId? fallbackMap = null)
    {
        var tracked = _temporaryTargetMaps.TryGetValue(repairGrid, out var trackedMap);
        var targetMap = tracked ? trackedMap : fallbackMap;
        if (targetMap is not { } mapId)
            return;

        if (_map.MapExists(mapId))
            _map.DeleteMap(mapId);

        if (tracked)
            _temporaryTargetMaps.Remove(repairGrid);
    }

    private void BuildExpectedTarget(
        Entity<RepairBlueprintComponent> blueprint,
        Entity<MapGridComponent> target,
        RepairScoreLookup scoreLookup)
    {
        blueprint.Comp.ExpectedCells.Clear();
        blueprint.Comp.UnexpectedBaselineCells.Clear();
        blueprint.Comp.TasksByCell.Clear();

        foreach (var targetTile in _map.GetAllTiles(target.Owner, target.Comp))
        {
            if (targetTile.Tile.IsEmpty) continue;
            var expectedCell = GetOrCreateExpectedCell(blueprint.Comp, targetTile.GridIndices);
            foreach (var (layer, tile) in RepairValueCatalog.GetTileLayers(targetTile.Tile.TypeId, _tileDefinitions))
            {
                var canonical = RepairValueCatalog.CanonicalizeTile(tile.TileId, _tileDefinitions);
                expectedCell.Tiles[layer] = new RepairExpectedTileState
                {
                    TileId = tile.TileId,
                    TilePrototype = tile.ID,
                    CanonicalTileId = canonical,
                    CanonicalTilePrototype = ((ContentTileDefinition) _tileDefinitions[canonical]).ID,
                    Points = scoreLookup.FloorTilePoints,
                };
            }
        }

        foreach (var (signature, targetEntity) in SnapshotAnchoredEntities(target, scoreLookup))
        {
            var expectedCell = GetOrCreateExpectedCell(blueprint.Comp, signature.Cell);
            expectedCell.Entities.Add(new RepairExpectedEntityState
            {
                Signature = new RepairAnchoredEntitySignature(
                    signature.Prototype,
                    signature.LocalPosition,
                    signature.LocalRotation,
                    signature.RotationMode,
                    signature.ValuePrototype),
                DisplayLocalRotation = targetEntity.DisplayLocalRotation,
                Count = targetEntity.Count,
                Points = targetEntity.Points,
            });
        }
    }

    private static RepairExpectedCellState GetOrCreateExpectedCell(
        RepairBlueprintComponent blueprint,
        Vector2i cell)
    {
        if (!blueprint.ExpectedCells.TryGetValue(cell, out var expected))
        {
            expected = new RepairExpectedCellState();
            blueprint.ExpectedCells.Add(cell, expected);
        }

        return expected;
    }

    private Dictionary<AnchoredEntitySignature, AnchoredEntitySnapshot> SnapshotAnchoredEntities(
        Entity<MapGridComponent> grid,
        RepairScoreLookup scoreLookup)
    {
        var result = new Dictionary<AnchoredEntitySignature, AnchoredEntitySnapshot>();
        var children = Transform(grid.Owner).ChildEnumerator;

        while (children.MoveNext(out var child))
        {
            if (!TryComp(child, out TransformComponent? xform) ||
                !xform.Anchored ||
                xform.ParentUid != grid.Owner ||
                MetaData(child).EntityPrototype?.ID is not { } prototypeId)
            {
                continue;
            }

            if (scoreLookup.Values.IsExcluded(prototypeId))
                continue;

            var points = ResolveEntityPoints(scoreLookup, prototypeId, xform.LocalPosition);
            var rotationMode = ResolveRotationMode(scoreLookup, prototypeId);
            var canonicalPrototype = CanonicalizeEntityPrototype(scoreLookup.EntityIdentityRules, EffectivePipePrototype(child, prototypeId));
            var displayRotation = xform.LocalRotation.Reduced().FlipPositive();
            var signature = new AnchoredEntitySignature(
                canonicalPrototype,
                xform.LocalPosition,
                CanonicalizeRotation(xform.LocalRotation, rotationMode),
                rotationMode,
                LocalPositionToCell(grid.Comp, xform.LocalPosition),
                prototypeId);

            if (result.TryGetValue(signature, out var entry))
            {
                entry.Count++;
                continue;
            }

            result.Add(signature, new AnchoredEntitySnapshot
            {
                Count = 1,
                Points = points,
                DisplayLocalRotation = displayRotation,
            });
        }

        return result;
    }

    /// <summary>
    /// Authoritatively compares the complete current grid against the immutable target snapshot.
    /// </summary>
    public bool RevalidateAll(EntityUid repairGrid)
    {
        if (!TryComp<RepairBlueprintComponent>(repairGrid, out var blueprint) ||
            !blueprint.Ready ||
            !_scoreLookups.TryGetValue(repairGrid, out var scoreLookup) ||
            !TryComp<MapGridComponent>(repairGrid, out var grid))
        {
            return false;
        }

        var actual = SnapshotActualGrid((repairGrid, grid), scoreLookup);
        var previousWorklist = GetWorklist(repairGrid);
        var cells = new HashSet<Vector2i>(blueprint.ExpectedCells.Keys);
        cells.UnionWith(blueprint.UnexpectedBaselineCells.Keys);
        cells.UnionWith(blueprint.TasksByCell.Keys);
        cells.UnionWith(actual.Cells.Keys);

        var initializeBaseline = !blueprint.BaselineInitialized;
        if (initializeBaseline)
        {
            blueprint.UnexpectedBaselineCells.Clear();
            foreach (var cell in cells)
            {
                blueprint.ExpectedCells.TryGetValue(cell, out var expectedCell);
                actual.Cells.TryGetValue(cell, out var actualCell);
                CaptureBaselineCell(
                    blueprint,
                    cell,
                    expectedCell,
                    actualCell ?? ActualCellState.Empty,
                    scoreLookup);
            }

            blueprint.BaselineInitialized = true;
        }

        blueprint.TasksByCell.Clear();
        foreach (var cell in cells)
        {
            blueprint.ExpectedCells.TryGetValue(cell, out var expectedCell);
            blueprint.UnexpectedBaselineCells.TryGetValue(cell, out var baselineCell);
            actual.Cells.TryGetValue(cell, out var actualCell);
            RebuildCellTasks(
                blueprint,
                cell,
                expectedCell,
                baselineCell,
                actualCell ?? ActualCellState.Empty,
                scoreLookup);
        }

        RecalculateProgress(blueprint, initializeBaseline);
        SyncProgress((repairGrid, blueprint), forceUiRefresh: WorklistChanged(previousWorklist, GetWorklist(repairGrid)));
        return true;
    }

    /// <summary>
    /// Performs the authoritative expected/actual comparison required before completion.
    /// A false return means validation could not be performed; a true return exposes whether the grid fully matches.
    /// </summary>
    public bool TryRevalidateForCompletion(EntityUid repairGrid, out bool fullyMatchesTarget)
    {
        fullyMatchesTarget = false;
        if (!RevalidateAll(repairGrid) ||
            !TryComp<RepairBlueprintComponent>(repairGrid, out var blueprint) ||
            !blueprint.Ready)
        {
            return false;
        }

        fullyMatchesTarget = blueprint.CanComplete;
        return true;
    }

    private bool RevalidateCell(Entity<RepairBlueprintComponent> blueprint, Vector2i cell)
    {
        if (!_scoreLookups.TryGetValue(blueprint.Owner, out var scoreLookup) ||
            !TryComp<MapGridComponent>(blueprint.Owner, out var grid))
        {
            return false;
        }

        blueprint.Comp.ExpectedCells.TryGetValue(cell, out var expectedCell);
        blueprint.Comp.UnexpectedBaselineCells.TryGetValue(cell, out var baselineCell);
        var actualCell = SnapshotActualCell((blueprint.Owner, grid), cell, scoreLookup);
        return RebuildCellTasks(blueprint.Comp, cell, expectedCell, baselineCell, actualCell, scoreLookup);
    }

    private void CaptureBaselineCell(
        RepairBlueprintComponent blueprint,
        Vector2i cell,
        RepairExpectedCellState? expected,
        ActualCellState actual,
        RepairScoreLookup scoreLookup)
    {
        if (expected != null)
        {
            foreach (var (layer, tile) in expected.Tiles)
                tile.InitiallyCorrect = actual.Tiles.ContainsKey(layer);
        }
        foreach (var (layer, tile) in actual.Tiles)
        {
            if (expected?.Tiles.ContainsKey(layer) == true)
                continue;
            GetOrCreateUnexpectedBaselineCell(blueprint, cell).Tiles[layer] = new RepairUnexpectedTileBaseline
            {
                TilePrototype = tile.ID,
                Points = scoreLookup.FloorTilePoints,
            };
        }

        var comparison = CompareEntities(expected, actual);
        if (expected != null)
        {
            foreach (var expectedEntity in expected.Entities)
            {
                expectedEntity.InitiallyCorrectCount = comparison.MatchedCounts.GetValueOrDefault(expectedEntity);
            }
        }

        if (comparison.Unexpected.Count == 0)
            return;

        var unexpectedBaseline = GetOrCreateUnexpectedBaselineCell(blueprint, cell);
        foreach (var unexpected in comparison.Unexpected.Values)
        {
            unexpectedBaseline.Entities.Add(new RepairUnexpectedEntityBaseline
            {
                Signature = unexpected.Signature,
                DisplayLocalRotation = unexpected.DisplayLocalRotation,
                Count = unexpected.Count,
                Points = ResolveEntityPoints(scoreLookup, unexpected.Signature.ValuePrototype ?? unexpected.Signature.Prototype, unexpected.Signature.LocalPosition),
            });
        }
    }

    private static RepairUnexpectedCellBaseline GetOrCreateUnexpectedBaselineCell(
        RepairBlueprintComponent blueprint,
        Vector2i cell)
    {
        if (!blueprint.UnexpectedBaselineCells.TryGetValue(cell, out var baseline))
        {
            baseline = new RepairUnexpectedCellBaseline();
            blueprint.UnexpectedBaselineCells.Add(cell, baseline);
        }

        return baseline;
    }

    /// <returns>Whether task inputs to the aggregate progress calculation changed.</returns>
    private bool RebuildCellTasks(
        RepairBlueprintComponent blueprint,
        Vector2i cell,
        RepairExpectedCellState? expected,
        RepairUnexpectedCellBaseline? baseline,
        ActualCellState actual,
        RepairScoreLookup scoreLookup)
    {
        var tasks = new List<RepairTask>();

        foreach (var layer in new[] { RepairTileLayer.Lattice, RepairTileLayer.Plating, RepairTileLayer.Floor })
        {
            var present = actual.Tiles.TryGetValue(layer, out var actualTile);
            if (expected != null && expected.Tiles.TryGetValue(layer, out var expectedTile))
            {
                tasks.Add(new RepairTask
                {
                    Type = RepairTaskType.Tile,
                    TileLayer = layer,
                    Cell = cell,
                    ExpectedTileId = expectedTile.TileId,
                    ExpectedTilePrototype = expectedTile.TilePrototype,
                    ExpectedCanonicalTileId = expectedTile.CanonicalTileId,
                    ExpectedCanonicalTilePrototype = expectedTile.CanonicalTilePrototype,
                    Points = expectedTile.Points,
                    InitiallyCorrect = expectedTile.InitiallyCorrect,
                    State = present ? RepairTaskState.Correct : RepairTaskState.Missing,
                });
            }
            else if (baseline != null && baseline.Tiles.TryGetValue(layer, out var baselineTile))
            {
                tasks.Add(CreateUnexpectedTileTask(cell, layer, actualTile?.ID ?? baselineTile.TilePrototype,
                    baselineTile.Points, initiallyCorrect: false,
                    present ? RepairTaskState.Wrong : RepairTaskState.Correct));
            }
            else if (present)
            {
                tasks.Add(CreateUnexpectedTileTask(cell, layer, actualTile!.ID, scoreLookup.FloorTilePoints,
                    initiallyCorrect: true, RepairTaskState.Wrong));
            }
        }

        var comparison = CompareEntities(expected, actual);
        if (expected != null)
        {
            foreach (var expectedEntity in expected.Entities)
            {
                var matchedCount = comparison.MatchedCounts.GetValueOrDefault(expectedEntity);
                var hasUnexpectedAtPosition = comparison.UnexpectedPositions.Any(position =>
                    position.EqualsApprox(expectedEntity.Signature.LocalPosition));

                for (var requiredCount = 1; requiredCount <= expectedEntity.Count; requiredCount++)
                {
                    tasks.Add(new RepairTask
                    {
                        Type = RepairTaskType.AnchoredEntity,
                        Cell = cell,
                        ExpectedEntityPrototype = expectedEntity.Signature.Prototype,
                        ExpectedLocalPosition = expectedEntity.Signature.LocalPosition,
                        ExpectedLocalRotation = expectedEntity.Signature.LocalRotation,
                        DisplayLocalRotation = expectedEntity.DisplayLocalRotation,
                        RotationMode = expectedEntity.Signature.RotationMode,
                        RequiredMatchingCount = requiredCount,
                        Points = expectedEntity.Points,
                        InitiallyCorrect = requiredCount <= expectedEntity.InitiallyCorrectCount,
                        State = requiredCount <= matchedCount
                            ? RepairTaskState.Correct
                            : hasUnexpectedAtPosition
                                ? RepairTaskState.Wrong
                                : RepairTaskState.Missing,
                    });
                }
            }
        }

        var remainingUnexpected = comparison.Unexpected.Values
            .GroupBy(entry => entry.Signature with { ValuePrototype = null })
            .ToDictionary(group => group.Key, group => group.Sum(entry => entry.Count));
        var baselineCounts = new Dictionary<RepairAnchoredEntitySignature, int>();
        IEnumerable<RepairUnexpectedEntityBaseline> baselineEntities = baseline is null
            ? Array.Empty<RepairUnexpectedEntityBaseline>()
            : baseline.Entities;
        foreach (var baselineEntity in baselineEntities)
        {
            var identity = baselineEntity.Signature with { ValuePrototype = null };
            var currentCount = remainingUnexpected.GetValueOrDefault(identity);
            remainingUnexpected[identity] = Math.Max(0, currentCount - baselineEntity.Count);
            baselineCounts[identity] = baselineCounts.GetValueOrDefault(identity) + baselineEntity.Count;

            for (var requiredCount = 1; requiredCount <= baselineEntity.Count; requiredCount++)
            {
                tasks.Add(CreateUnexpectedEntityTask(
                    cell,
                    baselineEntity.Signature,
                    baselineEntity.DisplayLocalRotation,
                    baselineEntity.Points,
                    requiredCount,
                    initiallyCorrect: false,
                    currentCount >= requiredCount ? RepairTaskState.Wrong : RepairTaskState.Correct));
            }
        }

        foreach (var unexpected in comparison.Unexpected.Values)
        {
            var identity = unexpected.Signature with { ValuePrototype = null };
            var baselineCount = Math.Min(unexpected.Count, baselineCounts.GetValueOrDefault(identity));
            baselineCounts[identity] = baselineCounts.GetValueOrDefault(identity) - baselineCount;
            if (baselineCount == unexpected.Count)
                continue;
            var points = ResolveEntityPoints(scoreLookup,
                unexpected.Signature.ValuePrototype ?? unexpected.Signature.Prototype,
                unexpected.Signature.LocalPosition);

            for (var requiredCount = baselineCount + 1; requiredCount <= unexpected.Count; requiredCount++)
            {
                tasks.Add(CreateUnexpectedEntityTask(
                    cell,
                    unexpected.Signature,
                    unexpected.DisplayLocalRotation,
                    points,
                    requiredCount,
                    initiallyCorrect: true,
                    RepairTaskState.Wrong));
            }
        }

        foreach (var task in tasks)
        {
            var key = RepairRequirementKey.For(task);
            if (!blueprint.RequirementIds.TryGetValue(key, out var id))
            {
                id = blueprint.NextRequirementId++;
                blueprint.RequirementIds.Add(key, id);
            }
            task.RequirementId = id;
            task.Waived = blueprint.WaivedRequirements.ContainsKey(id);
        }

        foreach (var (key, id) in blueprint.RequirementIds)
        {
            if (key.Cell != cell || !blueprint.WaivedRequirements.TryGetValue(id, out var waived) ||
                tasks.Any(t => t.RequirementId == id)) continue;
            tasks.Add(new RepairTask
            {
                RequirementId = id, Waived = true, Type = key.Type, Cell = key.Cell, TileLayer = key.TileLayer,
                ExpectedEntityPrototype = key.Prototype, ExpectedTilePrototype = waived.Prototype,
                ExpectedLocalPosition = key.Position, ExpectedLocalRotation = key.Rotation,
                DisplayLocalRotation = key.Rotation, RequiredMatchingCount = key.RequiredMatchingCount,
                Points = waived.Points, InitiallyCorrect = true, State = RepairTaskState.Correct,
            });
        }

        // Compare only progress inputs against the existing list; presentation is still rebuilt below.
        // No blueprint copies or full-grid calculations are needed for an unchanged dirty cell.
        blueprint.TasksByCell.TryGetValue(cell, out var previousTasks);
        var progressInputsChanged = (previousTasks?.Count ?? 0) != tasks.Count;
        for (var i = 0; !progressInputsChanged && i < tasks.Count; i++)
        {
            var previous = previousTasks![i];
            progressInputsChanged = previous.State != tasks[i].State ||
                previous.Points != tasks[i].Points ||
                previous.InitiallyCorrect != tasks[i].InitiallyCorrect || previous.Waived != tasks[i].Waived ||
                previous.Type != tasks[i].Type || previous.ExpectedTileId != tasks[i].ExpectedTileId ||
                previous.ExpectedTilePrototype != tasks[i].ExpectedTilePrototype ||
                previous.ExpectedEntityPrototype != tasks[i].ExpectedEntityPrototype;
        }

        if (tasks.Count == 0)
            blueprint.TasksByCell.Remove(cell);
        else
            blueprint.TasksByCell[cell] = tasks;

        return progressInputsChanged;
    }

    private static RepairTask CreateUnexpectedTileTask(
        Vector2i cell,
        RepairTileLayer layer,
        string displayPrototype,
        int points,
        bool initiallyCorrect,
        RepairTaskState state)
    {
        return new RepairTask
        {
            Type = RepairTaskType.Tile,
            Cell = cell,
            TileLayer = layer,
            ExpectedTileId = Tile.Empty.TypeId,
            ExpectedTilePrototype = displayPrototype,
            ExpectedCanonicalTileId = Tile.Empty.TypeId,
            Points = points,
            InitiallyCorrect = initiallyCorrect,
            State = state,
        };
    }

    private static RepairTask CreateUnexpectedEntityTask(
        Vector2i cell,
        RepairAnchoredEntitySignature signature,
        Angle displayRotation,
        int points,
        int requiredCount,
        bool initiallyCorrect,
        RepairTaskState state)
    {
        return new RepairTask
        {
            Type = RepairTaskType.RemoveAnchoredEntity,
            Cell = cell,
            ExpectedEntityPrototype = signature.Prototype,
            ExpectedLocalPosition = signature.LocalPosition,
            ExpectedLocalRotation = signature.LocalRotation,
            DisplayLocalRotation = displayRotation,
            RotationMode = signature.RotationMode,
            RequiredMatchingCount = requiredCount,
            Points = points,
            InitiallyCorrect = initiallyCorrect,
            State = state,
        };
    }

    private CellEntityComparison CompareEntities(
        RepairExpectedCellState? expected,
        ActualCellState actual)
    {
        var result = new CellEntityComparison();
        var matchedActual = new bool[actual.Entities.Count];
        if (expected != null)
        {
            foreach (var expectedEntity in expected.Entities
                         .OrderByDescending(entity => RotationSpecificity(entity.Signature.RotationMode)))
            {
                var matchedCount = 0;
                for (var i = 0; i < actual.Entities.Count && matchedCount < expectedEntity.Count; i++)
                {
                    if (matchedActual[i] || !MatchesExpected(actual.Entities[i], expectedEntity))
                        continue;

                    matchedActual[i] = true;
                    matchedCount++;
                }

                result.MatchedCounts[expectedEntity] = matchedCount;
            }
        }

        for (var i = 0; i < actual.Entities.Count; i++)
        {
            if (matchedActual[i])
                continue;

            var entity = actual.Entities[i];
            result.UnexpectedPositions.Add(entity.Signature.LocalPosition);
            if (result.Unexpected.TryGetValue(entity.Signature, out var group))
            {
                group.Count++;
                continue;
            }

            result.Unexpected.Add(entity.Signature, new ActualEntityGroup
            {
                Signature = entity.Signature,
                DisplayLocalRotation = entity.DisplayLocalRotation,
                Count = 1,
            });
        }

        return result;
    }

    private static bool MatchesExpected(ActualAnchoredEntity actual, RepairExpectedEntityState expected)
    {
        return actual.Anchored == expected.Anchored &&
               actual.Signature.Prototype == expected.Signature.Prototype &&
               actual.Signature.LocalPosition.EqualsApprox(expected.Signature.LocalPosition) &&
               CanonicalizeRotation(actual.RawLocalRotation, expected.Signature.RotationMode)
                   .EqualsApprox(expected.Signature.LocalRotation);
    }

    private static int RotationSpecificity(RepairRotationMode mode)
    {
        return mode switch
        {
            RepairRotationMode.Exact => 2,
            RepairRotationMode.Axis => 1,
            _ => 0,
        };
    }

    private ActualGridSnapshot SnapshotActualGrid(
        Entity<MapGridComponent> grid,
        RepairScoreLookup scoreLookup)
    {
        var result = new ActualGridSnapshot();
        foreach (var tile in _map.GetAllTiles(grid.Owner, grid.Comp))
        {
            var cell = result.GetOrCreateCell(tile.GridIndices);
            SetActualTile(cell, tile.Tile.TypeId);
        }

        var children = Transform(grid.Owner).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!TryCreateActualAnchoredEntity(grid, child, scoreLookup, out var entity, out var cell))
                continue;

            result.GetOrCreateCell(cell).Entities.Add(entity);
        }

        return result;
    }

    private ActualCellState SnapshotActualCell(
        Entity<MapGridComponent> grid,
        Vector2i cell,
        RepairScoreLookup scoreLookup)
    {
        var result = new ActualCellState();
        var tile = _map.GetTileRef(grid.Owner, grid.Comp, cell).Tile;
        if (!tile.IsEmpty)
            SetActualTile(result, tile.TypeId);

        foreach (var child in _map.GetAnchoredEntities(grid.Owner, grid.Comp, cell))
        {
            if (!TryCreateActualAnchoredEntity(grid, child, scoreLookup, out var entity, out var entityCell) ||
                entityCell != cell)
            {
                continue;
            }

            result.Entities.Add(entity);
        }

        return result;
    }

    private bool TryCreateActualAnchoredEntity(
        Entity<MapGridComponent> grid,
        EntityUid child,
        RepairScoreLookup scoreLookup,
        out ActualAnchoredEntity entity,
        out Vector2i cell)
    {
        entity = default!;
        cell = default;
        if (!TryComp(child, out TransformComponent? xform) ||
            !xform.Anchored ||
            xform.ParentUid != grid.Owner ||
            MetaData(child).EntityPrototype?.ID is not { } prototypeId)
        {
            return false;
        }

        if (scoreLookup.Values.IsExcluded(prototypeId))
            return false;

        if (!scoreLookup.Values.TryResolve(prototypeId, out _))
            ResolveEntityPoints(scoreLookup, prototypeId, xform.LocalPosition);

        var rotationMode = ResolveRotationMode(scoreLookup, prototypeId);
        var canonicalPrototype = CanonicalizeEntityPrototype(scoreLookup.EntityIdentityRules, EffectivePipePrototype(child, prototypeId));
        cell = LocalPositionToCell(grid.Comp, xform.LocalPosition);
        entity = new ActualAnchoredEntity
        {
            Anchored = xform.Anchored,
            Signature = new RepairAnchoredEntitySignature(
                canonicalPrototype,
                xform.LocalPosition,
                CanonicalizeRotation(xform.LocalRotation, rotationMode),
                rotationMode,
                prototypeId),
            RawLocalRotation = xform.LocalRotation,
            DisplayLocalRotation = xform.LocalRotation.Reduced().FlipPositive(),
        };
        return true;
    }

    private string EffectivePipePrototype(EntityUid entity, string prototype)
        => TryComp<AtmosPipeLayersComponent>(entity, out var layers) &&
           _pipeLayers.TryGetAlternativePrototype(layers, layers.CurrentPipeLayer, out var alternative)
            ? alternative.Id : prototype;

    private void OnPipeLayerCycled(
        Entity<TransformComponent> entity,
        ref TrySetNextPipeLayerCompletedEvent args)
    {
        if (args.Cancelled)
            return;

        MarkDirtyFromCoordinates(entity.Comp.Coordinates);
    }
    private void OnPipeLayerSet(
        Entity<TransformComponent> entity,
        ref TrySettingPipeLayerCompletedEvent args)
    {
        if (args.Cancelled)
            return;

        MarkDirtyFromCoordinates(entity.Comp.Coordinates);
    }

    private void SetActualTile(ActualCellState cell, int tileId)
    {
        foreach (var (layer, tile) in RepairValueCatalog.GetTileLayers(tileId, _tileDefinitions))
            cell.Tiles[layer] = tile;
    }

    private static void RecalculateProgress(RepairBlueprintComponent blueprint, bool initializeMaxPoints)
    {
        var total = 0;
        var completed = 0;
        var currentPoints = 0;
        var maxPoints = 0;
        var satisfied = 0;
        foreach (var tasks in blueprint.TasksByCell.Values)
        {
            foreach (var task in tasks)
            {
                total++;
                if (task.State == RepairTaskState.Correct)
                    completed++;

                if (task.State == RepairTaskState.Correct || task.Waived) satisfied++;
                if (!task.Waived) currentPoints += GetPointContribution(task, task.State);
                if (!task.InitiallyCorrect)
                    maxPoints += task.Points;
            }
        }

        blueprint.TotalTasks = total;
        blueprint.CompletedTasks = completed;
        blueprint.CurrentPoints = currentPoints;
        blueprint.FullyMatchesTarget = completed == total;
        if (initializeMaxPoints)
        {
            blueprint.MaxPoints = maxPoints;
            blueprint.MaxWaivedPoints = RepairTechnicalExclusion.MaxWaivedPoints(maxPoints);
        }
        blueprint.CanComplete = satisfied == total && blueprint.WaivedRequirements.Values.Sum(r => r.Points) <= blueprint.MaxWaivedPoints;
    }

    private static int GetPointContribution(RepairTask task, RepairTaskState state)
    {
        if (task.InitiallyCorrect)
            return state == RepairTaskState.Correct ? 0 : -task.Points;

        return state == RepairTaskState.Correct ? task.Points : 0;
    }

    public List<RepairOrderWorklistEntry> GetWorklist(EntityUid repairGrid)
    {
        if (!TryComp<RepairBlueprintComponent>(repairGrid, out var blueprint) || !blueprint.Ready)
            return new List<RepairOrderWorklistEntry>();

        var counts = new Dictionary<(RepairTaskType Type, string PrototypeId, bool Remove), int>();
        foreach (var task in blueprint.TasksByCell.Values.SelectMany(tasks => tasks))
        {
            if (task.Waived || task.State == RepairTaskState.Correct)
                continue;

            var remove = task.Type == RepairTaskType.RemoveAnchoredEntity ||
                task.Type == RepairTaskType.Tile && task.ExpectedTileId == Tile.Empty.TypeId;
            var prototypeId = task.Type == RepairTaskType.Tile
                ? task.ExpectedTilePrototype
                : task.ExpectedEntityPrototype;
            if (string.IsNullOrEmpty(prototypeId))
                continue;

            var key = (task.Type, prototypeId, remove);
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }

        return counts.OrderBy(entry => entry.Key.Remove)
            .ThenBy(entry => entry.Key.Type)
            .ThenBy(entry => entry.Key.PrototypeId, StringComparer.Ordinal)
            .Select(entry => new RepairOrderWorklistEntry(
                entry.Key.Type, entry.Key.PrototypeId, entry.Key.Remove, entry.Value))
            .ToList();
    }

    private static bool WorklistChanged(
        IReadOnlyList<RepairOrderWorklistEntry> previous,
        IReadOnlyList<RepairOrderWorklistEntry> current)
    {
        if (previous.Count != current.Count)
            return true;

        for (var i = 0; i < previous.Count; i++)
        {
            if (previous[i].Type != current[i].Type ||
                previous[i].PrototypeId != current[i].PrototypeId ||
                previous[i].Remove != current[i].Remove ||
                previous[i].Count != current[i].Count)
                return true;
        }

        return false;
    }

    private void SyncProgress(Entity<RepairBlueprintComponent> blueprint, bool forceUiRefresh = false)
    {
        if (blueprint.Comp.ReconstructionPending ||
            !TryComp<RepairOrderStationComponent>(blueprint.Comp.Station, out var station) ||
            station.Active is not { } active ||
            active.GridUid != blueprint.Owner ||
            active.ExpirationFrozen)
        {
            return;
        }

        var exclusions = RepairTechnicalExclusionSnapshot.Capture(blueprint.Comp);
        if (active.Exclusions is { } previousExclusions && previousExclusions.Totals == exclusions.Totals &&
            previousExclusions.Requirements.SequenceEqual(exclusions.Requirements) &&
            active.CompletedTasks == blueprint.Comp.CompletedTasks &&
            active.TotalTasks == blueprint.Comp.TotalTasks &&
            active.BlueprintReady == blueprint.Comp.Ready &&
            active.CurrentPoints == blueprint.Comp.CurrentPoints &&
            active.MaxPoints == blueprint.Comp.MaxPoints && !forceUiRefresh)
        {
            return;
        }

        active.Exclusions = exclusions;
        active.CompletedTasks = blueprint.Comp.CompletedTasks;
        active.TotalTasks = blueprint.Comp.TotalTasks;
        active.BlueprintReady = blueprint.Comp.Ready;
        active.CurrentPoints = blueprint.Comp.CurrentPoints;
        active.MaxPoints = blueprint.Comp.MaxPoints;
        _repairOrders.RefreshStationUis(blueprint.Comp.Station);
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        foreach (var change in args.Changes)
        {
            MarkDirty(args.Entity.Owner, change.GridIndices);
        }
    }

    private void OnAnchorStateChanged(ref AnchorStateChangedEvent args)
    {
        if (args.Transform.GridUid is not { } gridUid ||
            !TryComp<MapGridComponent>(gridUid, out var grid))
        {
            return;
        }

        MarkDirty(gridUid, LocalPositionToCell(grid, args.Transform.LocalPosition));
    }

    private void OnMove(ref MoveEvent args)
    {
        if (!args.Component.Anchored)
            return;

        MarkDirtyFromCoordinates(args.OldPosition);
        MarkDirtyFromCoordinates(args.NewPosition);
    }

    private void OnTransformTerminating(Entity<TransformComponent> entity, ref EntityTerminatingEvent args)
    {
        if (!entity.Comp.Anchored ||
            entity.Comp.GridUid is not { } gridUid ||
            !TryComp<MapGridComponent>(gridUid, out var grid))
        {
            return;
        }

        MarkDirty(gridUid, LocalPositionToCell(grid, entity.Comp.LocalPosition));
    }

    private void OnConstructionChanged(Entity<TransformComponent> entity, ref AfterConstructionChangeEntityEvent args)
    {
        if (entity.Comp.Anchored)
            MarkDirtyFromCoordinates(entity.Comp.Coordinates);
    }

    private void MarkDirtyFromCoordinates(EntityCoordinates coordinates)
    {
        if (!TryComp<MapGridComponent>(coordinates.EntityId, out var grid))
            return;

        MarkDirty(coordinates.EntityId, LocalPositionToCell(grid, coordinates.Position));
    }

    private void MarkDirty(EntityUid gridUid, Vector2i cell)
    {
        if (!TryComp<RepairBlueprintComponent>(gridUid, out var blueprint) ||
            !blueprint.Ready)
        {
            return;
        }

        if (!_dirtyCells.TryGetValue(gridUid, out var cells))
        {
            cells = new HashSet<Vector2i>();
            _dirtyCells.Add(gridUid, cells);
        }

        cells.Add(cell);
    }

    private void OnBlueprintShutdown(
        Entity<RepairBlueprintComponent> blueprint,
        ref ComponentShutdown args)
    {
        _dirtyCells.Remove(blueprint.Owner);
        _scoreLookups.Remove(blueprint.Owner);

        var reason = MetaData(blueprint.Owner).EntityLifeStage >= EntityLifeStage.Terminating
            ? RepairOrderAbortReason.RepairGridDeleted
            : RepairOrderAbortReason.ValidationRuntimeLost;

        _blueprintsShuttingDown.Add(blueprint.Owner);
        try
        {
            _repairOrders.AbortActiveOrder(
                blueprint.Comp.Station,
                blueprint.Owner,
                reason);
        }
        finally
        {
            _blueprintsShuttingDown.Remove(blueprint.Owner);
        }
    }

    private void OnGridSplit(
        Entity<RepairBlueprintComponent> blueprint,
        ref GridSplitEvent args)
    {
        if (!_repairOrders.AbortActiveOrder(
                blueprint.Comp.Station,
                blueprint.Owner,
                RepairOrderAbortReason.RepairGridSplit,
                args.NewGrids))
        {
            _repairOrders.TrackPendingCleanupSplit(
                blueprint.Comp.Station,
                blueprint.Owner,
                args.NewGrids);
        }
    }

    private static Vector2i LocalPositionToCell(MapGridComponent grid, Vector2 position)
    {
        return new Vector2i(
            (int) Math.Floor(position.X / grid.TileSize),
            (int) Math.Floor(position.Y / grid.TileSize));
    }

    private static Angle CanonicalizeRotation(Angle rotation, RepairRotationMode mode)
    {
        if (mode == RepairRotationMode.None)
            return Angle.Zero;

        var normalized = rotation.Reduced().FlipPositive();
        if (mode == RepairRotationMode.Axis)
            return new Angle(normalized.Theta % Math.PI);

        return normalized;
    }

    public RepairValueCatalog GetValueCatalog()
    {
        if (_valueCatalog != null)
            return _valueCatalog;
        var values = RepairValueCatalog.Build(_prototype, allowPartial: true);
        _valueCatalog = values;
        if (values.Errors.Count != 0)
            _sawmill.Warning("Repair value catalog contains invalid entries; valid entries remain active and affected entities are protected:\n" +
                             string.Join("\n", values.Errors));
        var coverage = values.Scan(_prototype.EnumeratePrototypes<EntityPrototype>());
        if (coverage.Unclassified.Length != 0)
            _sawmill.Warning("Repair value catalog contains unclassified prototypes; autoExcludeUnclassified protects them when enabled:\n" + coverage);
        return values;
    }

    public int GetFloorTilePoints(RepairOrderPrototype order)
    {
        if (_prototype.TryIndex(order.ScoreProfile, out var profile) && profile.FloorTilePoints > 0)
            return profile.FloorTilePoints;
        _sawmill.Warning($"{order.ID}: missing or invalid repair score profile {order.ScoreProfile}; using 1 point per tile layer.");
        return 1;
    }

    private RepairScoreLookup BuildScoreLookup(RepairOrderPrototype order, EntityUid grid, RepairValueCatalog values)
    {
        var lookup = new RepairScoreLookup(order.ID, grid, values)
        {
            FloorTilePoints = GetFloorTilePoints(order),
        };
        if (!_prototype.TryIndex(order.ScoreProfile, out var profile))
            return lookup;

        foreach (var rule in profile.IdentityRules)
        {
            if (!_prototype.HasIndex<EntityPrototype>(rule.Canonical))
            {
                _sawmill.Warning(
                    $"Repair score profile {profile.ID} contains an identity rule with missing canonical entity prototype {rule.Canonical}; the rule is ignored.");
                continue;
            }

            if (!ValidateSelector(profile.ID, rule.Selector, "identity"))
                continue;

            lookup.EntityIdentityRules.Add(rule);
        }

        foreach (var rule in profile.RotationRules)
        {
            if (!ValidateSelector(profile.ID, rule.Selector, "rotation"))
                continue;

            lookup.RotationRules.Add(rule);
        }

        return lookup;
    }

    private int ResolveEntityPoints(RepairScoreLookup lookup, string entityPrototype, Vector2 position)
    {
        if (lookup.Values.TryResolve(entityPrototype, out var points))
            return points;

        if (lookup.MissingValues.Add(entityPrototype))
        {
            _sawmill.Debug($"Repair order {lookup.Order}, grid {lookup.Grid}, entity prototype {entityPrototype}, " +
                           $"position {position}: no RepairValue classification; using 0 points.");
        }
        return 0;
    }

    /// <summary>
    /// Resolves missing construction through the same immutable target and value catalog as scoring.
    /// Prefer the constructible identity (empty/standard variants), preserving the source task's price.
    /// </summary>
    public bool TryGetReconstructionPrototype(EntityUid grid, RepairTask task, out string prototype)
    {
        prototype = string.Empty;
        if (task.Type != RepairTaskType.AnchoredEntity || task.ExpectedEntityPrototype == null ||
            !TryComp<RepairBlueprintComponent>(grid, out var blueprint) ||
            !_scoreLookups.TryGetValue(grid, out var lookup) ||
            !blueprint.ExpectedCells.TryGetValue(task.Cell, out var cell))
            return false;

        var expected = cell.Entities.FirstOrDefault(entity => entity.Signature.Prototype == task.ExpectedEntityPrototype &&
            entity.Signature.LocalPosition.EqualsApprox(task.ExpectedLocalPosition) &&
            entity.Signature.LocalRotation.EqualsApprox(task.ExpectedLocalRotation) &&
            entity.Signature.RotationMode == task.RotationMode && entity.Points == task.Points &&
            entity.Count >= task.RequiredMatchingCount);
        if (expected == null || !lookup.Values.TryResolve(expected.Signature.ValuePrototype ?? expected.Signature.Prototype, out var points) ||
            points <= 0 || points != task.Points)
            return false;

        var candidate = task.ExpectedEntityPrototype;
        if (!_prototype.TryIndex<EntityPrototype>(candidate, out var definition) || definition.Abstract)
            candidate = expected.Signature.ValuePrototype ?? expected.Signature.Prototype;
        if (!_prototype.TryIndex<EntityPrototype>(candidate, out definition) || definition.Abstract)
            return false;

        prototype = candidate;
        return true;
    }

    private string CanonicalizeEntityPrototype(
        IReadOnlyList<RepairEntityIdentityRule> identityRules,
        string entityPrototype)
    {
        if (identityRules.Count == 0 ||
            !_prototype.TryIndex<EntityPrototype>(entityPrototype, out var prototype))
        {
            return entityPrototype;
        }

        foreach (var rule in identityRules)
        {
            if (MatchesSelector(prototype, rule.Selector))
                return rule.Canonical.Id;
        }

        return entityPrototype;
    }

    private RepairRotationMode ResolveRotationMode(RepairScoreLookup lookup, string entityPrototype)
    {
        if (!_prototype.TryIndex<EntityPrototype>(entityPrototype, out var prototype))
            return RepairRotationMode.None;

        foreach (var rule in lookup.RotationRules)
        {
            if (MatchesSelector(prototype, rule.Selector))
                return rule.Mode;
        }

        return RepairRotationMode.None;
    }

    private bool MatchesSelector(EntityPrototype prototype, RepairEntitySelector selector)
    {
        if (selector.Entities.Count > 0 &&
            !selector.Entities.Any(entity => entity.Id == prototype.ID))
        {
            return false;
        }

        if (selector.Parents.Count > 0 &&
            !selector.Parents.Any(parent => selector.IncludeAbstractParents
                ? IsPrototypeOrDescendantIncludingAbstract(prototype.ID, parent.Id)
                : IsPrototypeOrDescendant(prototype.ID, parent.Id)))
        {
            return false;
        }

        foreach (var component in selector.AllComponents)
        {
            if (!prototype.Components.ContainsKey(component))
                return false;
        }

        if (selector.AllTags.Count == 0)
            return true;

        return prototype.TryGetComponent(out TagComponent? tags, EntityManager.ComponentFactory) &&
               _tag.HasAllTags(tags, selector.AllTags);
    }

    private bool IsPrototypeOrDescendant(string prototypeId, string parentId)
    {
        if (prototypeId == parentId)
            return true;

        var visited = new HashSet<string>();
        var pending = new Stack<string>();
        pending.Push(prototypeId);

        while (pending.TryPop(out var current))
        {
            if (!visited.Add(current) ||
                !_prototype.TryIndex<EntityPrototype>(current, out var prototype) ||
                prototype.Parents is not { } parents)
            {
                continue;
            }

            foreach (var parent in parents)
            {
                if (parent == parentId)
                    return true;

                pending.Push(parent);
            }
        }

        return false;
    }

    private bool IsPrototypeOrDescendantIncludingAbstract(string prototypeId, string parentId)
    {
        return _prototype.EnumerateAllParents<EntityPrototype>(prototypeId, includeSelf: true)
            .Any(parent => parent.id == parentId);
    }

    private bool ValidateSelector(string profile, RepairEntitySelector selector, string ruleType)
    {
        if (selector.Entities.Count == 0 &&
            selector.Parents.Count == 0 &&
            selector.AllTags.Count == 0 &&
            selector.AllComponents.Count == 0)
        {
            _sawmill.Warning(
                $"Repair score profile {profile} contains an empty {ruleType} selector; the rule is ignored.");
            return false;
        }

        foreach (var entity in selector.Entities)
        {
            if (_prototype.HasIndex<EntityPrototype>(entity))
                continue;

            _sawmill.Warning(
                $"Repair score profile {profile} contains a {ruleType} selector with missing entity prototype {entity}; the rule is ignored.");
            return false;
        }

        foreach (var parent in selector.Parents)
        {
            if (_prototype.HasIndex<EntityPrototype>(parent) ||
                selector.IncludeAbstractParents &&
                _prototype.EnumerateAllParents<EntityPrototype>(parent.Id, includeSelf: true).Any())
                continue;

            _sawmill.Warning(
                $"Repair score profile {profile} contains a {ruleType} selector with missing entity prototype {parent}; the rule is ignored.");
            return false;
        }

        foreach (var tag in selector.AllTags)
        {
            if (_prototype.HasIndex<TagPrototype>(tag))
                continue;

            _sawmill.Warning(
                $"Repair score profile {profile} contains a {ruleType} selector with missing tag {tag}; the rule is ignored.");
            return false;
        }

        foreach (var component in selector.AllComponents)
        {
            if (EntityManager.ComponentFactory.TryGetRegistration(component, out _))
                continue;

            _sawmill.Warning(
                $"Repair score profile {profile} contains a {ruleType} selector with unknown component {component}; the rule is ignored.");
            return false;
        }

        return true;
    }

    private sealed class RepairScoreLookup(string order, EntityUid grid, RepairValueCatalog values)
    {
        public readonly string Order = order;
        public readonly EntityUid Grid = grid;
        public readonly RepairValueCatalog Values = values;
        public int FloorTilePoints;
        public readonly List<RepairEntityIdentityRule> EntityIdentityRules = new();
        public readonly List<RepairRotationRule> RotationRules = new();
        public readonly HashSet<string> MissingValues = new();
    }

    private readonly record struct AnchoredEntitySignature(
        string Prototype,
        Vector2 LocalPosition,
        Angle LocalRotation,
        RepairRotationMode RotationMode,
        Vector2i Cell,
        string ValuePrototype);

    private sealed class AnchoredEntitySnapshot
    {
        public int Points;
        public int Count;
        public Angle DisplayLocalRotation;
    }

    private sealed class ActualGridSnapshot
    {
        public readonly Dictionary<Vector2i, ActualCellState> Cells = new();

        public ActualCellState GetOrCreateCell(Vector2i cell)
        {
            if (!Cells.TryGetValue(cell, out var state))
            {
                state = new ActualCellState();
                Cells.Add(cell, state);
            }

            return state;
        }
    }

    private sealed class ActualCellState
    {
        public static readonly ActualCellState Empty = new();

        public readonly Dictionary<RepairTileLayer, ContentTileDefinition> Tiles = new();
        public readonly List<ActualAnchoredEntity> Entities = new();
    }

    private sealed class ActualAnchoredEntity
    {
        public bool Anchored;
        public RepairAnchoredEntitySignature Signature;
        public Angle RawLocalRotation;
        public Angle DisplayLocalRotation;
    }

    private sealed class ActualEntityGroup
    {
        public RepairAnchoredEntitySignature Signature;
        public Angle DisplayLocalRotation;
        public int Count;
    }

    private sealed class CellEntityComparison
    {
        public readonly Dictionary<RepairExpectedEntityState, int> MatchedCounts = new();
        public readonly Dictionary<RepairAnchoredEntitySignature, ActualEntityGroup> Unexpected = new();
        public readonly HashSet<Vector2> UnexpectedPositions = new();
    }
}
