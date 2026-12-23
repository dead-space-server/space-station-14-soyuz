// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using System.Linq;
using System.Numerics;
using Content.Client.DeadSpace.TEMP_FOR_EVENT.Elfiry;
using Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;

public sealed class WinterSculptureBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private WinterSculptureWindow? _window;

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is WinterStrokeAck ack)
            _window?.Confirm(ack);
    }

    protected override void Open()
    {
        base.Open();
        var window = _window = this.CreateWindow<WinterSculptureWindow>();
        window.Setup(EntMan.GetComponent<WinterSculptureComponent>(Owner),
            (edits, sequence) => SendMessage(new WinterStrokeMessage(edits, sequence)));
    }
}

internal enum SnowTool { Add, Cut, Pick }

public sealed partial class WinterSculptureWindow : DefaultWindow
{
    private readonly ArtistWheel _wheel = new();
    private readonly ColorSelectorSliders _selector = new()
    {
        SelectorType = ColorSelectorSliders.ColorSelectorType.Hsv,
        IsAlphaVisible = false,
    };
    private bool _syncing;
    private readonly List<Button> _tools = new();
    private readonly List<Button> _colors = new();
    private readonly Label _level = new();
    private readonly Label _view = new() { MinSize = new Vector2(42, 0) };
    private readonly Label _status = new();
    private WinterWorkbench? _board;
    private Button _undo = default!;
    private Button _redo = default!;
    private Button _seed = default!;

    public WinterSculptureWindow()
    {
        MinSize = new Vector2(684, 530);
        Title = Loc.GetString("winter-studio");
    }

