// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Message;
using Content.Shared.DeadSpace._Soyuz.Cyberware;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

public sealed partial class SoyuzCyberwareAssemblyWindow : BaseWindow
{
    private const float HeaderHeight = 52f;
    private const float ResizeEdge = 8f;

    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IUserInterfaceManager _uiManager = default!;
    [Dependency] private IEntityManager _entMan = default!;

    public event Action<List<SoyuzCyberwarePlacement>>? SolderPressed;
    public event Action<List<SoyuzCyberwarePlacement>>? DraftChanged;
    public event Action? RepeatPressed;
    public event Action? EjectBlueprintPressed;
    public event Action? EjectPartsPressed;

    private readonly SoyuzCyberwareBoardControl _board = new() { HorizontalExpand = true, VerticalExpand = true };
    private readonly SoyuzCyberwareMeter _meter = new();
    private readonly BoxContainer _tray = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4, HorizontalExpand = true };
    private readonly Label _implantLabel = new() { ClipText = true, HorizontalExpand = true };
    private readonly Label _statusLabel = new() { ClipText = true };
    private readonly SoyuzCyberwareRoundButton _solder;
    private readonly SoyuzCyberwareRoundButton _repeat;
    private readonly SoyuzCyberwareRoundButton _rotate;
    private readonly SoyuzCyberwareRoundButton _clear;
    private readonly SoyuzCyberwareRoundButton _blueprint;
    private readonly SoyuzCyberwareRoundButton _parts;

    private readonly List<SoyuzCyberwarePlacement> _placements = new();
    private SoyuzCyberwareAssemblyState? _state;
    private EntProtoId? _selected;
    private int _rotation;
    private readonly SoyuzCyberwarePulse _pulse = new();
    private readonly EntityPrototypeView _icon = new() { SetSize = new Vector2(48, 48), Scale = new Vector2(1.5f, 1.5f) };
    private readonly RichTextLabel _info = new();
    private readonly Control _infoPanel = new() { MinWidth = 190, MaxWidth = 190, VerticalExpand = true };
    private readonly BoxContainer _body = new() { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
    private readonly Control _help = new() { Visible = false };
    private SoyuzCyberwareQuality _stamp;

    public SoyuzCyberwareAssemblyWindow()
    {
        IoCManager.InjectDependencies(this);

        MouseFilter = MouseFilterMode.Stop;
        MinSize = new Vector2(640, 500);
        var screen = _uiManager.WindowRoot.Size;
        SetSize = new Vector2(
            Math.Clamp(screen.X * 0.9f, MinSize.X, 1000f),
            Math.Clamp(screen.Y * 0.9f, MinSize.Y, 660f));

        AddChild(new SoyuzCyberwarePanel());

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            Margin = new Thickness(14, 10, 14, 14)
        };
        AddChild(root);

        var header = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 12 };
        var titles = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
        titles.AddChild(new Label
        {
            Text = Loc.GetString("soyuz-assembly-title"),
            FontOverride = SoyuzCyberwareDraw.SoyuzFont(14, true),
            FontColorOverride = SoyuzCyberwareDraw.Accent
        });
        _implantLabel.FontColorOverride = SoyuzCyberwareDraw.Dim;
        titles.AddChild(_implantLabel);
        header.AddChild(_icon);
        header.AddChild(titles);
        header.AddChild(_pulse);

        var help = SoyuzButton("?", SoyuzCyberwareDraw.Gold, SoyuzToggleHelp);
        help.HorizontalExpand = false;
        help.VerticalAlignment = VAlignment.Center;
        help.MinSize = new Vector2(32, 32);
        header.AddChild(help);

        var close = SoyuzButton("X", SoyuzCyberwareDraw.Bad, Close);
        close.HorizontalExpand = false;
        close.VerticalAlignment = VAlignment.Center;
        close.MinSize = new Vector2(32, 32);
        header.AddChild(close);
        root.AddChild(header);

        var scroll = new ScrollContainer { MinWidth = 210, VerticalExpand = true, HScrollEnabled = false };
        scroll.AddChild(_tray);
        _body.AddChild(scroll);
        _body.AddChild(_board);

        _infoPanel.AddChild(new SoyuzCyberwarePanel { Edge = SoyuzCyberwareDraw.Disc, Fill = SoyuzCyberwareDraw.Back });
        var infoScroll = new ScrollContainer { HScrollEnabled = false, Margin = new Thickness(10) };
        _info.HorizontalExpand = true;
        infoScroll.AddChild(_info);
        _infoPanel.AddChild(infoScroll);
        _body.AddChild(_infoPanel);

        _help.AddChild(new SoyuzCyberwarePanel { Edge = SoyuzCyberwareDraw.Gold, Fill = SoyuzCyberwareDraw.Back });
        var helpScroll = new ScrollContainer { HScrollEnabled = false, Margin = new Thickness(16) };
        var helpText = new RichTextLabel { HorizontalExpand = true };
        helpText.SetMarkup(Loc.GetString("soyuz-assembly-help-text"));
        helpScroll.AddChild(helpText);
        _help.AddChild(helpScroll);

        var middle = new Control { VerticalExpand = true };
        middle.AddChild(_body);
        middle.AddChild(_help);
        root.AddChild(middle);

        root.AddChild(_meter);
        root.AddChild(_statusLabel);
        _solder = SoyuzButton(Loc.GetString("soyuz-assembly-solder"), SoyuzCyberwareDraw.Good,
            () =>
            {
                SoyuzEvaluate(_placements, out var result);
                _stamp = result.Quality;
                SolderPressed?.Invoke(new List<SoyuzCyberwarePlacement>(_placements));
            });
        _repeat = SoyuzButton(Loc.GetString("soyuz-assembly-repeat"), SoyuzCyberwareDraw.Gold, () =>
        {
            SoyuzEvaluate(new List<SoyuzCyberwarePlacement>(_state?.Scheme ?? new()), out var result);
            _stamp = result.Quality == SoyuzCyberwareQuality.Mark ? SoyuzCyberwareQuality.Gost : result.Quality;
            RepeatPressed?.Invoke();
        });
        _rotate = SoyuzButton(Loc.GetString("soyuz-assembly-rotate"), SoyuzCyberwareDraw.Dim, SoyuzRotate);
        _clear = SoyuzButton(Loc.GetString("soyuz-assembly-clear"), SoyuzCyberwareDraw.Accent, () =>
        {
            _placements.Clear();
            SoyuzCommit();
        });
        _blueprint = SoyuzButton(Loc.GetString("soyuz-assembly-eject-blueprint"), SoyuzCyberwareDraw.Dim, () => EjectBlueprintPressed?.Invoke());
        _parts = SoyuzButton(Loc.GetString("soyuz-assembly-eject-parts"), SoyuzCyberwareDraw.Dim, () =>
        {
            _stamp = SoyuzCyberwareQuality.None;
            EjectPartsPressed?.Invoke();
        });

        var buttons = new GridContainer { Columns = 3 };

        foreach (var button in new[] { _solder, _repeat, _rotate, _clear, _blueprint, _parts })
        {
            buttons.AddChild(button);
        }

        root.AddChild(buttons);

        _meter.QualityNames = new[]
        {
            Loc.GetString("soyuz-assembly-quality-crude"),
            Loc.GetString("soyuz-assembly-quality-factory"),
            Loc.GetString("soyuz-assembly-quality-gost"),
            Loc.GetString("soyuz-assembly-quality-mark")
        };

        _board.CellClicked += SoyuzOnCellClicked;
        _board.RotatePressed += SoyuzRotate;
        _board.CanPlace = cell => _selected is { } id && SoyuzEvaluate(SoyuzWith(id, cell), out _);
    }

    private static SoyuzCyberwareRoundButton SoyuzButton(string text, Color ring, Action pressed)
    {
        var button = new SoyuzCyberwareRoundButton { Text = text, Ring = ring };
        button.Pressed += pressed;
        return button;
    }

    protected override DragMode GetDragModeFor(Vector2 relativeMousePos)
    {
        var mode = DragMode.None;

        if (Resizable)
        {
            if (relativeMousePos.Y < ResizeEdge)
                mode = DragMode.Top;
            else if (relativeMousePos.Y > Size.Y - ResizeEdge)
                mode = DragMode.Bottom;

            if (relativeMousePos.X < ResizeEdge)
                mode |= DragMode.Left;
            else if (relativeMousePos.X > Size.X - ResizeEdge)
                mode |= DragMode.Right;
        }

        if (mode == DragMode.None && relativeMousePos.Y < HeaderHeight)
            mode = DragMode.Move;

        return mode;
    }

    public void SoyuzUpdateState(SoyuzCyberwareAssemblyState state)
    {
        // Отличаем ту же плату от нового чертежа.
        var sameBoard = _state != null
            && _state.Implant == state.Implant
            && System.Linq.Enumerable.SequenceEqual(_state.Burnt, state.Burnt)
            && System.Linq.Enumerable.SequenceEqual(_state.Gold, state.Gold)
            && System.Linq.Enumerable.SequenceEqual(_state.HotCells, state.HotCells);
        // Стало меньше деталей на той же плате после нажатия пайки: имплант готов.
        if (sameBoard && _stamp != SoyuzCyberwareQuality.None && _state!.Stock.Values.Sum() > state.Stock.Values.Sum())
        {
            _board.SoyuzStamp(
                Loc.GetString($"soyuz-assembly-quality-{_stamp.ToString().ToLowerInvariant()}"),
                SoyuzCyberwareMeter.SoyuzStepColor(_stamp));
            _stamp = SoyuzCyberwareQuality.None;
        }

        _state = state;
        _placements.Clear();
        var used = new Dictionary<EntProtoId, int>();

        foreach (var placement in state.Draft)
        {
            used[placement.Chip] = used.GetValueOrDefault(placement.Chip) + 1;

            // Выгруженные детали пропадают и с платы.
            if (used[placement.Chip] <= state.Stock.GetValueOrDefault(placement.Chip))
                _placements.Add(placement);
        }

        SoyuzRefresh();
    }

    private void SoyuzCommit()
    {
        DraftChanged?.Invoke(new List<SoyuzCyberwarePlacement>(_placements));
        SoyuzRefresh();
    }

    private void SoyuzPlaySound(string path)
    {
        _entMan.System<SharedAudioSystem>().PlayGlobal(new SoundPathSpecifier(path), Filter.Local(), false);
    }

    private void SoyuzToggleHelp()
    {
        _help.Visible = !_help.Visible;
        _body.Visible = !_help.Visible;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        // На узком окне плата важнее панели характеристик.
        _infoPanel.Visible = Size.X >= 800f;
    }

    private SoyuzCyberwareChipComponent? SoyuzChip(EntProtoId id)
    {
        return _proto.TryIndex<EntityPrototype>(id, out var proto)
               && proto.TryGetComponent<SoyuzCyberwareChipComponent>(out var chip, _factory)
            ? chip
            : null;
    }

    private void SoyuzRotate()
    {
        _rotation = (_rotation + 1) % 4;
        SoyuzPlaySound("/Audio/Machines/button.ogg");
        SoyuzRefresh();
    }

    private List<SoyuzCyberwarePlacement> SoyuzWith(EntProtoId id, Vector2i cell)
    {
        return new List<SoyuzCyberwarePlacement>(_placements) { new(id, cell, _rotation) };
    }

    private void SoyuzOnCellClicked(Vector2i cell)
    {
        if (_state?.Implant == null)
            return;

        for (var i = 0; i < _placements.Count; i++)
        {
            var placed = _placements[i];

            if (SoyuzChip(placed.Chip) is not { } other
                || !SoyuzCyberwareBoard.SoyuzShape(other, placed.Position, placed.Rotation).Cells.Contains(cell))
                continue;

            _placements.RemoveAt(i);
            SoyuzPlaySound("/Audio/Items/screwdriver.ogg");
            SoyuzCommit();
            return;
        }

        if (_selected is not { } id || SoyuzRemaining(id) <= 0)
            return;

        var candidate = SoyuzWith(id, cell);

        if (!SoyuzEvaluate(candidate, out _))
            return;

        _placements.Add(candidate[^1]);
        _board.SoyuzSpark(SoyuzCyberwareBoard.SoyuzShape(SoyuzChip(id)!, cell, _rotation).Cells);
        SoyuzPlaySound("/Audio/Items/pen_click.ogg");
        SoyuzCommit();
    }

    private int SoyuzRemaining(EntProtoId id)
    {
        return (_state?.Stock.GetValueOrDefault(id) ?? 0) - _placements.Count(p => p.Chip == id);
    }

    private bool SoyuzEvaluate(List<SoyuzCyberwarePlacement> placements, out SoyuzCyberwareBoardResult result)
    {
        result = new SoyuzCyberwareBoardResult();

        if (_state?.Implant == null)
            return false;

        var placed = new List<SoyuzCyberwarePlaced>();

        foreach (var placement in placements)
        {
            if (SoyuzChip(placement.Chip) is { } chip)
                placed.Add(new SoyuzCyberwarePlaced(chip, placement.Position, placement.Rotation));
        }

        var spec = new SoyuzCyberwareBoardSpec(_state.Width, _state.Height, _state.Target, _state.Power, _state.Burnt, _state.Gold, _state.HotCells);
        return SoyuzCyberwareBoard.SoyuzEvaluate(spec, placed, out result);
    }

    private void SoyuzRefresh()
    {
        if (_state == null)
            return;

        _tray.RemoveAllChildren();
        var blanks = 0;

        foreach (var (id, count) in _state.Stock)
        {
            if (!_proto.TryIndex<EntityPrototype>(id, out var proto))
                continue;

            if (SoyuzChip(id) is not { } chip)
            {
                blanks += count;
                continue;
            }

            var shape = SoyuzCyberwareBoard.SoyuzShape(chip, Vector2i.Zero, _selected == id ? _rotation : 0);
            var left = SoyuzRemaining(id);
            var card = new SoyuzCyberwareChipCard(shape.Cells, shape.Pins, chip.Color)
            {
                Title = proto.Name,
                Info = Loc.GetString("soyuz-assembly-card", ("count", left), ("power", chip.Power)),
                Selected = _selected == id,
                Empty = left <= 0,
                ToolTip = proto.Description,
            };
            card.Pressed += () =>
            {
                _selected = id;
                SoyuzRefresh();
            };
            _tray.AddChild(card);
        }

        var hasBoard = _state.Implant != null;
        _implantLabel.Text = _state.Implant is { } implant && _proto.TryIndex<EntityPrototype>(implant, out var target)
            ? Loc.GetString("soyuz-assembly-implant", ("name", target.Name), ("blanks", blanks), ("target", _state.Target))
            : Loc.GetString("soyuz-assembly-insert-blueprint");

        SoyuzEvaluate(_placements, out var result);

        _meter.Used = result.PowerUsed;
        _meter.Max = _state.Power;
        _meter.Quality = result.Quality;
        _meter.EnergyText = Loc.GetString("soyuz-assembly-power", ("used", result.PowerUsed), ("max", _state.Power));

        var status = result.Overloaded ? Loc.GetString("soyuz-assembly-overload")
            : result.Quality == SoyuzCyberwareQuality.None ? Loc.GetString("soyuz-assembly-status-none")
            : Loc.GetString("soyuz-assembly-status", ("working", result.Working), ("target", _state.Target));

        foreach (var module in result.Modules)
        {
            status += " | " + Loc.GetString($"soyuz-assembly-module-{module.ToString().ToLowerInvariant()}");
        }

        _statusLabel.Text = status;
        _statusLabel.FontColorOverride = result.Overloaded ? SoyuzCyberwareDraw.Bad : SoyuzCyberwareDraw.Text;

        _solder.Disabled = result.Quality == SoyuzCyberwareQuality.None || result.Overloaded || blanks == 0;
        _repeat.Disabled = _state.Scheme.Count == 0 || blanks == 0;
        _rotate.Disabled = _selected == null;
        _clear.Disabled = _placements.Count == 0;
        _blueprint.Disabled = !hasBoard;
        _parts.Disabled = _state.Stock.Values.Sum() == 0;

        _pulse.Color = result.Quality >= SoyuzCyberwareQuality.Gost ? SoyuzCyberwareDraw.Good : SoyuzCyberwareDraw.Accent;
        _pulse.Alive = result.Quality != SoyuzCyberwareQuality.None;
        SoyuzRefreshInfo(result);

        var shapes = new List<SoyuzCyberwareBoardShape>();

        for (var i = 0; i < _placements.Count; i++)
        {
            var placement = _placements[i];

            if (SoyuzChip(placement.Chip) is not { } chip)
                continue;

            var (cells, pins) = SoyuzCyberwareBoard.SoyuzShape(chip, placement.Position, placement.Rotation);
            shapes.Add(new SoyuzCyberwareBoardShape(
                chip.Kind,
                cells,
                pins,
                chip.Color,
                result.Powered.Length > i && result.Powered[i],
                result.Hot.Length > i && result.Hot[i],
                result.Jammed.Length > i && result.Jammed[i]));
        }

        SoyuzCyberwareBoardShape? preview = null;

        if (_selected is { } selected && SoyuzRemaining(selected) > 0 && SoyuzChip(selected) is { } current)
        {
            var (cells, pins) = SoyuzCyberwareBoard.SoyuzShape(current, Vector2i.Zero, _rotation);
            preview = new SoyuzCyberwareBoardShape(current.Kind, cells, pins, current.Color, false, false, false);
        }

        _board.SoyuzSetBoard(hasBoard ? _state.Width : 0, hasBoard ? _state.Height : 0, _state.Burnt, _state.Gold, _state.HotCells, shapes, preview);
    }

    private void SoyuzRefreshInfo(SoyuzCyberwareBoardResult result)
    {
        _icon.SetPrototype(_state?.Implant);

        if (_state?.Implant is not { } id
            || !_proto.TryIndex<EntityPrototype>(id, out var proto)
            || !proto.TryGetComponent<SoyuzCyberwareImplantComponent>(out var implant, _factory))
        {
            _info.SetMessage(Loc.GetString("soyuz-assembly-insert-blueprint"));
            return;
        }

        var strength = SoyuzCyberwareBoard.SoyuzStrength(result.Quality);
        var cost = implant.HumanityCost;

        if (result.Modules.Contains(SoyuzCyberwareModule.Overclock))
        {
            strength += 0.2f;
            cost *= 1.3f;
        }

        if (result.Modules.Contains(SoyuzCyberwareModule.Gentle))
            cost *= 0.75f;

        var effects = new List<string>();

        foreach (var effect in implant.Effects)
        {
            effect.AppendDescription(effects);
        }

        var lines = new List<string> { proto.Name, string.Empty, proto.Description, string.Empty };
        lines.AddRange(effects);
        lines.Add(string.Empty);
        lines.Add(Loc.GetString("soyuz-assembly-info-strength", ("percent", (int) MathF.Round(strength * 100f))));
        lines.Add(Loc.GetString("soyuz-assembly-info-cost", ("cost", $"{cost:0.#}")));
        _info.SetMessage(string.Join("\n", lines.ToArray()));
    }
}
