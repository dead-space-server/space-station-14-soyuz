// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using System.Numerics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;

/// <summary>Orthographic voxel projection shared by the workbench and the world sprite.</summary>
internal sealed class WinterRelief
{
    // Snow, ice, slate, pine, berries, ochre, brass and wood.
    public static readonly string[] Palette =
    [
        "#F3F3F3", "#D4DDE2", "#98B7CB", "#59859C",
        "#425775", "#35373E", "#63736A", "#365D52",
        "#893F42", "#BE6055", "#D28C58", "#DEB63D",
        "#EFE1B4", "#A37858", "#724D3C", "#967A91",
    ];

    public const float Unit = 7.2f;
    public int ModelWidth => side * 13 + 12;
    public int Width { get; }
    public float Rotation;
    public float Elevation = 27;
    private readonly int side;
    private readonly int _plane;
    private readonly int[] _hits;
    private readonly float[] _depth;
    private readonly float[] _blur;
    private Vector2 _center;
    private float _scale = 1;

    public WinterRelief(int side, int resolution = 0)
    {
        this.side = side;
        _plane = side * side;
        Width = resolution == 0 ? ModelWidth : resolution;
        _hits = new int[Width * Width];
        _depth = new float[_hits.Length];
        _blur = new float[_hits.Length];
        _center = new Vector2(Width * 0.5f);
    }

    // Only the visible area is rasterised, even at maximum zoom.
    public void SetView(Vector2 center, float modelWidth)
    {
        _center = center;
        _scale = modelWidth / ModelWidth;
    }

    private Vector3 _right;
    private Vector3 _down;
    private Vector3 _eye;

    public void Snapshot(int[] surface) => _hits.CopyTo(surface, 0);

    public int Pick(int px, int py, bool add, int[]? surface)
    {
        if (px < 0 || py < 0 || px >= Width || py >= Width)
            return -1;
        var hit = (surface ?? _hits)[py * Width + px];
        return (add ? hit >> 16 : hit & 65535) - 1;
    }

    private Vector3 Position(int i)
        => new Vector3(i % side, i / side % side, i / _plane) - new Vector3((side - 1) * 0.5f);

    public Vector2 Project(int cell, Vector3 offset) => Project(Position(cell) + offset);

    private Vector2 Project(Vector3 p) => _center +
        Unit * _scale * new Vector2(Vector3.Dot(p, _right), Vector3.Dot(p, _down));

    public Image<Rgba32> Render(uint[] data, int levels, bool editor)
    {
        var yaw = (45 - Rotation) * MathF.PI / 180;
        var pitch = Elevation * MathF.PI / 180;
        _right = new Vector3(MathF.Cos(yaw), -MathF.Sin(yaw), 0);
        _eye = new Vector3(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Cos(yaw) * MathF.Cos(pitch), MathF.Sin(pitch));
        _down = Vector3.Cross(_eye, _right);

        var image = new Image<Rgba32>(Width, Width);
        Array.Clear(_hits);
        Array.Fill(_depth, float.NegativeInfinity);
        if (editor)
            Floor(image);
        else
            Shadow(image, data);

        // Project overlapping snowballs into a single depth field. Buried snow is invisible.
        for (var i = 0; i < levels * _plane; i++)
        {
            if (data[i] == 0)
                continue;
            var x = i % side;
            var y = i / side % side;
            if (x > 0 && x + 1 < side && y > 0 && y + 1 < side &&
                i >= _plane && i + _plane < levels * _plane &&
                data[i - 1] != 0 && data[i + 1] != 0 && data[i - side] != 0 && data[i + side] != 0 &&
                data[i - _plane] != 0 && data[i + _plane] != 0)
                continue;
            Deposit(i);
        }

        // Smooth within the visible surface without smearing a foreground detail onto the back.
        Blur(_depth, _blur, 1);
        Blur(_blur, _depth, Width);
        Shade(image, data, levels, editor);
        return image;
    }

    private void Floor(Image<Rgba32> image)
    {
        var floor = -side * 0.5f;
        for (var y = 0; y < Width; y++)
        for (var x = 0; x < Width; x++)
        {
            var point = (_right * (x - _center.X) + _down * (y - _center.Y)) / (Unit * _scale);
            point += _eye * ((floor - point.Z) / _eye.Z);
            var u = point.X - floor;
            var v = point.Y - floor;
            if (u < 0 || v < 0 || u >= side || v >= side)
                continue;
            _hits[y * Width + x] = ((int) u + (int) v * side + 1) << 16;
            var edge = Math.Min(Math.Min(u, v), side - Math.Max(u, v));
            image[x, y] = edge < 0.14f ? new Rgba32(100, 133, 149) : new Rgba32(53, 72, 86);
        }
    }