    private static BoxContainer Column() => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = 5,
    };

    private static void Caption(Control parent, string key)
    {
        parent.AddChild(new Label { Text = Loc.GetString(key), FontColorOverride = Color.FromHex("#A4CADA") });
    }

    private static Button AddButton(Control parent, string text, Action action, bool toggle = false)
    {
        var button = new Button { Text = text, ToggleMode = toggle, HorizontalExpand = true };
        button.OnPressed += _ => action();
        parent.AddChild(button);
        return button;
    }

    internal void Confirm(WinterStrokeAck ack) => _board?.Confirm(ack);

    internal void Setup(WinterSculptureComponent sculpture, Action<ulong[], int> send)
    {
        var board = _board = new WinterWorkbench(sculpture, send);
        var body = new BoxContainer { SeparationOverride = 10, Margin = new Thickness(5) };
        Contents.AddChild(body);
        var tools = Column();
        tools.MinSize = new Vector2(168, 0);
        body.AddChild(tools);
        Caption(tools, "winter-tools");
        foreach (var tool in Enum.GetValues<SnowTool>())
        {
            var name = Loc.GetString("winter-tool-" + tool.ToString().ToLowerInvariant());
            _tools.Add(AddButton(tools, name, () => SelectTool(tool), true));
        }

        Caption(tools, "winter-shape");
        var shapes = new OptionButton { HorizontalExpand = true };
        foreach (var shape in Enum.GetValues<SnowShape>())
            shapes.AddItem(Loc.GetString("winter-" + shape.ToString().ToLowerInvariant()), (int) shape);
        tools.AddChild(shapes);
        shapes.SelectId((int) board.Shape);

        Caption(tools, "winter-brush");
        var sizes = new BoxContainer { SeparationOverride = 3 };
        tools.AddChild(sizes);
        var brushes = new List<Button>();
        void SelectSize(int radius)
        {
            board.Radius = radius;
            for (var j = 0; j < brushes.Count; j++)
                brushes[j].Pressed = j == radius;
        }
        for (var i = 0; i <= 3; i++)
        {
            var radius = i;
            brushes.Add(AddButton(sizes, (i * 2 + 1).ToString(), () => SelectSize(radius), true));
        }
        SelectSize(0);
        shapes.OnItemSelected += args =>
        {
            shapes.SelectId(args.Id);
            board.Shape = (SnowShape) args.Id;
            if (board.Radius == 0)
                SelectSize(2);
            if (board.Tool == SnowTool.Pick)
                SelectTool(SnowTool.Add);
        };
        AddButton(tools, Loc.GetString("winter-mirror"), () => board.Mirror = !board.Mirror, true);
        _seed = AddButton(tools, Loc.GetString("winter-seed"), board.Seed);
        var palette = Column();
        palette.MinSize = new Vector2(180, 0);
        Caption(palette, "winter-pigment");
        _wheel.Selected += color => SelectColor(Pack(color));
        palette.AddChild(_wheel);
        var header = _selector.Children.FirstOrDefault()?.Children.FirstOrDefault();
        if (header?.Children.OfType<Label>().FirstOrDefault() is { } description)
            description.Visible = false;
        _selector.OnColorChanged += color => SelectColor(Pack(color), false);
        palette.AddChild(_selector);
        for (var row = 0; row < 4; row++)
        {
            var line = new BoxContainer { SeparationOverride = 3 };
            palette.AddChild(line);
            for (var col = 0; col < 4; col++)
            {
                var index = row * 4 + col;
                var chip = AddButton(line, string.Empty, () => SelectColor(Pack(Color.FromHex(WinterRelief.Palette[index]))), true);
                chip.AddChild(new PanelContainer
                {
                    MinSize = new Vector2(20, 19),
                    MouseFilter = MouseFilterMode.Ignore,
                    PanelOverride = new StyleBoxFlat(Color.FromHex(WinterRelief.Palette[index])),
                });
                _colors.Add(chip);
            }
        }

        var workspace = Column();
        workspace.HorizontalExpand = true;
        body.AddChild(workspace);
        body.AddChild(palette);
        var top = new BoxContainer { SeparationOverride = 4 };
        workspace.AddChild(top);
        AddButton(top, Loc.GetString("winter-left"), () => board.Rotate(-1));
        top.AddChild(_view);
        AddButton(top, Loc.GetString("winter-right"), () => board.Rotate(1));
        AddButton(top, Loc.GetString("winter-center"), board.Center);
        _undo = AddButton(top, Loc.GetString("winter-undo"), () => board.History(false));
        _redo = AddButton(top, Loc.GetString("winter-redo"), () => board.History(true));
        workspace.AddChild(board);

        var controls = new BoxContainer { SeparationOverride = 5 };
        workspace.AddChild(controls);
        controls.AddChild(_level);
        AddButton(controls, "-", () => board.Slice(-1));
        AddButton(controls, "+", () => board.Slice(1));
        AddButton(controls, Loc.GetString("winter-all"), () => board.Slice(sculpture.Side));
        workspace.AddChild(_status);
        _status.FontColorOverride = Color.FromHex("#B2C7D3");
        board.Picked = ink => SelectColor(ink);
        board.Changed = UpdateLabels;
        SelectColor(Pack(Color.FromHex(WinterRelief.Palette[0])));
        UpdateLabels();
    }

    private static uint Pack(Color color)
        => 1u + ((uint) color.RByte << 16 | (uint) color.GByte << 8 | color.BByte);

    private void SelectColor(uint ink, bool syncSelector = true)
    {
        if (_board == null || _syncing)
            return;
        _syncing = true;
        var rgb = ink - 1;
        _wheel.Ink = new Color((byte) (rgb >> 16), (byte) (rgb >> 8), (byte) rgb);
        if (syncSelector)
            _selector.Color = _wheel.Ink;
        _board.Ink = ink;
        for (var i = 0; i < _colors.Count; i++)
            _colors[i].Pressed = Pack(Color.FromHex(WinterRelief.Palette[i])) == ink;
        SelectTool(SnowTool.Add);
        _syncing = false;
    }

    private void SelectTool(SnowTool tool)
    {
        if (_board == null)
            return;
        _board.Tool = tool;
        for (var i = 0; i < _tools.Count; i++)
            _tools[i].Pressed = i == (int) tool;
        _status.Text = Loc.GetString("winter-hint-" + tool.ToString().ToLowerInvariant());
    }

    private void UpdateLabels()
    {
        if (_board is not { } board)
            return;
        _view.Text = $"{board.Rotation}°";
        _level.Text = Loc.GetString("winter-level", ("n", board.Levels), ("max", board.Side));
        _undo.Disabled = !board.CanUndo;
        _redo.Disabled = !board.CanRedo;
        _seed.Disabled = !board.Empty;
    }
}
