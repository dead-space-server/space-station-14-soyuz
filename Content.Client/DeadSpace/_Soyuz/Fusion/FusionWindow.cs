// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Globalization;
using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Robust.Client.ResourceManagement;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Utility;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.DeadSpace._Soyuz.Fusion;

internal abstract class FusionWindow : FancyWindow
{
    protected static readonly Color Ink = Color.FromHex("#11161D");
    protected static readonly Color Steel = Color.FromHex("#252D39");
    protected static readonly Color Rule = Color.FromHex("#404B58");
    protected static readonly Color Text = Color.FromHex("#E8EDF2");
    protected static readonly Color Muted = Color.FromHex("#AEBAC7");
    protected static readonly Color Cold = Color.FromHex("#79C8E8");
    protected static readonly Color Warm = Color.FromHex("#F4BB70");
    protected static readonly Color Good = Color.FromHex("#86D3A3");
    protected static readonly Color Alarm = Color.FromHex("#FF847A");

    protected readonly BoxContainer Body = Column(8);
    protected FusionUiState Data = new();
    private readonly Action<FusionControlMessage> _send;

    protected FusionWindow(string title, Vector2 size, Action<FusionControlMessage> send)
    {
        _send = send;
        Title = T(title);
        HelpGuidebookIds = new() { "SoyuzFusion" };
        MinSize = size;
        SetSize = size;
        Resizable = false;
        Body.Margin = new Thickness(10, 8, 10, 10);
        ContentsContainer.AddChild(Body);
    }

    internal abstract void Display(FusionUiState state);

    protected void Send(FusionCommand command, float value, float tritiumRate = 0)
    {
        if (Data.Connected && !Data.Scram)
            _send(new FusionControlMessage(command, value, Data.Target, tritiumRate));
    }

    protected static string T(string key) => Loc.GetString("fusion-" + key);
    protected static string NameOf(FusionMode mode) => T(mode.ToString().ToLowerInvariant());
    protected static string Power(float value) => $"{value:F2} {T("mw")}";
    protected static string Rate(float value) => $"{value:F3} {T("rate")}";
    protected static string Moles(float value) => $"{value:F2} {T("mol")}";
    protected static Color Signal(FusionMode mode) => mode switch
    {
        FusionMode.Off => Muted,
        FusionMode.Standby => Cold,
        FusionMode.Active or FusionMode.High => Good,
        FusionMode.Heating or FusionMode.Warning => Warm,
        _ => Alarm
    };

    protected static BoxContainer Row(int gap = 8) =>
        new() { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = gap };

