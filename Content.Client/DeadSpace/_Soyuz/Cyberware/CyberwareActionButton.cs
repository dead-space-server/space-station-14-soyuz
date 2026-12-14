// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Maths;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

/// <summary>Кнопка в стиле окна протезирования: фиксированная высота, рамка, состояния наведения, выбора и отключения.</summary>
public sealed class SoyuzCyberwareActionButton : PanelContainer
{
    private readonly Label _label = new()
    {
        Align = Label.AlignMode.Center,
        VAlign = Label.VAlignMode.Center,
        MouseFilter = MouseFilterMode.Ignore
    };

    private bool _hover;
    private bool _disabled;
    private bool _selected;
    private Color _accent = Color.FromHex("#f0a030");

    public event Action? Pressed;

    public string? Text
    {
        get => _label.Text;
        set => _label.Text = value;
    }

    public bool Disabled
    {
        get => _disabled;
        set
        {
            _disabled = value;
            Apply();
        }
    }

    public bool Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            Apply();
        }
    }

    public Color Accent
    {
        get => _accent;
        set
        {
            _accent = value;
            Apply();
        }
    }

    public SoyuzCyberwareActionButton()
    {
        MinHeight = 38;
        HorizontalExpand = true;
        MouseFilter = MouseFilterMode.Stop;
        AddChild(_label);
        Apply();

        OnKeyBindDown += args =>
        {
            if (_disabled || args.Function != EngineKeyFunctions.UIClick)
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

    private void Apply()
    {
        var background = _disabled ? Color.FromHex("#14100e")
            : _selected ? Color.FromHex("#5a3f0e")
            : _hover ? Color.FromHex("#33240c")
            : Color.FromHex("#1e1409");

        var border = _disabled ? Color.FromHex("#3a322c") : _hover ? Color.FromHex("#ffd36a") : _accent;

        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = background,
            BorderColor = border,
            BorderThickness = new Thickness(_selected ? 2.5f : 1.5f)
        };

        _label.FontColorOverride = _disabled ? Color.FromHex("#6a5f55") : Color.FromHex("#ffe29a");
    }
}
