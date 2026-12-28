// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.Nodes;
using Content.Shared.Atmos;
using Content.Shared.NodeContainer;
using Robust.Shared.Map.Components;

namespace Content.Server.DeadSpace._Soyuz.Fusion;

// The machine occupies 5x5 tiles. Its external connections sit one tile beyond its corners.
// Preserve the original central connections for existing installations.
internal static class FusionPorts
{
    public static Vector2i Tile(TransformComponent xform, MapGridComponent grid, SharedMapSystem map, Vector2i offset)
    {
        var local = xform.Coordinates.Offset(xform.LocalRotation.RotateVec(new Vector2(offset.X, offset.Y)));
        return map.TileIndicesFor(xform.GridUid!.Value, grid, local);
    }
}

public sealed partial class FusionPipeNode : PipeNode
{
    [DataField(required: true)] public Vector2i PortOffset;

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
        var inward = (PortOffset.X < 0 ? PipeDirection.East : PipeDirection.West).RotatePipeDirection(xform.LocalRotation);
        foreach (var node in NodeHelpers.GetNodesInTile(nodeQuery, map, uid, grid, tile))
        {
            if (node is PipeNode pipe && pipe.CurrentPipeLayer == CurrentPipeLayer &&
                pipe.CurrentPipeDirection.HasDirection(inward))
                yield return pipe;
        }
    }
}

public sealed partial class FusionCableNode : CableDeviceNode, IRotatableNode
{
    [DataField(required: true)] public Vector2i PortOffset;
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
    [Dependency] private NodeGroupSystem _groups = default!;

    // A pipe or cable placed later cannot discover a machine three tiles away on its own.
    // Only reflood when the node graph is missing a reachable connection.
    private void CheckPorts(EntityUid uid)
    {
        var xform = Transform(uid);
        if (!xform.Anchored || !TryComp<MapGridComponent>(xform.GridUid, out var grid) ||
            !TryComp<NodeContainerComponent>(uid, out var container))
            return;

        var nodes = GetEntityQuery<NodeContainerComponent>();
        var transforms = GetEntityQuery<TransformComponent>();
        foreach (var node in container.Nodes.Values)
        {
            if (node is not (FusionPipeNode or FusionCableNode) || !node.Connectable(EntityManager, xform))
                continue;

            foreach (var other in node.GetReachableNodes(xform, nodes, transforms, grid, EntityManager))
            {
                if (other.NodeGroupID != node.NodeGroupID || node.ReachableNodes.Contains(other) ||
                    !other.Connectable(EntityManager))
                    continue;

                _groups.QueueReflood(node);
                break;
            }
        }
    }
}
