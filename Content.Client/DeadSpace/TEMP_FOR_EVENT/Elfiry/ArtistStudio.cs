// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using System.Numerics;
using Content.Shared.DeadSpace.TEMP_FOR_EVENT.Elfiry;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client.DeadSpace.TEMP_FOR_EVENT.Elfiry;

internal enum PaintTool : byte
{
    Pen, Pencil, Marker, Chalk, Round, Flat, Watercolor, Sponge, Eraser,
}

public sealed partial class ElfiryPaintingDrawingWindow
{
    private readonly BoxContainer _root = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6 };
    private readonly BoxContainer _basicTools = new() { SeparationOverride = 4 };
    private readonly Dictionary<PaintTool, Button> _tools = new();
    private readonly OptionButton _sizes = new();
    private readonly Button _redo = new();
    private PaintTool _lastInkTool = PaintTool.Pen;
    private readonly Button _picker = new() { ToggleMode = true };
    private readonly Slider _width = new() { MinValue = 1, MaxValue = 32, Value = 1 };

    private readonly StyleBoxFlat _inkChip = new();
    private readonly ArtistWheel _wheel = new();
    private readonly Label _inkCode = new();

    private void RefreshInk(uint value)
    {
        _inkCode.Text = $"#{value >> 8:X6}";
        _inkChip.BackgroundColor = new Color((byte) (value >> 24), (byte) (value >> 16), (byte) (value >> 8));
        _wheel.Ink = _inkChip.BackgroundColor;
    }

    private static BoxContainer Column() => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = 4,
    };

    private static Label Caption(string key) => new()
    {
        Text = Loc.GetString("soyuz-painter-" + key),
        FontColorOverride = Color.FromHex("#ecc789"),
    };

    public void EnableStudio(ElfiryPaintingComponent poster)
    {
        Title = Loc.GetString("soyuz-painter-title");
        _canvas.Studio = true;
        _canvas.Mural = poster.Mural;
        _basicTools.Visible = false;
        _undo.Orphan();
        _clear.Orphan();
        _canvas.Orphan();
        _rgb.Orphan();
        var body = new BoxContainer { SeparationOverride = 9, VerticalExpand = true };
        var left = Column();
        left.AddChild(Caption("tools"));
        foreach (var tool in Enum.GetValues<PaintTool>())
        {
            var button = new Button
            {
                Text = Loc.GetString("soyuz-painter-" + tool.ToString().ToLowerInvariant()),
                ToggleMode = true,
                MinSize = new Vector2(135, 29),
            };
            button.OnPressed += _ => SelectTool(tool);
            left.AddChild(button);
            _tools.Add(tool, button);
        }
        _picker.Text = Loc.GetString("soyuz-painter-picker");
        _picker.OnPressed += _ => _canvas.Picking = _picker.Pressed;
        _canvas.Picked += pixel =>
        {
            _picker.Pressed = _canvas.Picking = false;
            _rgb.Color = new Color((byte) (pixel >> 24), (byte) (pixel >> 16), (byte) (pixel >> 8));
            SelectColor(pixel);
        };
        left.AddChild(_picker);
        left.AddChild(new ElfiryPaintingCanvas.Sample(_canvas));
        _wheel.Selected += color =>
        {
            _rgb.Color = color;
            SelectColor(ElfiryPaintingDrawing.Pack(color));
        };
        left.AddChild(_wheel);
        body.AddChild(left);
        body.AddChild(_canvas);

        var right = Column();
        right.MinSize = new Vector2(195, 0);
        if (poster.Mural)
        {
            var cell = Loc.GetString("soyuz-painter-cell", ("cell", poster.CellName));
            Title = cell;
            var locator = new BoxContainer { SeparationOverride = 10 };
            var map = new GridContainer { Columns = 5, HSeparationOverride = 2, VSeparationOverride = 2 };
            for (var i = 0; i < 25; i++)
            {
                map.AddChild(new PanelContainer
                {
                    MinSize = new Vector2(10, 10),
                    PanelOverride = new StyleBoxFlat(Color.FromHex(i == poster.Cell ? "#ffbd55" : "#596775")),
                });
            }
            locator.AddChild(map);
            locator.AddChild(new Label { Text = cell, FontColorOverride = Color.FromHex("#ffbd55") });
            right.AddChild(locator);
        }
        else
            right.AddChild(Caption("paper"));
        for (var scale = 1; scale <= 4; scale++)
            _sizes.AddItem($"{ElfiryPaintingDrawing.Width * scale} × {ElfiryPaintingDrawing.Height * scale}", scale);
        _sizes.SelectId(1);
        _sizes.OnItemSelected += args => _canvas.ResizeSheet(args.Id);
        _sizes.Visible = !poster.Mural;
        right.AddChild(_sizes);
        var inkRow = new BoxContainer { SeparationOverride = 6 };
        inkRow.AddChild(Caption("ink"));
        inkRow.AddChild(new PanelContainer { PanelOverride = _inkChip, MinSize = new Vector2(32, 18), HorizontalExpand = true });
        inkRow.AddChild(_inkCode);
        right.AddChild(inkRow);
        RefreshInk(_canvas.SelectedColor);
        _rgb.SelectorType = ColorSelectorSliders.ColorSelectorType.Hsv;
        right.AddChild(_rgb);

        var size = Caption("size");
        var widthLabel = size.Text;
        void SetWidth(int value)
        {
            size.Text = $"{widthLabel}  {value} px";
            _canvas.BrushSize = value;
        }
        SetWidth(1);
        _width.OnValueChanged += slider => SetWidth((int) MathF.Round(slider.Value));
        right.AddChild(size);
        right.AddChild(_width);
        var pressure = Caption("pressure");
        var pressureLabel = pressure.Text;
        pressure.Text = $"{pressureLabel}  100%";
        var strength = new Slider { MinValue = 1, MaxValue = 100, Value = 100 };
        strength.OnValueChanged += slider =>
        {
            var value = (int) MathF.Round(slider.Value);
            _canvas.Pressure = value / 100f;
            pressure.Text = $"{pressureLabel}  {value}%";
        };
        right.AddChild(pressure);
        right.AddChild(strength);
        right.AddChild(Caption("edit"));
        _redo.Text = Loc.GetString("soyuz-painter-redo");
        _redo.OnPressed += _ => _canvas.Redo();
        right.AddChild(_undo);
        right.AddChild(_redo);
        right.AddChild(_clear);
        var fit = new Button { Text = Loc.GetString("soyuz-painter-fit") };
        fit.OnPressed += _ => _canvas.Fit();
        right.AddChild(fit);
        body.AddChild(right);
        _root.AddChild(body);
        body.SetPositionInParent(1);
        SelectTool(PaintTool.Pen);
        UpdateControls(true);
    }

    private void SelectTool(PaintTool tool)
    {
        _canvas.StopStroke();
        _picker.Pressed = _canvas.Picking = false;
        if (tool != PaintTool.Eraser)
            _lastInkTool = tool;
        _canvas.Tool = tool;
        foreach (var (kind, button) in _tools)
            button.Pressed = kind == tool;
        _width.Value = tool switch
        {
            PaintTool.Pen => 1,
            PaintTool.Pencil => 3,
            PaintTool.Marker or PaintTool.Chalk => 7,
            PaintTool.Sponge => 21,
            _ => 11,
        };
    }
}

