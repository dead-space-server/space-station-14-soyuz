// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using System.Linq;
using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.Painting;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using FancyWindow = Content.Client.UserInterface.Controls.FancyWindow;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.Painting;

public sealed class ArtistDrawingBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private ArtistDrawingWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<ArtistDrawingWindow>();
        var system = EntMan.System<ArtistCanvasSystem>();
        _window.Save += message => SendMessage(message);
        if (EntMan.TryGetComponent<ArtistCanvasComponent>(Owner, out var poster))
        {
            _window.CanEdit = () => PlayerManager.LocalEntity is { } artist && system.HasArtistKit(artist);
            _window.ConfigureCanvas(poster);
            if (PlayerManager.LocalEntity is { } painter)
            {
                var drawings = EntMan.System<ArtistDrawingSystem>();
                _window.TakeDraft = revision => drawings.TakeDraft(Owner, painter, revision);
                _window.RememberDraft = (revision, pixels) => drawings.RememberDraft(Owner, painter, revision, pixels);
            }
            if (State is ArtistDrawingState drawing)
                _window.ReceiveDrawing(drawing);
            else if (poster.DrawingRevision == 0 && poster.Pixels.Length == 0)
                _window.ReceiveDrawing(new ArtistDrawingState(Array.Empty<uint>(), 0));
        }
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is ArtistDrawingState drawing)
            _window?.ReceiveDrawing(drawing);
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is ArtistDrawingResult result)
            _window?.ApplyResult(result);
    }
}

public sealed partial class ArtistDrawingWindow : FancyWindow
{
    public Func<bool>? CanEdit;
    internal Func<int, uint[]?>? TakeDraft;
    internal Action<int, uint[]>? RememberDraft;
    public event Action<ArtistDrawingSaveMessage>? Save;

    private readonly ArtistCanvasView _canvas;
    private readonly Button _save;
    private readonly Button _undo;
    private readonly Button _clear;
    private readonly Button _reload;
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

    public ArtistDrawingWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("soyuz-painter-title");
        _canvas = new ArtistCanvasView();
        _canvas.CanStartStroke = () =>
        {
            UpdateControls(refreshPermission: true);
            return _canvas.Editable;
        };

        _rgb = new ColorSelectorSliders
        {
            SelectorType = ColorSelectorSliders.ColorSelectorType.Hsv,
            IsAlphaVisible = false,
            Color = ArtistDrawing.Palette[1],
            HorizontalExpand = true,
        };
        // The stock selector puts a variable-length English color name next to the mode.
        // This editor already displays the swatch and exact hex code.
        var header = _rgb.Children.FirstOrDefault()?.Children.FirstOrDefault();
        if (header?.Children.OfType<Label>().FirstOrDefault() is { } description)
            description.Visible = false;
        _rgb.OnColorChanged += color => SelectColor(color, false);
        _undo = new Button { Text = Loc.GetString("soyuz-painter-undo") };
        _undo.OnPressed += _ => _canvas.Undo();
        _clear = new Button { Text = Loc.GetString("soyuz-painter-clear") };
        _clear.OnPressed += _ => _canvas.Clear();
        _status = new RichTextLabel { HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
        _save = new Button { Text = Loc.GetString("soyuz-painter-save"), Disabled = true };
        _save.OnPressed += _ => SaveDrawing();
        _reload = new Button { Text = Loc.GetString("soyuz-painter-reset") };
        _reload.OnPressed += _ => LoadServerDrawing();
        BuildStudio();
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
        if (IsOpen && _dirty && !_conflict &&
            (_error == null || _error == "soyuz-painter-wait"))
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
        var pixels = ArtistDrawing.Encode(_canvas.Pixels);
        Save?.Invoke(new ArtistDrawingSaveMessage(pixels, _editRevision, requestId));
    }

    public void ReceiveDrawing(ArtistDrawingState state)
    {
        if (ArtistDrawing.TryDecode(state.Pixels, out var pixels))
            ApplyState(pixels, state.Revision);
    }

