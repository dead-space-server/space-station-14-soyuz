// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.Painting;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client.DeadSpace._Soyuz.Painting;

internal enum PaintTool : byte
{
    Pen, Pencil, Marker, Chalk, Round, Flat, Watercolor, Sponge, Eraser,
}

public sealed partial class ArtistDrawingWindow
{
    [Dependency] private IResourceCache _resources = default!;

    private static readonly Color Gold = Color.FromHex("#F2C98C");
    private static readonly Color Mint = Color.FromHex("#8FD8CD");
    private static readonly Color Slate = Color.FromHex("#222C39");
    private readonly Dictionary<PaintTool, ContainerButton> _tools = new();
    private readonly List<ContainerButton> _swatches = new();
    private readonly OptionButton _sizes = new();
    private readonly BoxContainer _paper = new() { SeparationOverride = 8 };
    private readonly Button _redo = new();
    private PaintTool _lastInkTool = PaintTool.Pen;
    private readonly ToolButton _picker = new();
    private readonly Slider _width = new() { MinValue = 1, MaxValue = 32, Value = 1 };
    private readonly StyleBoxFlat _inkChip = new();
    private readonly ArtistWheel _wheel = new();
    private readonly Label _inkCode = new();
    private readonly Label _zoomLabel = new() { MinWidth = 52, FontColorOverride = Mint };

