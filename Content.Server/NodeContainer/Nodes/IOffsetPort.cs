// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Server.NodeContainer.Nodes;

/// <summary>A machine port whose neighbour touches the edge of a multi-tile footprint.</summary>
public interface IOffsetPort
{
    Vector2i PortOffset { get; }
    Direction PortDirection { get; }

    // Centre connections on older grids still use the ordinary node position.
    Vector2i ContactTile(Vector2i origin, Vector2i neighbour, Angle rotation)
    {
        var offset = (Vector2i) rotation.RotateVec(PortOffset).Rounded();
        if (origin + offset != neighbour)
            return origin;

        return neighbour - (Vector2i) rotation.RotateVec(PortDirection.ToVec()).Rounded();
    }
}
