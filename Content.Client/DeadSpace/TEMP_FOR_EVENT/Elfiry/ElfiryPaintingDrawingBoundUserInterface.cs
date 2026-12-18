// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using System.Linq;
using System.Numerics;
using Content.Shared.DeadSpace.TEMP_FOR_EVENT.Elfiry;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace.TEMP_FOR_EVENT.Elfiry;

public sealed class ElfiryPaintingDrawingBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private ElfiryPaintingDrawingWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<ElfiryPaintingDrawingWindow>();
        var system = EntMan.System<ElfiryPaintingSystem>();
        _window.CanEdit = () => PlayerManager.LocalEntity is { } user && system.CanSave(Owner, user);
        _window.Save += message => SendMessage(message);
        if (EntMan.TryGetComponent<ElfiryPaintingComponent>(Owner, out var poster) && poster.ArtistCanvas)
        {
            _window.CanEdit = () => PlayerManager.LocalEntity is { } artist && system.HasArtistKit(artist);
            _window.EnableStudio(poster);
            if (PlayerManager.LocalEntity is { } painter)
            {
                var drawings = EntMan.System<ElfiryPaintingDrawingSystem>();
                _window.TakeDraft = revision => drawings.TakeDraft(Owner, painter, revision);
                _window.RememberDraft = (revision, pixels) => drawings.RememberDraft(Owner, painter, revision, pixels);
            }
            // Empty canvases have no artwork to wait for. Never replace a saved work with a blank.
            if (poster.DrawingRevision == 0 && poster.Pixels.Length == 0)
                _window.ReceiveDrawing(new ElfiryPaintingDrawingState(Array.Empty<uint>(), 0));
        }
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is ElfiryPaintingDrawingState drawing)
            _window?.ReceiveDrawing(drawing);
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is ElfiryPaintingDrawingResult result)
            _window?.ApplyResult(result);
    }
}

public sealed partial class ElfiryPaintingDrawingWindow : DefaultWindow
{
    public Func<bool>? CanEdit;
    internal Func<int, uint[]?>? TakeDraft;
    internal Action<int, uint[]>? RememberDraft;
    public event Action<ElfiryPaintingDrawingSaveMessage>? Save;

    private readonly ElfiryPaintingCanvas _canvas;
    private readonly Button _save;
    private readonly Button _undo;
    private readonly Button _clear;
    private readonly Button _reload;
    private readonly Button _eraser;
    private readonly List<Button> _colors = new();
    private readonly ColorSelectorSliders _rgb;
    private readonly RichTextLabel _status;
    private uint[] _serverPixels = Array.Empty<uint>();
    private int _serverRevision = -1;
    private int _editRevision = -1;
    private bool _dirty;
    private bool _saving;
    private bool _closeAfterSave;
    private float _retryDelay;
    private float _saveTimeout;
    private Guid? _pendingRequest;
    private bool _conflict;
    private bool _hasPermission;
    private string? _error;
    private string? _statusKey;
    private float _permissionRefresh;