    private void Shadow(Image<Rgba32> image, uint[] data)
    {
        for (var i = 0; i < _plane; i++)
        {
            if (data[i] == 0)
                continue;
            var center = Project(Position(i) - Vector3.UnitZ * 0.5f);
            for (var y = -5; y <= 5; y++)
            for (var x = -9; x <= 9; x++)
            {
                var alpha = 88 - x * x - 3 * y * y;
                var px = (int) center.X + x + 1;
                var py = (int) center.Y + y + 1;
                if (alpha <= 0 || px < 0 || py < 0 || px >= Width || py >= Width)
                    continue;
                var index = py * Width + px;
                if (_hits[index] >= alpha)
                    continue;
                _hits[index] = alpha;
                image[px, py] = new Rgba32(14, 25, 38, (byte) alpha);
            }
        }
        Array.Clear(_hits);
    }

    private void Deposit(int cell)
    {
        var p = Position(cell);
        var center = Project(p);
        var front = Vector3.Dot(p, _eye) * Unit;
        var radius = Unit * 0.83f * _scale;
        if (center.X + radius < 0 || center.X - radius >= Width ||
            center.Y + radius < 0 || center.Y - radius >= Width)
            return;
        var left = Math.Max(0, (int) (center.X - radius));
        var top = Math.Max(0, (int) (center.Y - radius));
        for (var y = top; y <= center.Y + radius && y < Width; y++)
        for (var x = left; x <= center.X + radius && x < Width; x++)
        {
            var dx = x - center.X;
            var dy = y - center.Y;
            var r = radius * radius - dx * dx - dy * dy;
            if (r <= 0)
                continue;
            var index = x + y * Width;
            var z = front + MathF.Sqrt(r) / _scale;
            if (z <= _depth[index])
                continue;
            _depth[index] = z;
            _hits[index] = cell + 1;
        }
    }

    private void Blur(float[] source, float[] dest, int stride)
    {
        var step = Math.Max(1, (int) MathF.Round(_scale));
        for (var i = 0; i < source.Length; i++)
        {
            var depth = source[i];
            if (float.IsNegativeInfinity(depth))
            {
                dest[i] = depth;
                continue;
            }
            var sum = 0f;
            var count = 0;
            var coord = stride == 1 ? i % Width : i / Width;
            for (var d = -4; d <= 4; d++)
            {
                var offset = d * step;
                if (coord + offset < 0 || coord + offset >= Width)
                    continue;
                var j = i + offset * stride;
                if (MathF.Abs(source[j] - depth) > 7)
                    continue;
                var weight = 6 - Math.Abs(d);
                sum += weight * source[j];
                count += weight;
            }
            dest[i] = sum / count;
        }
    }

    private float Slope(int i, int offset)
    {
        var j = i + offset;
        return j < 0 || j >= _depth.Length ? -4 : Math.Clamp(_depth[j] - _depth[i], -4, 4);
    }

    private void Shade(Image<Rgba32> image, uint[] data, int levels, bool editor)
    {
        var step = Math.Max(1, (int) MathF.Round(2 * _scale));
        var light = Vector3.Normalize(new Vector3(-0.54f, -0.85f, 0.64f));
        for (var i = 0; i < _hits.Length; i++)
        {
            var cell = (_hits[i] & 65535) - 1;
            if (cell < 0)
                continue;
            var x = i % Width;
            var dx = Slope(i, -Math.Min(x, step)) - Slope(i, Math.Min(Width - x - 1, step));
            var dy = Slope(i, -step * Width) - Slope(i, step * Width);
            var normal = Vector3.Normalize(new Vector3(dx, dy, 4));
            var brightness = Vector3.Dot(normal, light);
            var grain = ((i * 73 ^ i / 7 * 311) & 7) - 3;
            var shade = 0.81f + 0.245f * brightness + grain * 0.004f;
            var rgb = data[cell] - 1;
            image[i % Width, i / Width] = new Rgba32(
                (byte) Math.Min(255, (rgb >> 16) * shade),
                (byte) Math.Min(255, (rgb >> 8 & 255) * (shade + 0.025f)),
                (byte) Math.Min(255, (rgb & 255) * (shade + 0.06f)));
            if (!editor)
                continue;
            var direction = _right * dx + _down * dy + _eye * 4;
            var next = Adjacent(data, cell, levels, direction);
            _hits[i] |= (next + 1) << 16;
        }
    }

    private int Adjacent(uint[] data, int i, int levels, Vector3 normal)
    {
        var best = -1;
        var dot = 0f;
        void Consider(int cell, float score)
        {
            if (score <= dot || data[cell] != 0)
                return;
            best = cell;
            dot = score;
        }

        if (i % side > 0) Consider(i - 1, -normal.X);
        if (i % side < side - 1) Consider(i + 1, normal.X);
        if (i % _plane >= side) Consider(i - side, -normal.Y);
        if (i % _plane < _plane - side) Consider(i + side, normal.Y);
        if (i >= _plane) Consider(i - _plane, -normal.Z);
        if (i + _plane < levels * _plane) Consider(i + _plane, normal.Z);
        return best;
    }
}