    private void ApplyState(uint[] pixels, int revision)
    {
        if (revision <= _serverRevision || !ArtistDrawing.IsValid(pixels, true))
            return;

        _serverPixels = (uint[]) pixels.Clone();
        _serverRevision = revision;
        var identical = pixels.Length == 0 ? !_canvas.Pixels.Any(p => p != 0) : pixels.SequenceEqual(_canvas.Pixels);
        if (identical && pixels.Length > 0)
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

    public void ApplyResult(ArtistDrawingResult result)
    {
        // An acknowledgement from a closed editor must never replace the new window's draft.
        if (_pendingRequest != result.RequestId)
            return;

        _pendingRequest = null;
        if (_closeAfterSave && result.Error == "soyuz-painter-wait")
        {
            // A manual save may have just started the server's two-second cooldown.
            _retryDelay = 2.1f;
            return;
        }

        _saving = false;
        if (result.Error == null)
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
        _canvas.Editable = editable;
        if (!editable)
            _canvas.StopStroke();
        _save.Disabled = !ready || !_dirty;
        _undo.Disabled = !editable || !_canvas.HasUndo;
        _clear.Disabled = !editable;
        _redo.Disabled = !editable || !_canvas.HasRedo;
        if (!_canvas.Mural)
        {
            _sizes.Disabled = !editable;
            if (_sizes.SelectedId != _canvas.ScaleFactor)
                _sizes.SelectId(_canvas.ScaleFactor);
        }
        _reload.Disabled = _saving || _serverRevision < 0 || !_dirty && !_conflict;
        var key = _error ?? (_saving ? "soyuz-painter-saving" :
            _conflict ? "soyuz-painter-conflict" : null);
        if (key == null)
            key = _serverRevision < 0 ? "soyuz-painter-loading" :
                !_hasPermission ? (_dirty ? "soyuz-painter-save-only" : "soyuz-painter-kit-needed") :
                _dirty ? "soyuz-painter-draft" :
                _serverRevision > 0 ? "soyuz-painter-saved" : "soyuz-painter-ready";
        if (_statusKey != key)
        {
            _statusKey = key;
            _status.SetMessage(Loc.GetString(key));
        }
    }
}

public sealed partial class ArtistCanvasView : Control
{
    [Dependency] private IClyde _clyde = default!;
    public uint[] Pixels { get; private set; } = new uint[ArtistDrawing.PixelCount * 4];
    public bool Editable;
    internal Func<bool>? CanStartStroke;
    public uint SelectedColor = ArtistDrawing.Pack(ArtistDrawing.Palette[1]);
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

    public ArtistCanvasView()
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
            : new uint[ArtistDrawing.PixelCount * 4];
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
        if (_undo.Count >= 20)
            _undo.RemoveAt(0);
        _undo.Add((uint[]) Pixels.Clone());
    }

    public void Undo()
    {
        if (!Editable || !HasUndo)
            return;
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
            using var image = ArtistCanvasTextures.CreateImage(Pixels);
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
        handle.DrawRect(UIBox2.FromDimensions(Vector2.Zero, PixelSize), Color.FromHex("#10161F"));
        handle.DrawRect(UIBox2.FromDimensions(rect.TopLeft + new Vector2(4, 5), rect.Size), Color.Black);
        handle.DrawRect(rect, Color.White);
        if (_texture != null)
            handle.DrawTextureRect(_texture, rect);
        if (Editable && _cursor is { } cursor && rect.Contains(cursor))
        {
            var radius = Math.Max(2, BrushSize * rect.Width / (2 * SheetWidth));
            handle.DrawCircle(cursor, radius + 1, Color.White, false);
            handle.DrawCircle(cursor, radius, Color.Black, false);
        }
    }

    private UIBox2 GetCanvasRect()
    {
        var imageSize = new Vector2(ArtistDrawing.Width, ArtistDrawing.Height);
        var area = (Vector2) PixelSize - new Vector2(24 * UIScale);
        var scale = Math.Min(area.X / imageSize.X, area.Y / imageSize.Y);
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
        ZoomChanged?.Invoke(_zoom);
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
        if (CanStartStroke?.Invoke() != true)
            return;
        if (!Editable || args.Function != EngineKeyFunctions.UIClick || !TryGetPoint(args.RelativePixelPosition, out var point))
            return;
        if (Picking)
        {
            var pixel = Pixels[point.Y * SheetWidth + point.X];
            Picked?.Invoke(pixel == 0 ? uint.MaxValue : pixel);
            args.Handle();
            return;
        }
        Remember();
        BeginStroke();
        _drawing = true;
        PaintStroke(point, point);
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
        PaintStroke(_lastPoint ?? point, point);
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

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _texture?.Dispose();
        base.Dispose(disposing);
    }
}
