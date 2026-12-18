// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Maths;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

/// <summary>Кнопка в стиле окна протезирования: рамка, состояния наведения, выбора и отключения, необязательная вторая строка мелким шрифтом.</summary>
public sealed class SoyuzCyberwareActionButton : PanelContainer
{
    private readonly Label _label = new()
    {
        Align = Label.AlignMode.Center,
        VAlign = Label.VAlignMode.Center,
        MouseFilter = MouseFilterMode.Ignore
    };

    private readonly Label _sub = new()
    {
        Align = Label.AlignMode.Center,
        MouseFilter = MouseFilterMode.Ignore,
        Visible = false
    };

    private readonly BoxContainer _box;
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

    /// <summary>Вторая строка под основным текстом; пустая строка скрывает её.</summary>
    public string? SubText
    {
        get => _sub.Text;
        set
        {
            _sub.Text = value;
            _sub.Visible = !string.IsNullOrEmpty(value);
        }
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

        _box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(6, 4),
            MouseFilter = MouseFilterMode.Ignore
        };

        _box.AddChild(_label);
        _box.AddChild(_sub);
        AddChild(_box);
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

    /// <summary>Подгоняет высоту, поля и шрифты под масштаб окна.</summary>
    public void SoyuzSetScale(float scale, float minHeight = 38f)
    {
        MinHeight = minHeight * scale;
        _box.Margin = new Thickness(6f * scale, 4f * scale);

        if (SoyuzCyberwareText.SoyuzFont(SoyuzCyberwareText.SoyuzFontSize(12f, scale)) is { } main)
            _label.FontOverride = main;

        if (SoyuzCyberwareText.SoyuzFont(SoyuzCyberwareText.SoyuzFontSize(10f, scale)) is { } sub)
            _sub.FontOverride = sub;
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
        _sub.FontColorOverride = _disabled ? Color.FromHex("#5a5048") : Color.FromHex("#b9a98a");
    }
}
