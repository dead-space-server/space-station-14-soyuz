// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;
using Content.Shared.Input;
using Robust.Shared.Graphics;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;

internal enum SnowShape { Ball, Block, Cylinder, Cone }

internal sealed partial class WinterWorkbench : Control
{
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IClyde _clyde = default!;

    private readonly WinterSculptureComponent _sculpture;
    private readonly Action<ulong[], int> _send;
    private readonly WinterRelief _relief;
    private readonly Dictionary<int, uint> _original = new();
    private readonly List<ulong[]> _undo = new();
    private readonly List<ulong[]> _redo = new();
    private uint[] _data;
    private int _revision;
    private int _sequence;
    private int _confirmed;
    private int _confirmedRevision;
    private OwnedTexture? _texture;
    private bool _dirty = true;
    private bool _drawing;
    private int _last = -1;
    private readonly int[] _surface;
    private Vector2? _cursor;
    private Vector2? _drag;
    private bool _panning;
    private bool _tilting;
    private Vector2i _renderSize;
    private Vector2 _pan;
    private float _zoom = 1;
    private float _elapsed;

    public SnowTool Tool;
    public SnowShape Shape;
    public uint Ink = 1;
    public bool Mirror;
    public int Radius;
    public Action<uint>? Picked;
    public Action? Changed;
    public int Rotation => (int) MathF.Round(_relief.Rotation) % 360;
    public int Side => _sculpture.Side;
    public int Levels { get; private set; }
    public bool CanUndo => _undo.Count != 0;
    public bool CanRedo => _redo.Count != 0;
    public bool Empty => !Array.Exists(_data, b => b != 0);

    public WinterWorkbench(WinterSculptureComponent sculpture, Action<ulong[], int> send)
    {
        IoCManager.InjectDependencies(this);
        _sculpture = sculpture;
        _send = send;
        _data = WinterVoxels.Read(sculpture);
        _revision = sculpture.Revision;
        _relief = new WinterRelief(Side, 576) { Rotation = sculpture.Facing * 90 };
        _surface = new int[_relief.Width * _relief.Width];
        Levels = Side;
        MinSize = new Vector2(420, 345);
        HorizontalExpand = VerticalExpand = RectClipContent = true;
        MouseFilter = MouseFilterMode.Stop;
    }

    private UIBox2 View()
    {
        var size = new Vector2(Math.Min(PixelSize.X, PixelSize.Y) * _zoom);
        return UIBox2.FromDimensions(((Vector2) PixelSize - size) / 2 + _pan, size);
    }

    // A fixed-size render target covers the control and a margin for surface lighting.
    private UIBox2 Viewport()
    {
        var size = new Vector2(Math.Max(PixelSize.X, PixelSize.Y) * 1.12f);
        return UIBox2.FromDimensions(((Vector2) PixelSize - size) * 0.5f, size);
    }

    public void Center()
    {
        Stop();
        _zoom = 1;
        _pan = Vector2.Zero;
        _relief.Rotation = _sculpture.Facing * 90;
        _relief.Elevation = 27;
        _dirty = true;
        Changed?.Invoke();
    }

    public void Rotate(int step)
    {
        Stop();
        _relief.Rotation = (Rotation + step * 90 + 360) % 360;
        _dirty = true;
        Changed?.Invoke();
    }

    public void Slice(int step)
    {
        Stop();
        Levels = Math.Clamp(Levels + step, 1, Side);
        _dirty = true;
        Changed?.Invoke();
    }

    private bool ContainsSnow(float x, float y, float z, float radius)
    {
        var circle = x * x + y * y;
        var width = (radius - z) * 0.5f;
        return Shape switch
        {
            SnowShape.Block => true,
            SnowShape.Cylinder => circle <= radius * radius,
            SnowShape.Cone => circle <= width * width,
            _ => circle + z * z <= radius * radius,
        };
    }