    public ElfiryPaintingDrawingWindow()
    {
        Title = Loc.GetString("handmade-poster-drawing-title");
        var root = _root;
        Contents.AddChild(root);
        _canvas = new ElfiryPaintingCanvas();
        _canvas.CanStartStroke = () =>
        {
            UpdateControls(refreshPermission: true);
            return _canvas.Editable;
        };

        var palette = new BoxContainer { SeparationOverride = 2 };
        for (byte i = 1; i < ElfiryPaintingDrawing.Palette.Length; i++)
        {
            var colorIndex = i;
            var button = new Button { MinSize = new Vector2(24, 24), ToggleMode = true, Pressed = i == 1 };
            button.AddChild(new PanelContainer
            {
                MinSize = new Vector2(14, 14),
                MouseFilter = MouseFilterMode.Ignore,
                PanelOverride = new StyleBoxFlat { BackgroundColor = ElfiryPaintingDrawing.Palette[i] },
            });
            button.OnPressed += _ => SelectColor(colorIndex);
            _colors.Add(button);
            palette.AddChild(button);
        }
        root.AddChild(palette);
        _rgb = new ColorSelectorSliders
        {
            SelectorType = ColorSelectorSliders.ColorSelectorType.Rgb,
            IsAlphaVisible = false,
            Color = ElfiryPaintingDrawing.Palette[1],
            HorizontalExpand = true,
        };
        // The stock selector puts a variable-length English color name next to the mode.
        // This editor already displays the swatch and exact hex code.
        var header = _rgb.Children.FirstOrDefault()?.Children.FirstOrDefault();
        if (header?.Children.OfType<Label>().FirstOrDefault() is { } description)
            description.Visible = false;
        _rgb.OnColorChanged += color => SelectColor(ElfiryPaintingDrawing.Pack(color));
        root.AddChild(_rgb);

        var tools = _basicTools;
        tools.AddChild(new Label { Text = Loc.GetString("handmade-poster-drawing-brush") });
        var brush = new SpinBox { IsValid = value => value is 1 or 3 or 5 or 7 };
        brush.OverrideValue(1);
        brush.SetButtons(new List<int> { -2 }, new List<int> { 2 });
        brush.ValueChanged += args => _canvas.BrushSize = args.Value;
        tools.AddChild(brush);
        _eraser = new Button { Text = Loc.GetString("handmade-poster-drawing-eraser"), ToggleMode = true };
        _eraser.OnPressed += _ => SelectColor(0u);
        tools.AddChild(_eraser);
        _undo = new Button { Text = Loc.GetString("handmade-poster-drawing-undo") };
        _undo.OnPressed += _ => _canvas.Undo();
        tools.AddChild(_undo);
        _clear = new Button { Text = Loc.GetString("handmade-poster-drawing-clear") };
        _clear.OnPressed += _ => _canvas.Clear();
        tools.AddChild(_clear);
        root.AddChild(tools);
        root.AddChild(_canvas);
        _status = new RichTextLabel { Visible = false };
        root.AddChild(_status);

        var actions = new BoxContainer { SeparationOverride = 4 };
        _save = new Button { Text = Loc.GetString("handmade-poster-drawing-save"), HorizontalExpand = true, Disabled = true };
        _save.OnPressed += _ => SaveDrawing();
        actions.AddChild(_save);
        _reload = new Button { Text = Loc.GetString("handmade-poster-drawing-reload"), HorizontalExpand = true };
        _reload.OnPressed += _ => LoadServerDrawing();
        actions.AddChild(_reload);
        root.AddChild(actions);
        _canvas.Changed += () =>
        {
            _dirty = true;
            _error = null;
            UpdateControls();
        };
        UpdateControls();
    }