public sealed partial class ElfiryPaintingCanvas
{
    internal bool Studio;
    internal bool Mural;
    internal bool Picking;
    internal event Action<uint>? Picked;
    internal PaintTool Tool;
    internal float Pressure = 1;
    internal int ScaleFactor => ElfiryPaintingDrawing.Scale(Pixels.Length);
    private int SheetWidth => ElfiryPaintingDrawing.Width * ScaleFactor;
    private int SheetHeight => ElfiryPaintingDrawing.Height * ScaleFactor;
    private Vector2? _cursor;
    private readonly List<uint[]> _redo = new();
    private byte[] _coverage = Array.Empty<byte>();
    internal bool HasRedo => _redo.Count != 0;

    internal void Fit()
    {
        _zoom = 1;
        _pan = Vector2.Zero;
        StopStroke();
    }

    internal void ResizeSheet(int scale)
    {
        if (Mural || !Editable || scale == ScaleFactor || scale is < 1 or > 4)
            return;
        Remember();
        var width = ElfiryPaintingDrawing.Width * scale;
        var height = ElfiryPaintingDrawing.Height * scale;
        var sourceWidth = SheetWidth;
        var sourceHeight = SheetHeight;
        var resized = new uint[width * height];
        for (var i = 0; i < resized.Length; i++)
            resized[i] = Pixels[i / width * sourceHeight / height * sourceWidth + i % width * sourceWidth / width];
        Pixels = resized;
        Fit();
        _textureDirty = true;
        Changed?.Invoke();
    }