    public void Seed()
    {
        if (!Empty)
            return;
        Slice(Side);
        var mid = (Side - 1) / 2f;
        var radius = Side / 4;
        for (var z = 0; z < radius * 2; z++)
        for (var y = Side / 2 - radius; y < Side / 2 + radius; y++)
        for (var x = Side / 2 - radius; x < Side / 2 + radius; x++)
        {
            var p = new Vector3(x - mid, y - mid, z + 0.5f - radius);
            if (ContainsSnow(p.X, p.Y, p.Z, radius))
                Set(x + Side * (y + Side * z), Ink);
        }
        Commit();
    }

    private void Set(int i, uint color)
    {
        if (_data[i] == color)
            return;
        _original.TryAdd(i, _data[i]);
        _data[i] = color;
        _dirty = true;
    }

    private void Commit()
    {
        if (_original.Count == 0)
            return;
        WinterVoxels.Settle(_data, Side, _original);
        var changes = new List<ulong>(_original.Count);
        foreach (var (i, before) in _original)
        {
            if (_data[i] != before)
                changes.Add(WinterVoxels.Edit(i, before, _data[i]));
        }
        _original.Clear();
        if (changes.Count == 0)
            return;
        _redo.Clear();
        if (_undo.Count >= 30)
            _undo.RemoveAt(0);
        var stroke = changes.ToArray();
        _undo.Add(stroke);
        Send(stroke);
    }

    private void Send(ulong[] stroke)
    {
        _send(stroke, ++_sequence);
        Changed?.Invoke();
    }

    public void Confirm(WinterStrokeAck ack)
    {
        if (ack.Sequence != _sequence)
            return;
        _confirmed = ack.Sequence;
        _confirmedRevision = ack.Revision;
        _revision = -1;
    }

    public void History(bool redo)
    {
        Stop();
        var source = redo ? _redo : _undo;
        if (source.Count == 0)
            return;
        var stroke = source[^1];
        source.RemoveAt(source.Count - 1);
        var changes = new List<ulong>();
        foreach (var edit in stroke)
        {
            var index = WinterVoxels.Index(edit);
            if (_data[index] != WinterVoxels.After(edit))
                continue;
            var target = WinterVoxels.Before(edit);
            changes.Add(WinterVoxels.Edit(index, _data[index], target));
            _data[index] = target;
        }
        if (changes.Count > 0)
        {
            var inverse = changes.ToArray();
            (redo ? _undo : _redo).Add(inverse);
            _dirty = true;
            Send(inverse);
        }
        Changed?.Invoke();
    }

    private void Stroke(Vector2 pos)
    {
        var view = View();
        if (!view.Contains(pos) || !UIBox2.FromDimensions(Vector2.Zero, PixelSize).Contains(pos) || view.Width <= 0)
            return;
        var viewport = Viewport();
        var pixel = (pos - viewport.TopLeft) * (_relief.Width / viewport.Width);
        var cell = _relief.Pick((int) pixel.X, (int) pixel.Y, Tool == SnowTool.Add, _surface);
        if (cell < 0 || cell == _last)
            return;
        _last = cell;
        if (Tool == SnowTool.Pick)
        {
            if (_data[cell] != 0)
                Picked?.Invoke(_data[cell]);
            Stop();
            return;
        }

        var x = cell % Side;
        var y = cell / Side % Side;
        var z = cell / (Side * Side);
        // Flat-based shapes stand on the selected layer, including the first floor click.
        if (Tool == SnowTool.Add && Shape != SnowShape.Ball)
            z += Radius;
        for (var dz = -Radius; dz <= Radius; dz++)
        for (var dy = -Radius; dy <= Radius; dy++)
        for (var dx = -Radius; dx <= Radius; dx++)
        {
            if (!ContainsSnow(dx, dy, dz, Radius + 0.25f))
                continue;
            Brush(x + dx, y + dy, z + dz);
            if (Mirror)
                Brush(Side - 1 - x - dx, y + dy, z + dz);
        }
    }