    public override void Close()
    {
        if (IsOpen && _canvas.Studio && _dirty && !_conflict &&
            (_error == null || _error == "handmade-poster-drawing-wait"))
        {
            _closeAfterSave = true;
            if (!_saving)
                SaveDrawing();
            return;
        }

        base.Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _dirty && _editRevision >= 0)
        {
            RememberDraft?.Invoke(_editRevision, _canvas.Pixels);
            RememberDraft = null;
        }
        base.Dispose(disposing);
    }

    private void SaveDrawing(bool retry = false)
    {
        UpdateControls(refreshPermission: true);
        if (_save.Disabled)
            return;

        _saving = true;
        if (!retry)
            _saveTimeout = 8f;
        _error = null;
        var requestId = Guid.NewGuid();
        _pendingRequest = requestId;
        _canvas.StopStroke();
        UpdateControls();
        var pixels = _canvas.Studio ? ElfiryPaintingDrawing.Encode(_canvas.Pixels) : (uint[]) _canvas.Pixels.Clone();
        Save?.Invoke(new ElfiryPaintingDrawingSaveMessage(pixels, _editRevision, requestId));
    }

    private void SelectColor(byte index)
    {
        var color = ElfiryPaintingDrawing.Palette[index];
        _rgb.Color = color;
        SelectColor(ElfiryPaintingDrawing.Pack(color));
    }

    private void SelectColor(uint color)
    {
        _canvas.StopStroke();
        if (_canvas.Studio && color != 0 && _canvas.Tool == PaintTool.Eraser)
            SelectTool(_lastInkTool);
        _canvas.SelectedColor = color;
        if (_canvas.Studio)
            RefreshInk(color);
        _eraser.Pressed = color == 0;
        for (var i = 0; i < _colors.Count; i++)
            _colors[i].Pressed = ElfiryPaintingDrawing.Pack(ElfiryPaintingDrawing.Palette[i + 1]) == color;
    }

    public void ReceiveDrawing(ElfiryPaintingDrawingState state)
    {
        if (!_canvas.Studio)
            ApplyState(state.Pixels, state.Revision);
        else if (ElfiryPaintingDrawing.TryDecode(state.Pixels, out var pixels))
            ApplyState(pixels, state.Revision);
    }

    private void ApplyState(uint[] pixels, int revision)
    {
        if (revision <= _serverRevision || !ElfiryPaintingDrawing.IsValid(pixels, _canvas.Studio))
            return;

        _serverPixels = (uint[]) pixels.Clone();
        _serverRevision = revision;
        var identical = pixels.Length == 0 ? !_canvas.Pixels.Any(p => p != 0) : pixels.SequenceEqual(_canvas.Pixels);
        if (_canvas.Studio && identical && pixels.Length > 0)
        {
            _editRevision = revision;
            _dirty = _conflict = false;
        }
        else if (!_dirty && !_saving || identical)
            LoadServerDrawing();
        else if (_editRevision != revision)
            _conflict = true;

        if (TakeDraft?.Invoke(revision) is { } draft)
        {
            _canvas.SetPixels(draft);
            _dirty = true;
        }
        TakeDraft = null;
        UpdateControls(refreshPermission: true);
    }

    public void ApplyResult(ElfiryPaintingDrawingResult result)
    {
        // An acknowledgement from a closed editor must never replace the new window's draft.
        if (_pendingRequest != result.RequestId)
            return;

        _pendingRequest = null;
        if (_closeAfterSave && result.Error == "handmade-poster-drawing-wait")
        {
            // A manual save may have just started the server's two-second cooldown.
            _retryDelay = 2.1f;
            return;
        }

        _saving = false;
        if (!_canvas.Studio)
            ApplyState(result.Pixels, result.Revision);
        else if (result.Error == null)
            ApplyState(_canvas.Pixels, result.Revision);
        _error = result.Error;
        UpdateControls();
        if (_closeAfterSave && !_dirty)
            base.Close();
        _closeAfterSave = false;
    }

    private void LoadServerDrawing()
    {
        _canvas.SetPixels(_serverPixels);
        _editRevision = _serverRevision;
        _dirty = false;
        _conflict = false;
        _error = null;
        UpdateControls();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var elapsed = (float) args.DeltaSeconds;
        if (_saving)
            _saveTimeout -= elapsed;
        if (_saving && _saveTimeout <= 0)
        {
            _pendingRequest = null;
            _retryDelay = 0;
            _saving = _closeAfterSave = false;
            _error = _dirty ? "soyuz-painter-save-timeout" : null;
            UpdateControls();
        }
        else if (_saving && _retryDelay > 0)
        {
            _retryDelay -= elapsed;
            if (_retryDelay <= 0)
            {
                _saving = false;
                SaveDrawing(retry: true);
            }
        }
        _permissionRefresh -= elapsed;
        if (_permissionRefresh <= 0)
        {
            _permissionRefresh = 0.25f;
            UpdateControls(refreshPermission: true);
        }
    }

    private void UpdateControls(bool refreshPermission = false)
    {
        if (refreshPermission)
            _hasPermission = CanEdit?.Invoke() == true;
        var ready = _serverRevision >= 0 && !_saving && !_conflict;
        var editable = ready && _hasPermission;
        if (!_canvas.Studio && _hasPermission && _error == "handmade-poster-drawing-readonly")
            _error = null;
        _canvas.Editable = editable;
        if (!editable)
            _canvas.StopStroke();
        _save.Disabled = !ready || !_dirty || (!_canvas.Studio && !_hasPermission);
        _undo.Disabled = !editable || !_canvas.HasUndo;
        _clear.Disabled = !editable;
        if (_canvas.Studio)
        {
            _redo.Disabled = !editable || !_canvas.HasRedo;
            _sizes.Disabled = _canvas.Mural || !editable;
            if (_sizes.SelectedId != _canvas.ScaleFactor)
                _sizes.SelectId(_canvas.ScaleFactor);
        }
        _reload.Disabled = _saving || _serverRevision < 0 || _canvas.Studio && !_dirty && !_conflict;
        var key = _error ?? (_saving ? "handmade-poster-drawing-saving" :
            _conflict ? "handmade-poster-drawing-conflict" : null);
        if (_canvas.Studio && key == null)
            key = _serverRevision < 0 ? "soyuz-painter-loading" :
                !_hasPermission ? (_dirty ? "soyuz-painter-save-only" : "soyuz-painter-kit-needed") :
                _dirty ? "soyuz-painter-draft" : null;
        if (_statusKey != key)
        {
            _statusKey = key;
            _status.Visible = key != null;
            _status.SetMessage(key == null ? string.Empty : Loc.GetString(key));
        }
    }
}

