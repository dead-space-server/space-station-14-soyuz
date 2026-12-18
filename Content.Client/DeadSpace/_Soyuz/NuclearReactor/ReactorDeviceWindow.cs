// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System.Linq;
using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.NuclearReactor;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.NuclearReactor;

/// <summary>
/// Окно, строящееся из строк и элементов управления, присланных сервером.
/// </summary>
public sealed class ReactorDeviceWindow : DefaultWindow
{
    [Dependency] private readonly IGameTiming _timing = default!;

    public event Action<string, float>? ControlChanged;

    private readonly BoxContainer _root = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(8) };
    private readonly BoxContainer _lines = new() { Orientation = BoxContainer.LayoutOrientation.Vertical };
    private readonly BoxContainer _controls = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Dictionary<string, Row> _rows = new();
    private string _signature = string.Empty;
    private long _lockUntil;
    private bool _suppress;

    private sealed class Row
    {
        public ReactorUiControl Data = default!;
        public Label? Label;
        public Slider? Slider;
        public Button? Button;
        public float LastSent = float.NaN;
    }

    public ReactorDeviceWindow()
    {
        IoCManager.InjectDependencies(this);
        MinSize = new Vector2(360, 200);
        _root.AddChild(_lines);
        _root.AddChild(_controls);
        Contents.AddChild(_root);
    }

    public void Update(ReactorDeviceBuiState state)
    {
        Title = state.Title;
        UpdateLines(state.Lines);

        var signature = string.Join('|', state.Controls.Select(c => $"{c.Id}:{(int) c.Kind}:{c.Enabled}"));
        if (signature != _signature)
        {
            _signature = signature;
            Rebuild(state.Controls);
        }

        _suppress = true;
        foreach (var control in state.Controls)
            Apply(control);
        _suppress = false;
    }

    private long Now()
    {
        return (long) _timing.RealTime.TotalMilliseconds;
    }

    private void UpdateLines(List<ReactorUiLine> lines)
    {
        _lines.RemoveAllChildren();
        foreach (var line in lines)
        {
            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
            if (line.Label.Length > 0)
            {
                row.AddChild(new Label { Text = line.Label + ": ", FontColorOverride = Color.FromHex("#a69e9a") });
            }

            row.AddChild(new Label { Text = line.Value, FontColorOverride = ToneColor(line.Tone) });
            _lines.AddChild(row);
        }
    }

    private void Rebuild(List<ReactorUiControl> controls)
    {
        _controls.RemoveAllChildren();
        _rows.Clear();

        foreach (var control in controls)
        {
            var row = new Row { Data = control };
            var id = control.Id;

            switch (control.Kind)
            {
                case ReactorControlKind.Slider:
                    row.Label = new Label();
                    row.Slider = new Slider
                    {
                        MinValue = control.Min,
                        MaxValue = control.Max,
                        HorizontalExpand = true,
                        MinSize = new Vector2(300, 20)
                    };
                    row.Slider.OnValueChanged += _ =>
                    {
                        if (_suppress || !row.Data.Enabled)
                            return;

                        _lockUntil = Now() + 1500;
                        var value = Snap(row.Slider.Value, row.Data);
                        UpdateSliderLabel(row, value);
                        if (value == row.LastSent)
                            return;

                        row.LastSent = value;
                        ControlChanged?.Invoke(id, value);
                    };
                    _controls.AddChild(row.Label);
                    _controls.AddChild(row.Slider);
                    break;

                case ReactorControlKind.Toggle:
                    row.Button = new Button { Disabled = !control.Enabled, HorizontalExpand = true };
                    row.Button.OnPressed += _ => ControlChanged?.Invoke(id, row.Data.Value > 0.5f ? 0f : 1f);
                    _controls.AddChild(row.Button);
                    break;

                default:
                    row.Button = new Button { Disabled = !control.Enabled, HorizontalExpand = true, Text = control.Label };
                    row.Button.OnPressed += _ => ControlChanged?.Invoke(id, 1f);
                    _controls.AddChild(row.Button);
                    break;
            }

            _rows[id] = row;
        }
    }

    private void Apply(ReactorUiControl control)
    {
        if (!_rows.TryGetValue(control.Id, out var row))
            return;

        row.Data = control;

        switch (control.Kind)
        {
            case ReactorControlKind.Slider when row.Slider != null:
                if (Now() >= _lockUntil)
                {
                    row.Slider.Value = control.Value;
                    row.LastSent = Snap(control.Value, control);
                }

                UpdateSliderLabel(row, Snap(row.Slider.Value, control));
                break;

            case ReactorControlKind.Toggle when row.Button != null:
                row.Button.Text = $"{control.Label}: {(control.Value > 0.5f ? "ВКЛ" : "ВЫКЛ")}";
                break;
        }
    }

    private static void UpdateSliderLabel(Row row, float value)
    {
        if (row.Label != null)
            row.Label.Text = $"{row.Data.Label}: {value:0} {row.Data.Suffix}";
    }

    private static float Snap(float value, ReactorUiControl control)
    {
        return control.Step <= 0f ? value : MathF.Round(value / control.Step) * control.Step;
    }

    private static Color ToneColor(ReactorUiTone tone)
    {
        return tone switch
        {
            ReactorUiTone.Good => Color.FromHex("#59cf93"),
            ReactorUiTone.Warning => Color.FromHex("#f8c53a"),
            ReactorUiTone.Danger => Color.FromHex("#f1641f"),
            _ => Color.FromHex("#ecebe7")
        };
    }
}