    private void Brush(int x, int y, int z)
    {
        if (x < 0 || y < 0 || z < 0 || x >= Side || y >= Side || z >= Levels)
            return;
        var i = x + Side * (y + Side * z);
        switch (Tool)
        {
            case SnowTool.Add when _data[i] == 0:
                Set(i, Ink);
                break;
            case SnowTool.Cut:
                Set(i, 0);
                break;
        }
    }

    private void Stop()
    {
        _drawing = false;
        _last = -1;
        Commit();
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function == EngineKeyFunctions.UIRightClick || args.Function == ContentKeyFunctions.MouseMiddle)
        {
            Stop();
            _drag = args.RelativePixelPosition;
            _tilting = args.Function == ContentKeyFunctions.MouseMiddle;
            _panning = !_tilting && _input.IsKeyDown(Keyboard.Key.Shift);
            args.Handle();
        }
        else if (args.Function == EngineKeyFunctions.UIClick && _drag == null && _texture != null)
        {
            RefreshSurface();
            _drawing = true;
            _elapsed = 0;
            // Keep the original surface under the mouse so a drag makes a ridge, not a tower.
            _relief.Snapshot(_surface);
            Stroke(args.RelativePixelPosition);
            Commit();
            args.Handle();
        }
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function == EngineKeyFunctions.UIClick)
            Stop();
        if (_drag != null && args.Function == (_tilting ? ContentKeyFunctions.MouseMiddle : EngineKeyFunctions.UIRightClick))
        {
            _drag = null;
            args.Handle();
        }
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _cursor = null;
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        var previous = _cursor;
        _cursor = args.RelativePixelPosition;
        if (_drag is { } start)
        {
            var delta = args.RelativePixelPosition - start;
            _drag = args.RelativePixelPosition;
            if (_panning)
            {
                _pan += delta;
                ClampPan();
                _dirty = true;
            }
            else
            {
                if (!_tilting)
                    _relief.Rotation = ((_relief.Rotation + delta.X * 0.55f) % 360 + 360) % 360;
                _relief.Elevation = Math.Clamp(_relief.Elevation + delta.Y * 0.4f, 3f, 90f);
                _dirty = true;
                Changed?.Invoke();
            }
            args.Handle();
        }
        else if (_drawing)
        {
            var end = (Vector2) args.RelativePixelPosition;
            var from = previous ?? end;
            var step = Math.Max(1f, 0.45f * WinterRelief.Unit * View().Width / _relief.ModelWidth);
            var samples = Math.Clamp((int) MathF.Ceiling(Vector2.Distance(from, end) / step), 1, 80);
            for (var i = 1; i <= samples && _drawing; i++)
                Stroke(Vector2.Lerp(from, end, (float) i / samples));
        }
    }

    private void ClampPan()
    {
        var limit = View().Size * 0.5f + (Vector2) PixelSize * 0.15f;
        _pan = Vector2.Clamp(_pan, -limit, limit);
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        Stop();
        var rect = View();
        if (rect.Width <= 0)
            return;
        var anchor = args.RelativePixelPosition;
        var point = (anchor - rect.TopLeft) / rect.Size;
        _zoom = Math.Clamp(_zoom * MathF.Pow(1.25f, args.Delta.Y), 1f, 5f);
        _pan = anchor - point * View().Size - ((Vector2) PixelSize - View().Size) / 2;
        ClampPan();
        _dirty = true;
        args.Handle();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_drawing && (_elapsed += args.DeltaSeconds) >= 0.08f)
        {
            _elapsed = 0;
            Commit();
        }

        // Older state packets must never erase a locally placed voxel mid-stroke.
        if (_drawing || _confirmed != _sequence || _sculpture.Revision < _confirmedRevision ||
            _sculpture.Revision == _revision)
            return;
        _revision = _sculpture.Revision;
        _data = WinterVoxels.Read(_sculpture);
        _dirty = true;
        Changed?.Invoke();
    }

    private void RefreshSurface()
    {
        if (PixelSize.X <= 0 || PixelSize.Y <= 0)
            return;
        if (_dirty || _renderSize != PixelSize)
        {
            _renderSize = PixelSize;
            var ratio = _relief.Width / Viewport().Width;
            _relief.SetView(new Vector2(_relief.Width * 0.5f) + _pan * ratio, View().Width * ratio);
            using var image = _relief.Render(_data, Levels, true);
            if (_texture == null)
            {
                var parameters = TextureLoadParameters.Default;
                parameters.SampleParameters = new TextureSampleParameters { Filter = true };
                _texture = _clyde.LoadTextureFromImage(image, "snow-workbench", parameters);
            }
            else
                _texture.SetSubImage(Vector2i.Zero, image);
            _dirty = false;
        }
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        RefreshSurface();
        handle.DrawRect(UIBox2.FromDimensions(Vector2.Zero, PixelSize), Color.FromHex("#18232C"));
        var rect = View();
        if (_texture != null)
            handle.DrawTextureRect(_texture, Viewport());
        if (_cursor is { } cursor && _drag == null)
        {
            var scale = rect.Width / _relief.ModelWidth;
            if (scale <= 0 || !rect.Contains(cursor))
                return;
            var viewport = Viewport();
            var point = (cursor - viewport.TopLeft) * (_relief.Width / viewport.Width);
            var cell = _relief.Pick((int) point.X, (int) point.Y, Tool == SnowTool.Add, _drawing ? _surface : null);
            if (cell < 0)
                return;
            var accent = Tool == SnowTool.Cut ? Color.FromHex("#EF8669") : Color.FromHex("#F7C767");
            if (Tool != SnowTool.Pick && Shape != SnowShape.Ball && Radius > 0)
            {
                DrawOutline(handle, cell, viewport, accent);
                return;
            }
            var radius = Math.Max(3, ((Tool == SnowTool.Pick ? 0 : Radius) + 0.75f) * WinterRelief.Unit * scale);
            handle.DrawCircle(cursor, radius + 1, Color.FromHex("#28323F"), false);
            handle.DrawCircle(cursor, radius, accent, false);
        }
    }

    private void DrawOutline(DrawingHandleScreen handle, int cell, UIBox2 viewport, Color color)
    {
        var z = cell / (Side * Side);
        var bottom = Math.Max(-z, Tool == SnowTool.Add ? 0 : -Radius) - 0.5f;
        var top = Math.Min(Levels - 1 - z, Tool == SnowTool.Add ? 2 * Radius : Radius) + 0.5f;
        var segments = Shape == SnowShape.Block ? 4 : 24;
        var size = Radius + 0.5f;
        var scale = viewport.Width / _relief.Width;

        Vector2 Point(int index, float height, float radius)
        {
            var angle = MathF.Tau * index / segments;
            if (Shape == SnowShape.Block)
            {
                angle += MathF.PI / 4;
                radius *= MathF.Sqrt(2);
            }
            var offset = new Vector3(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius, height);
            return viewport.TopLeft + _relief.Project(cell, offset) * scale;
        }

        var cap = Shape == SnowShape.Cone ? 0 : size;
        var lower = Point(0, bottom, size);
        var upper = Point(0, top, cap);
        for (var i = 1; i <= segments; i++)
        {
            var nextLower = Point(i, bottom, size);
            var nextUpper = Point(i, top, cap);
            handle.DrawLine(lower, nextLower, color);
            if (cap > 0)
                handle.DrawLine(upper, nextUpper, color);
            if (i % (segments / 4) == 0)
                handle.DrawLine(nextLower, nextUpper, color);
            lower = nextLower;
            upper = nextUpper;
        }
    }

    protected override void ExitedTree()
    {
        Stop();
        _texture?.Dispose();
        _texture = null;
        _dirty = true;
        base.ExitedTree();
    }
}