    protected static BoxContainer Column(int gap = 4) =>
        new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = gap };

    protected static Label Caption(string text, Color? color = null, string? style = null)
    {
        var label = new Label { Text = text, FontColorOverride = color ?? Text };
        if (style != null)
            label.AddStyleClass(style);
        return label;
    }

    protected static PanelContainer Surface(Control content, Color color, int x = 10, int y = 7)
    {
        content.Margin = new Thickness(x, y);
        return new PanelContainer
        {
            PanelOverride = new StyleBoxFlat { BackgroundColor = color },
            Children = { content }
        };
    }

    protected static PanelContainer Divider() => new()
    {
        MinHeight = 1,
        PanelOverride = new StyleBoxFlat { BackgroundColor = Rule }
    };

    protected static TextureRect Icon(string state) => Machine("panel", 1, state);

    protected static TextureRect Machine(string sprite, float scale, string state = "base")
    {
        var path = new ResPath($"/Textures/_DeadSpace/_Soyuz/Structures/Fusion/{sprite}.rsi");
        var rsi = IoCManager.Resolve<IResourceCache>().GetResource<RSIResource>(path).RSI;
        return new TextureRect
        {
            Texture = rsi[state].GetFrame(RsiDirection.South, 0),
            TextureScale = new Vector2(scale),
            Stretch = TextureRect.StretchMode.KeepCentered,
            VerticalAlignment = VAlignment.Center,
            HorizontalAlignment = HAlignment.Center
        };
    }

    protected static Label Reading(BoxContainer parent, string key, Color? color = null)
    {
        var row = Row();
        var label = Caption(T(key), Muted);
        label.HorizontalExpand = true;
        var number = Caption("", color, StyleClass.LabelMonospaceText);
        row.AddChild(label);
        row.AddChild(number);
        parent.AddChild(row);
        return number;
    }

    protected static void SetAction(Button button, bool running)
    {
        button.Text = T(running ? "disable" : "enable");
        button.RemoveStyleClass(running ? StyleClass.Positive : StyleClass.Negative);
        button.AddStyleClass(running ? StyleClass.Negative : StyleClass.Positive);
    }

    protected sealed class Setpoint : BoxContainer
    {
        private readonly LineEdit _input = new() { SelectAllOnFocus = true, HorizontalExpand = true, MinWidth = 94 };
        private readonly Button _apply = new() { Text = T("apply"), MinWidth = 90, Disabled = true };
        private readonly Label _unit = Caption("", Muted);
        private readonly Label _actual = Caption("", Cold, StyleClass.LabelMonospaceText);
        private readonly Action<float> _submit;
        private Setpoint? _partner;
        private Action<float, float>? _submitPair;
        private NetEntity _target;
        private bool _editing;
        private bool _valid;
        private float _value;

        public Setpoint(string key, Action<float> submit, bool compact = false)
        {
            _submit = submit;
            SeparationOverride = 8;
            MinHeight = 30;
            if (!compact)
            {
                AddChild(Icon(key switch
                {
                    "feed" => "deuterium",
                    "tritiumfeed" => "hydrogen",
                    _ => key,
                }));
            }

            var label = Caption(T(key));
            label.MinWidth = compact ? 95 : 155;
            AddChild(label);
            AddChild(_input);
            _unit.MinWidth = 70;
            AddChild(_unit);
            AddChild(_apply);
            if (!compact)
            {
                _actual.MinWidth = 186;
                _actual.Align = Label.AlignMode.Right;
                AddChild(_actual);
            }

            _input.OnTextChanged += _ =>
            {
                _editing = true;
                _valid = float.TryParse(_input.Text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out _value) &&
                    (key is "feed" or "tritiumfeed" ? FusionControlMessage.ValidFeed(_value) : FusionControlMessage.Valid(_value));
                _unit.FontColorOverride = _valid ? Warm : Alarm;
                RefreshApply();
                _partner?.RefreshApply();
            };
            _input.OnTextEntered += _ => Apply();
            _apply.OnPressed += _ => Apply();
        }

        private void RefreshApply()
        {
            if (!_editing)
                return;
            var both = _partner is { _editing: true };
            _apply.Disabled = !_valid || _partner is { _editing: true, _valid: false };
            _apply.Text = T(!_valid ? "invalid" : both ? "apply-both" : "apply");
        }

        public void PairWith(Setpoint other, Action<float, float> submit)
        {
            _partner = other;
            _submitPair = submit;
            other._partner = this;
            other._submitPair = (second, first) => submit(first, second);
        }

        private void Apply()
        {
            if (_apply.Disabled || !_input.Editable)
                return;
            // Confirm both pending fuel edits in one server update, or just this
            // valve if the other input was left untouched.
            if (_partner is { _editing: true } other && _submitPair != null)
            {
                if (other._apply.Disabled || !other._input.Editable)
                    return;
                _submitPair(_value, other._value);
                other.FinishEdit();
            }
            else
                _submit(_value);

            FinishEdit();
        }

        private void FinishEdit()
        {
            _editing = false;
            _apply.Disabled = true;
            _apply.Text = T("apply");
            _unit.FontColorOverride = Muted;
            _input.ReleaseKeyboardFocus();
        }

        public void Sync(float value, FusionUiState state, string unit, string actual = "")
        {
            _actual.Text = actual;
            _unit.Text = T(unit);
            _input.Editable = state.Connected && !state.Scram && state.Auto == FusionAutoStage.Off;
            if (!_input.Editable || state.Target != _target)
                _editing = false;
            _target = state.Target;
            if (_editing)
                return;
            _input.SetText(value.ToString("0.########", CultureInfo.InvariantCulture));
            _apply.Text = T("apply");
            _apply.Disabled = true;
            _unit.FontColorOverride = Muted;
        }
    }

    protected sealed class Meter : Control
    {
        private float _fill;
        private Color _color;

        public Meter()
        {
            MinHeight = 9;
            HorizontalExpand = true;
        }

        public void Set(float fraction, Color color)
        {
            _fill = Math.Clamp(fraction, 0, 1);
            _color = color;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            handle.DrawRect(new UIBox2(Vector2.Zero, Size), Ink);
            if (_fill > 0)
                handle.DrawRect(new UIBox2(0, 0, Width * _fill, Height), _color);
            for (var i = 1; i < 20; i++)
            {
                var x = MathF.Round(Width * i / 20);
                handle.DrawRect(new UIBox2(x, 0, x + 1, Height), Steel);
            }
        }
    }
}
