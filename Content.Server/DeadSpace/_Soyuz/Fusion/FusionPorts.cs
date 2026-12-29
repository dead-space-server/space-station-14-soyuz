// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.Nodes;
using Content.Shared.Atmos;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using Content.Shared.NodeContainer;
using Robust.Shared.Map.Components;

namespace Content.Server.DeadSpace._Soyuz.Fusion;

// Offsets point to connection tiles just outside the machine, in its local orientation.
// Preserve the original central connections for existing installations.
internal static class FusionPorts
{
    public static Vector2i Tile(TransformComponent xform, MapGridComponent grid, SharedMapSystem map, Vector2i offset)
    {
        var local = xform.Coordinates.Offset(xform.LocalRotation.RotateVec(new Vector2(offset.X, offset.Y)));
        return map.TileIndicesFor(xform.GridUid!.Value, grid, local);
    }
}

public sealed partial class FusionPipeNode : PipeNode, IOffsetPort
{
    // Facing of the external machine port. OriginalPipeDirection is for legacy piping.
    [DataField(required: true)] public Vector2i PortOffset { get; set; }
    [DataField(required: true)] public Direction PortDirection { get; set; }

    public override IEnumerable<Node> GetReachableNodes(TransformComponent xform,
        EntityQuery<NodeContainerComponent> nodeQuery, EntityQuery<TransformComponent> xformQuery,
        MapGridComponent? grid, IEntityManager entMan)
    {
        foreach (var node in base.GetReachableNodes(xform, nodeQuery, xformQuery, grid, entMan))
            yield return node;

        if (!xform.Anchored || grid == null || xform.GridUid is not { } uid)
            yield break;

        var map = entMan.System<SharedMapSystem>();
        var tile = FusionPorts.Tile(xform, grid, map, PortOffset);
        var inward = PortDirection.ToPipeDirection().GetOpposite().RotatePipeDirection(xform.LocalRotation);
        foreach (var node in NodeHelpers.GetNodesInTile(nodeQuery, map, uid, grid, tile))
        {
            if (node is PipeNode pipe && pipe.CurrentPipeLayer == CurrentPipeLayer &&
                pipe.CurrentPipeDirection.HasDirection(inward))
                yield return pipe;
        }
    }
}

public sealed partial class FusionCableNode : CableDeviceNode, IRotatableNode, IOffsetPort
{
    [DataField(required: true)] public Vector2i PortOffset { get; set; }
    [DataField(required: true)] public Direction PortDirection { get; set; }
    bool IRotatableNode.RotateNode(in MoveEvent ev) => true;

    public override IEnumerable<Node> GetReachableNodes(TransformComponent xform,
        EntityQuery<NodeContainerComponent> nodeQuery, EntityQuery<TransformComponent> xformQuery,
        MapGridComponent? grid, IEntityManager entMan)
    {
        foreach (var node in base.GetReachableNodes(xform, nodeQuery, xformQuery, grid, entMan))
            yield return node;

        if (!xform.Anchored || grid == null || xform.GridUid is not { } uid)
            yield break;

        var map = entMan.System<SharedMapSystem>();
        var tile = FusionPorts.Tile(xform, grid, map, PortOffset);
        foreach (var node in NodeHelpers.GetNodesInTile(nodeQuery, map, uid, grid, tile))
        {
            if (node is CableNode)
                yield return node;
        }
    }
}

public sealed partial class FusionSystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private NodeGroupSystem _groups = default!;

    // A pipe or cable placed later cannot discover an offset port on its own.
    // Only reflood when the node graph is missing a reachable connection.
    private void CheckPorts(EntityUid uid)
    {
        var xform = Transform(uid);
        if (!TryComp<NodeContainerComponent>(uid, out var container))
            return;

        TryComp<MapGridComponent>(xform.GridUid, out var grid);
        var nodes = GetEntityQuery<NodeContainerComponent>();
        var transforms = GetEntityQuery<TransformComponent>();
        foreach (var (name, node) in container.Nodes)
        {
            if (node is not IOffsetPort port)
                continue;

            var visual = name switch
            {
                "power" => FusionVisuals.Power,
                "deuterium" => FusionVisuals.Deuterium,
                "tritium" => FusionVisuals.Tritium,
                "helium" => FusionVisuals.Helium,
                "inlet" => FusionVisuals.Inlet,
                "outlet" => FusionVisuals.Outlet,
                _ => throw new ArgumentOutOfRangeException(nameof(name)),
            };

            var connected = false;
            if (xform.Anchored && grid != null && node.Connectable(EntityManager, xform))
            {
                var tile = FusionPorts.Tile(xform, grid, _map, port.PortOffset);
                foreach (var other in node.GetReachableNodes(xform, nodes, transforms, grid, EntityManager))
                {
                    if (other.NodeGroupID != node.NodeGroupID || !other.Connectable(EntityManager))
                        continue;

                    if (!node.ReachableNodes.Contains(other))
                    {
                        _groups.QueueReflood(node);
                        continue;
                    }

                    // A legacy connection under the machine must not light up an empty edge socket.
                    if (_map.TileIndicesFor(xform.GridUid!.Value, grid, Transform(other.Owner).Coordinates) == tile)
                        connected = true;
                }
            }

            _appearance.SetData(uid, visual, connected);
        }
    }
}
