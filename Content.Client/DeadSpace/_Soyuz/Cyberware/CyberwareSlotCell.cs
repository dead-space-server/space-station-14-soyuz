// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Maths;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

public enum CyberwareCellState : byte
{
    Empty,
    Filled,
    Selected,
    Locked
}

/// <summary>Ячейка слота в окне капсулы: рамка, текст и нажатие.</summary>
public sealed class CyberwareSlotCell : PanelContainer
{
    private static readonly Color Border = Color.FromHex("#f0a030");
    private static readonly Color BorderHover = Color.FromHex("#ffd36a");
    private static readonly Color BorderLocked = Color.FromHex("#4a4038");

    private readonly Label _label = new()
    {
        Align = Label.AlignMode.Center,
        VAlign = Label.VAlignMode.Center,
        MouseFilter = MouseFilterMode.Ignore
    };

    private CyberwareCellState _state;
    private bool _hover;
    private Color _accent = Border;

    public event Action? Pressed;

    public CyberwareSlotCell()
    {
        MinSize = new System.Numerics.Vector2(76, 60);
        MouseFilter = MouseFilterMode.Stop;
        AddChild(_label);
        Apply();

        OnKeyBindDown += args =>
        {
            if (_state == CyberwareCellState.Locked || args.Function != EngineKeyFunctions.UIClick)
                return;

            args.Handle();
            Pressed?.Invoke();
        };

        OnMouseEntered += _ =>
        {
            _hover = true;
            Apply();
        };

        OnMouseExited += _ =>
        {
            _hover = false;
            Apply();
        };
    }

    public void Set(CyberwareCellState state, string text, Color? accent = null)
    {
        _state = state;
        _accent = accent ?? Border;
        _label.Text = text;
        Apply();
    }

    private void Apply()
    {
        var background = _state switch
        {
            CyberwareCellState.Filled => Color.FromHex("#3b2b0c"),
            CyberwareCellState.Selected => Color.FromHex("#6a4a0e"),
            CyberwareCellState.Locked => Color.FromHex("#1a1614"),
            _ => Color.FromHex("#17100c")
        };

        var border = _state == CyberwareCellState.Locked ? BorderLocked : _hover ? BorderHover : _accent;
        var thickness = _state == CyberwareCellState.Selected ? 3f : 1.5f;

        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = background,
            BorderColor = border,
            BorderThickness = new Thickness(thickness)
        };

        _label.FontColorOverride = _state == CyberwareCellState.Locked
            ? Color.FromHex("#6a5f55")
            : Color.FromHex("#ffe29a");
    }
}