    internal void Redo()
    {
        if (!Editable || !HasRedo)
            return;
        StopStroke();
        _undo.Add(Pixels);
        Pixels = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _textureDirty = true;
        Changed?.Invoke();
    }

    // Cache the small brush preview until a setting actually changes.
    internal sealed class Sample(ElfiryPaintingCanvas canvas) : Control
    {
        private OwnedTexture? _sample;
        private (PaintTool Tool, int Size, float Pressure, uint Color) _settings;

        protected override Vector2 MeasureOverride(Vector2 availableSize) => new(124, 44);

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            var settings = (canvas.Tool, canvas.BrushSize, canvas.Pressure, canvas.SelectedColor);
            if (_sample == null || _settings != settings)
            {
                _settings = settings;
                using var image = new SixLabors.ImageSharp.Image<Rgba32>(132, 44);
                var radius = MathF.Max(1f, canvas.BrushSize / 2f);
                var erasing = canvas.Tool == PaintTool.Eraser;
                for (var x = 0; x < image.Width; x++)
                {
                    var center = 22 + 5 * MathF.Sin(x * 0.06f);
                    for (var y = 0; y < image.Height; y++)
                    {
                        var dx = x - Math.Clamp(x, 17, 114);
                        var weight = canvas.Pigment(dx / radius, (y - center) / radius, x, y);
                        var value = Blend(erasing ? 0x435263ffu : 0xffffffffu,
                            erasing ? 0xffffffffu : canvas.SelectedColor,
                            (uint) MathF.Round(weight * canvas.Pressure * 255));
                        image[x, y] = new Rgba32((byte) (value >> 24), (byte) (value >> 16), (byte) (value >> 8), 255);
                    }
                }
                if (_sample == null)
                    _sample = canvas._clyde.LoadTextureFromImage(image, "artist-brush-preview");
                else
                    _sample.SetSubImage(Vector2i.Zero, image);
            }
            handle.DrawTextureRect(_sample, UIBox2.FromDimensions(Vector2.Zero, PixelSize));
        }

        protected override void Dispose(bool disposing)
        {
            _sample?.Dispose();
            base.Dispose(disposing);
        }
    }

    private void BeginStroke()
    {
        if (_coverage.Length != Pixels.Length)
            _coverage = new byte[Pixels.Length];
        else
            Array.Clear(_coverage);
    }

    // Fixed paper grain. Pressure accumulates between strokes, never between mouse events.
    private static float Grain(int x, int y)
    {
        var hash = unchecked((uint) (x * 73856093 ^ y * 19349663));
        hash = unchecked((hash ^ hash >> 16) * 0x7feb352du);
        return (hash & 255) / 255f;
    }

    private float Pigment(float x, float y, int px, int py)
    {
        var distance = x * x + y * y;
        if (distance > 1)
            return 0;
        var grain = Grain(px, py);
        return Tool switch
        {
            PaintTool.Pencil => (1 - distance) * (0.25f + grain * 0.6f),
            PaintTool.Marker => distance > 0.72f ? 0.88f : 0.72f,
            PaintTool.Chalk => grain < 0.21f ? 0 : 0.3f + grain * 0.64f,
            PaintTool.Round => (1 - distance * distance) * (0.86f + 0.14f * grain),
            PaintTool.Flat => MathF.Abs(x + y * 0.45f) <= 0.48f ? 0.65f + 0.35f * Grain(px, 1) : 0,
            PaintTool.Watercolor => (0.24f + 0.1f * grain + distance * 0.15f) * Math.Min(1, (1 - distance) * 5),
            PaintTool.Sponge => grain < 0.53f ? 0 : grain * (1 - distance),
            _ => 1,
        };
    }

    private static uint Blend(uint paper, uint ink, uint amount)
    {
        if (amount == 255)
            return ink;
        if (paper == 0)
            paper = uint.MaxValue;
        if (ink == 0)
            ink = uint.MaxValue;
        var inv = 255u - amount;
        uint Channel(int shift) => ((((paper >> shift) & 255u) * inv + ((ink >> shift) & 255u) * amount + 127u) / 255u) << shift;
        return Channel(24) | Channel(16) | Channel(8) | 255u;
    }

    private void PaintStroke(Vector2i from, Vector2i to)
    {
        var width = SheetWidth;
        var height = SheetHeight;
        var radius = BrushSize * 0.5f;
        var extent = BrushSize / 2;
        var steps = Math.Max(1, Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y)));
        var ink = Tool == PaintTool.Eraser ? 0u : SelectedColor;
        var before = _undo[^1];
        var changed = false;
        for (var step = 1; step <= steps; step++)
        {
            var x = from.X + (int) MathF.Round((to.X - from.X) * step / (float) steps);
            var y = from.Y + (int) MathF.Round((to.Y - from.Y) * step / (float) steps);
            for (var py = Math.Max(0, y - extent); py <= Math.Min(height - 1, y + extent); py++)
            for (var px = Math.Max(0, x - extent); px <= Math.Min(width - 1, x + extent); px++)
            {
                var i = py * width + px;
                if (_coverage[i] == 255)
                    continue;
                var pigment = Pigment((px - x) / radius, (py - y) / radius, px, py);
                var amount = (byte) MathF.Round(pigment * Pressure * 255);
                if (amount <= _coverage[i])
                    continue;
                _coverage[i] = amount;
                var color = Blend(before[i], ink, amount);
                if (Pixels[i] == color)
                    continue;
                Pixels[i] = color;
                changed = true;
            }
        }
        if (!changed)
            return;
        _textureDirty = true;
        Changed?.Invoke();
    }
}

