// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;
using static Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry.FleetHullComponent;

namespace Content.Server.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;

internal sealed class FleetMetal
{
    private readonly int[] _queue = new int[Cells];
    private readonly bool[] _connected = new bool[Cells];

    // One dose per cell per sample. A fast sweep leaves a shallow seam.
    public bool Trace(FleetHullComponent hull, Vector2i from, Vector2i to, out bool changed)
    {
        if (hull.Cuts.Length == 0)
            hull.Cuts = new byte[Cells / 4];

        var length = Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y));
        if (length > 8)
        {
            from = to;
            length = 0;
        }

        changed = false;
        var through = false;
        Array.Clear(_connected);
        for (var k = 0; k <= length; k++)
        {
            var cx = from.X + (to.X - from.X) * k / Math.Max(1, length);
            var cy = from.Y + (to.Y - from.Y) * k / Math.Max(1, length);
            for (var y = Math.Max(0, cy - 1); y <= Math.Min(Side - 1, cy + 1); y++)
            for (var x = Math.Max(0, cx - 1); x <= Math.Min(Side - 1, cx + 1); x++)
            {
                var cell = y * Side + x;
                if (_connected[cell] || hull.Depth(cell) == Through)
                    continue;

                _connected[cell] = true;
                hull.Cuts[cell / 4] += (byte) (1 << (cell % 4 * 2));
                through |= hull.Depth(cell) == Through;
                changed = true;
            }
        }

        return through;
    }

    // Only metal attached to the perimeter still blocks the opening.
    // Require a contiguous aperture so a long line or scattered pinholes won't open the tile.
    public bool HasOpening(FleetHullComponent hull)
    {
        Array.Clear(_connected);
        var tail = 0;
        void Visit(int cell)
        {
            if (_connected[cell] || hull.Depth(cell) == Through)
                return;
            _connected[cell] = true;
            _queue[tail++] = cell;
        }

        for (var i = 0; i < Side; i++)
        {
            Visit(i);
            Visit(Cells - Side + i);
            Visit(i * Side);
            Visit(i * Side + Side - 1);
        }

        for (var head = 0; head < tail; head++)
        {
            var n = _queue[head];
            if (n % Side != 0) Visit(n - 1);
            if (n % Side != Side - 1) Visit(n + 1);
            if (n >= Side) Visit(n - Side);
            if (n < Cells - Side) Visit(n + Side);
        }

        const int clearance = 12;
        Span<int> widths = stackalloc int[Side];
        widths.Clear();
        for (var y = 0; y < Side; y++)
        {
            var run = 0;
            for (var x = 0; x < Side; x++)
            {
                widths[x] = _connected[y * Side + x] ? 0 : widths[x] + 1;
                run = widths[x] >= clearance ? run + 1 : 0;
                if (run >= clearance)
                    return true;
            }
        }

        return false;
    }
}