public sealed partial class ElfiryPaintingCanvas : Control
{
    [Dependency] private readonly IClyde _clyde = default!;
    public uint[] Pixels { get; private set; } = new uint[ElfiryPaintingDrawing.PixelCount];
    public bool Editable;
    internal Func<bool>? CanStartStroke;
    public uint SelectedColor = ElfiryPaintingDrawing.Pack(ElfiryPaintingDrawing.Palette[1]);
    public int BrushSize = 1;
    public bool HasUndo => _undo.Count > 0;
    public event Action? Changed;

    private readonly List<uint[]> _undo = new();
    private OwnedTexture? _texture;
    private bool _textureDirty = true;
    private bool _drawing;
    private Vector2i? _lastPoint;
    private float _zoom = 1f;
    private Vector2 _pan;
    private Vector2? _panPoint;

    public ElfiryPaintingCanvas()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;
        MinSize = new Vector2(320, 416);
        HorizontalExpand = true;
        VerticalExpand = true;
    }

    public void SetPixels(uint[] pixels)
    {
        Pixels = pixels.Length != 0
            ? (uint[]) pixels.Clone()
            : new uint[ElfiryPaintingDrawing.PixelCount * (Studio ? 4 : 1)];
        _redo.Clear();
        _undo.Clear();
        Fit();
        _textureDirty = true;
        StopStroke();
    }

    public void StopStroke()
    {
        _drawing = false;
        _lastPoint = null;
    }

    private void Remember()
    {
        _redo.Clear();
        if (_undo.Count >= (Studio ? 20 : 32))
            _undo.RemoveAt(0);
        _undo.Add((uint[]) Pixels.Clone());
    }

    public void Undo()
    {
        if (!Editable || !HasUndo)
            return;
        if (Studio)
            _redo.Add(Pixels);
        Pixels = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        StopStroke();
        _textureDirty = true;
        Changed?.Invoke();
    }

    public void Clear()
    {
        if (!Editable || !Pixels.Any(p => p != 0))
            return;
        Remember();
        Array.Clear(Pixels, 0, Pixels.Length);
        StopStroke();
        _textureDirty = true;
        Changed?.Invoke();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (_textureDirty)
        {
            using var image = ElfiryPaintingTextures.CreateImage(Pixels);
            if (_texture != null && _texture.Size != new Vector2i(image.Width, image.Height))
            {
                _texture.Dispose();
                _texture = null;
            }
            if (_texture == null)
                _texture = _clyde.LoadTextureFromImage(image, "poster-drawing-editor");
            else
                _texture.SetSubImage(Vector2i.Zero, image);
            _textureDirty = false;
        }
        var rect = GetCanvasRect();
        if (Studio)
            handle.DrawRect(UIBox2.FromDimensions(Vector2.Zero, PixelSize), Color.FromHex("#151b21"));
        handle.DrawRect(rect, Color.White);
        if (_texture != null)
            handle.DrawTextureRect(_texture, rect);
        if (Studio && Editable && _cursor is { } cursor && rect.Contains(cursor))
        {
            var radius = Math.Max(2, BrushSize * rect.Width / (2 * SheetWidth));
            handle.DrawCircle(cursor, radius + 1, Color.White, false);
            handle.DrawCircle(cursor, radius, Color.Black, false);
        }
    }

    private UIBox2 GetCanvasRect()
    {
        var imageSize = new Vector2(ElfiryPaintingDrawing.Width, ElfiryPaintingDrawing.Height);
        var scale = Math.Min(PixelSize.X / imageSize.X, PixelSize.Y / imageSize.Y);
        var size = imageSize * Math.Max(0, scale) * _zoom;
        return UIBox2.FromDimensions(((Vector2) PixelSize - size) / 2 + _pan, size);
    }

    private void ClampPan()
    {
        var overflow = GetCanvasRect().Size - (Vector2) PixelSize;
        _pan = new Vector2(
            Math.Clamp(_pan.X, -Math.Max(0, overflow.X) / 2, Math.Max(0, overflow.X) / 2),
            Math.Clamp(_pan.Y, -Math.Max(0, overflow.Y) / 2, Math.Max(0, overflow.Y) / 2));
    }

    protected override void Resized()
    {
        base.Resized();
        ClampPan();
        StopStroke();
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        var rect = GetCanvasRect();
        if (args.Delta.Y == 0 || rect.Width <= 0 || rect.Height <= 0)
            return;

        var anchor = args.RelativePixelPosition;
        var imagePosition = (anchor - rect.TopLeft) / rect.Size;
        _zoom = Math.Clamp(_zoom * MathF.Pow(1.25f, args.Delta.Y), 1f, 16f);
        var size = GetCanvasRect().Size;
        _pan = anchor - imagePosition * size - ((Vector2) PixelSize - size) / 2;
        ClampPan();
        StopStroke();
        _panPoint = null;
        args.Handle();
    }

    private bool TryGetPoint(Vector2 position, out Vector2i point)
    {
        point = default;
        var rect = GetCanvasRect();
        if (rect.Width <= 0 || rect.Height <= 0 || !rect.Contains(position) ||
            !UIBox2.FromDimensions(Vector2.Zero, (Vector2) PixelSize).Contains(position))
            return false;
        var relative = (position - rect.TopLeft) / rect.Size;
        point = new Vector2i(Math.Clamp((int) (relative.X * SheetWidth), 0, SheetWidth - 1),
            Math.Clamp((int) (relative.Y * SheetHeight), 0, SheetHeight - 1));
        return true;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function == EngineKeyFunctions.UIRightClick)
        {
            StopStroke();
            _panPoint = args.RelativePixelPosition;
            args.Handle();
            return;
        }
        if (Studio && CanStartStroke?.Invoke() != true)
            return;
        if (!Editable || args.Function != EngineKeyFunctions.UIClick || !TryGetPoint(args.RelativePixelPosition, out var point))
            return;
        if (Studio && Picking)
        {
            var pixel = Pixels[point.Y * SheetWidth + point.X];
            Picked?.Invoke(pixel == 0 ? uint.MaxValue : pixel);
            args.Handle();
            return;
        }
        Remember();
        if (Studio)
            BeginStroke();
        _drawing = true;
        PaintLine(point, point);
        _lastPoint = Editable ? point : null;
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function == EngineKeyFunctions.UIRightClick)
            _panPoint = null;
        if (args.Function == EngineKeyFunctions.UIClick)
            StopStroke();
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        _cursor = args.RelativePixelPosition;
        if (_panPoint is { } panPoint)
        {
            _pan += args.RelativePixelPosition - panPoint;
            _panPoint = args.RelativePixelPosition;
            ClampPan();
            args.Handle();
            return;
        }
        if (!Editable || !_drawing)
            return;
        if (!TryGetPoint(args.RelativePixelPosition, out var point))
        {
            _lastPoint = null;
            return;
        }
        // Keep one undo entry for the drag, but never bridge the gap outside the paper.
        PaintLine(_lastPoint ?? point, point);
        _lastPoint = Editable ? point : null;
        args.Handle();
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _cursor = null;
        _lastPoint = null;
        _panPoint = null;
    }

    protected override void ControlFocusExited()
    {
        base.ControlFocusExited();
        StopStroke();
        _panPoint = null;
    }

    private void PaintLine(Vector2i from, Vector2i to)
    {
        if (Studio)
        {
            PaintStroke(from, to);
            return;
        }
        var steps = Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y));
        var changed = false;
        var radius = BrushSize / 2;
        for (var step = 0; step <= steps; step++)
        {
            var fraction = steps == 0 ? 0 : (float) step / steps;
            var x = (int) MathF.Round(from.X + (to.X - from.X) * fraction);
            var y = (int) MathF.Round(from.Y + (to.Y - from.Y) * fraction);
            for (var dy = -radius; dy <= radius; dy++)
            for (var dx = -radius; dx <= radius; dx++)
            {
                if (x + dx < 0 || x + dx >= ElfiryPaintingDrawing.Width || y + dy < 0 || y + dy >= ElfiryPaintingDrawing.Height)
                    continue;
                var index = (y + dy) * ElfiryPaintingDrawing.Width + x + dx;
                if (Pixels[index] == SelectedColor)
                    continue;
                Pixels[index] = SelectedColor;
                changed = true;
            }
        }
        if (changed)
        {
            _textureDirty = true;
            Changed?.Invoke();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _texture?.Dispose();
        base.Dispose(disposing);
    }
}