    private static BoxContainer Column() => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = 4,
    };

    private static Label Caption(string key) => new()
    {
        Text = Loc.GetString("soyuz-painter-" + key),
        FontColorOverride = Gold,
        VerticalAlignment = VAlignment.Center,
    };

    private static PanelContainer Panel(Control content, int padding = 8)
    {
        content.Margin = new Thickness(padding);
        var panel = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat(Slate)
            {
                BorderColor = Color.FromHex("#384758"),
                BorderThickness = new Thickness(1),
            },
        };
        panel.AddChild(content);
        return panel;
    }

    private void BuildStudio()
    {
        var root = Column();
        root.SeparationOverride = 7;
        root.Margin = new Thickness(6);
        var background = new PanelContainer { PanelOverride = new StyleBoxFlat(Color.FromHex("#151C26")) };
        background.AddChild(root);
        ContentsContainer.AddChild(background);

        var actions = new BoxContainer { SeparationOverride = 5 };
        actions.AddChild(_undo);
        _redo.Text = Loc.GetString("soyuz-painter-redo");
        _redo.OnPressed += _ => _canvas.Redo();
        actions.AddChild(_redo);
        actions.AddChild(_clear);
        actions.AddChild(new Control { HorizontalExpand = true });
        _paper.AddChild(Caption("paper"));
        for (var scale = 1; scale <= 4; scale++)
            _sizes.AddItem($"{ArtistDrawing.Width * scale} × {ArtistDrawing.Height * scale}", scale);
        _sizes.SelectId(_canvas.ScaleFactor);
        _sizes.OnItemSelected += args => _canvas.ResizeSheet(args.Id);
        _paper.AddChild(_sizes);
        actions.AddChild(_paper);
        actions.AddChild(new Control { HorizontalExpand = true });
        _canvas.ZoomChanged += zoom => _zoomLabel.Text = $"{MathF.Round(zoom * 100)}%";
        _zoomLabel.Text = "100%";
        actions.AddChild(_zoomLabel);
        var fit = new Button { Text = Loc.GetString("soyuz-painter-fit") };
        fit.OnPressed += _ => _canvas.Fit();
        actions.AddChild(fit);
        root.AddChild(Panel(actions, 5));

        var body = new BoxContainer { SeparationOverride = 7, VerticalExpand = true };
        body.AddChild(Panel(BuildTools()));
        body.AddChild(_canvas);
        body.AddChild(Panel(BuildColors()));
        root.AddChild(body);

        var footer = new BoxContainer { SeparationOverride = 8 };
        footer.AddChild(_status);
        footer.AddChild(_reload);
        footer.AddChild(_save);
        root.AddChild(Panel(footer, 5));
        SelectTool(PaintTool.Pen);
    }

    private BoxContainer BuildTools()
    {
        var left = Column();
        left.MinWidth = 154;
        left.AddChild(Caption("tools"));
        var icons = _resources.GetResource<TextureResource>("/Textures/_DeadSpace/_Soyuz/Interface/Painting/tools.png").Texture;
        void AddTool(ContainerButton button, int index, string key)
        {
            var row = new BoxContainer
            {
                SeparationOverride = 8, Margin = new Thickness(6, 2),
                MouseFilter = MouseFilterMode.Ignore,
            };
            row.AddChild(new TextureRect
            {
                Texture = new AtlasTexture(icons, UIBox2.FromDimensions(new Vector2(index * 16, 0), new Vector2(16))),
                SetSize = new Vector2(24),
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                MouseFilter = MouseFilterMode.Ignore,
            });
            row.AddChild(new Label
            {
                Text = Loc.GetString("soyuz-painter-" + key),
                MouseFilter = MouseFilterMode.Ignore,
                VerticalAlignment = VAlignment.Center,
            });
            button.AddChild(row);
            left.AddChild(button);
        }

        foreach (var tool in Enum.GetValues<PaintTool>())
        {
            var button = new ToolButton();
            button.OnPressed += _ => SelectTool(tool);
            _tools.Add(tool, button);
            AddTool(button, (int) tool, tool.ToString().ToLowerInvariant());
        }

        AddTool(_picker, _tools.Count, "picker");
        _picker.OnPressed += _ =>
        {
            _canvas.Picking = _picker.Pressed;
            HighlightTools();
        };
        _canvas.Picked += pixel =>
        {
            _picker.Pressed = _canvas.Picking = false;
            HighlightTools();
            SelectColor(new Color((byte) (pixel >> 24), (byte) (pixel >> 16), (byte) (pixel >> 8)));
        };

        left.AddChild(new Control { VerticalExpand = true });
        left.AddChild(Caption("stroke"));
        left.AddChild(new ArtistCanvasView.Sample(_canvas));

        var size = Caption("size");
        var widthLabel = size.Text;
        void SetWidth(int value)
        {
            size.Text = $"{widthLabel}  {value} px";
            _canvas.BrushSize = value;
        }
        SetWidth(1);
        _width.OnValueChanged += slider => SetWidth((int) MathF.Round(slider.Value));
        left.AddChild(size);
        left.AddChild(_width);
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
        left.AddChild(pressure);
        left.AddChild(strength);
        return left;
    }

    private BoxContainer BuildColors()
    {
        var right = Column();
        right.MinWidth = 202;
        var inkRow = new BoxContainer { SeparationOverride = 8 };
        inkRow.AddChild(Caption("ink"));
        inkRow.AddChild(new PanelContainer { PanelOverride = _inkChip, MinSize = new Vector2(32, 22), HorizontalExpand = true });
        inkRow.AddChild(_inkCode);
        right.AddChild(inkRow);
        _wheel.MinSize = new Vector2(172);
        _wheel.Selected += color => SelectColor(color);
        right.AddChild(_wheel);
        right.AddChild(_rgb);
        right.AddChild(new Control { VerticalExpand = true });
        right.AddChild(Caption("palette"));
        var palette = new GridContainer { Columns = 8, HSeparationOverride = 3, VSeparationOverride = 3 };
        for (var i = 1; i < ArtistDrawing.Palette.Length; i++)
        {
            var color = ArtistDrawing.Palette[i];
            var swatch = new ContainerButton
            {
                MinSize = new Vector2(22),
                StyleBoxOverride = new StyleBoxFlat(color) { BorderThickness = new Thickness(2) },
                ToolTip = $"#{ArtistDrawing.Pack(color) >> 8:X6}",
            };
            swatch.OnPressed += _ => SelectColor(color);
            _swatches.Add(swatch);
            palette.AddChild(swatch);
        }
        right.AddChild(palette);
        SelectColor(ArtistDrawing.Palette[1]);
        return right;
    }

    private void SelectColor(Color color, bool syncSliders = true)
    {
        _canvas.StopStroke();
        if (_canvas.Tool == PaintTool.Eraser)
            SelectTool(_lastInkTool);
        if (syncSliders)
            _rgb.Color = color;
        _canvas.SelectedColor = ArtistDrawing.Pack(color);
        _inkCode.Text = $"#{_canvas.SelectedColor >> 8:X6}";
        _inkChip.BackgroundColor = color;
        _wheel.Ink = color;
        for (var i = 0; i < _swatches.Count; i++)
        {
            if (_swatches[i].StyleBoxOverride is StyleBoxFlat style)
                style.BorderColor = _canvas.SelectedColor == ArtistDrawing.Pack(ArtistDrawing.Palette[i + 1]) ? Gold : Slate;
        }
    }

    public void ConfigureCanvas(ArtistCanvasComponent canvas)
    {
        _canvas.Mural = canvas.Mural;
        if (canvas.Mural)
        {
            Title = Loc.GetString("soyuz-painter-cell", ("cell", canvas.CellName));
            foreach (var child in _paper.Children)
                child.Visible = false;
            var map = new GridContainer { Columns = 5, HSeparationOverride = 1, VSeparationOverride = 1 };
            for (var i = 0; i < 25; i++)
            {
                map.AddChild(new PanelContainer
                {
                    MinSize = new Vector2(6),
                    PanelOverride = new StyleBoxFlat(i == canvas.Cell ? Gold : Color.FromHex("#566B80")),
                });
            }
            _paper.AddChild(map);
            _paper.AddChild(new Label { Text = Title, FontColorOverride = Gold, VerticalAlignment = VAlignment.Center });
        }
        UpdateControls(true);
    }

    private sealed class ToolButton : ContainerButton
    {
        private static readonly StyleBoxFlat Normal = ToolStyle("#2B3747", Slate);
        private static readonly StyleBoxFlat HoverStyle = ToolStyle("#38485C", Gold);
        private static readonly StyleBoxFlat Selected = ToolStyle("#345351", Mint);

        public ToolButton()
        {
            ToggleMode = true;
        }

        private static StyleBoxFlat ToolStyle(string background, Color edge) => new(Color.FromHex(background))
        {
            BorderColor = edge,
            BorderThickness = new Thickness(3, 0, 0, 0),
        };

        protected override void DrawModeChanged()
        {
            base.DrawModeChanged();
            StyleBoxOverride = DrawMode switch
            {
                DrawModeEnum.Pressed => Selected,
                DrawModeEnum.Hover => HoverStyle,
                _ => Normal,
            };
        }
    }

    private void HighlightTools()
    {
        foreach (var (kind, button) in _tools)
            button.Pressed = !_canvas.Picking && kind == _canvas.Tool;
    }

    private void SelectTool(PaintTool tool)
    {
        _canvas.StopStroke();
        _picker.Pressed = _canvas.Picking = false;
        if (tool != PaintTool.Eraser)
            _lastInkTool = tool;
        _canvas.Tool = tool;
        HighlightTools();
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

public sealed partial class ArtistCanvasView
{
    internal event Action<float>? ZoomChanged;
    internal bool Mural;
    internal bool Picking;
    internal event Action<uint>? Picked;
    internal PaintTool Tool;
    internal float Pressure = 1;
    internal int ScaleFactor => ArtistDrawing.Scale(Pixels.Length);
    private int SheetWidth => ArtistDrawing.Width * ScaleFactor;
    private int SheetHeight => ArtistDrawing.Height * ScaleFactor;
    private Vector2? _cursor;
    private readonly List<uint[]> _redo = new();
    private byte[] _coverage = Array.Empty<byte>();
    internal bool HasRedo => _redo.Count != 0;

    internal void Fit()
    {
        _zoom = 1;
        ZoomChanged?.Invoke(_zoom);
        _pan = Vector2.Zero;
        StopStroke();
    }

    internal void ResizeSheet(int scale)
    {
        if (Mural || !Editable || scale == ScaleFactor || scale is < 1 or > 4)
            return;
        Remember();
        var width = ArtistDrawing.Width * scale;
        var height = ArtistDrawing.Height * scale;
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
    internal sealed class Sample(ArtistCanvasView canvas) : Control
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

internal sealed partial class ArtistWheel : Control
{
    [Dependency] private IClyde _clyde = default!;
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