internal sealed class ArtistWheel : Control
{
    [Dependency] private readonly IClyde _clyde = default!;
    private OwnedTexture? _disk;
    private bool _drag;
    internal Color Ink;
    internal event Action<Color>? Selected;

    public ArtistWheel()
    {
        IoCManager.InjectDependencies(this);
        MinSize = new Vector2(124, 124);
        MouseFilter = MouseFilterMode.Stop;
    }

    private Vector2 CenterPoint => (Vector2) PixelSize / 2;
    private float DiskRadius => Math.Max(1f, Math.Min(PixelSize.X, PixelSize.Y) / 2f - 6);

    private static Color HueAt(Vector2 p)
    {
        var hue = MathF.Atan2(p.Y, p.X) / MathF.Tau;
        return Color.FromHsv(new Vector4(hue < 0 ? hue + 1 : hue, Math.Min(1f, p.Length()), 1, 1));
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (_disk == null)
        {
            const int size = 192;
            using var image = new SixLabors.ImageSharp.Image<Rgba32>(size, size);
            for (var i = 0; i < size * size; i++)
            {
                var point = (new Vector2(i % size, i / size) + new Vector2(0.5f)) / (size / 2f) - Vector2.One;
                if (point.LengthSquared() > 1)
                    continue;
                var c = HueAt(point);
                image[i % size, i / size] = new Rgba32(c.RByte, c.GByte, c.BByte, 255);
            }
            _disk = _clyde.LoadTextureFromImage(image, "artist-wheel");
        }

        var radius = new Vector2(DiskRadius);
        handle.DrawTextureRect(_disk, UIBox2.FromDimensions(CenterPoint - radius, radius * 2));
        var hsv = Color.ToHsv(Ink);
        var angle = hsv.X * MathF.Tau;
        var marker = CenterPoint + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (hsv.Y * DiskRadius);
        handle.DrawCircle(marker, 5, Color.Black);
        handle.DrawCircle(marker, 4, Color.White);
        handle.DrawCircle(marker, 3, Ink);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        var point = (args.RelativePixelPosition - CenterPoint) / DiskRadius;
        if (args.Function != EngineKeyFunctions.UIClick || point.LengthSquared() > 1)
            return;
        _drag = true;
        Selected?.Invoke(HueAt(point));
        args.Handle();
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (!_drag)
            return;
        Selected?.Invoke(HueAt((args.RelativePixelPosition - CenterPoint) / DiskRadius));
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function == EngineKeyFunctions.UIClick)
            _drag = false;
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _drag = false;
    }

    protected override void Dispose(bool disposing)
    {
        _disk?.Dispose();
        base.Dispose(disposing);
    }
}
