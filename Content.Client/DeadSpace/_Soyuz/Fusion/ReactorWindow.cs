// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using System.Linq;
using System.Numerics;
using Content.Client.Stylesheets;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using Robust.Client.Graphics;
using Robust.Shared.Timing;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.DeadSpace._Soyuz.Fusion;

internal sealed partial class ReactorWindow : FusionWindow
{
    private readonly Label _mode = Caption("", null, StyleClass.LabelSubHeading);
    private readonly Label _hint = Caption("");
    private readonly Label _net = Caption("", Good, StyleClass.LabelHeading);
    private readonly Label _temperature = Caption("", Warm);
    private readonly Label _fusion = Caption("", Cold);
    private readonly Label _hull;
    private readonly Label _integrity;
    private readonly Label _stability;
    private readonly Label _confinement;
    private readonly Label _density = Caption("", Cold);
    private readonly Label _required = Caption("", Text);
    private readonly Label _coupling = Caption("", Warm);
    private readonly Button _purge = new() { Text = T("purge"), ToolTip = T("purge-tip") };
    private readonly Trace _trace = new();
    private readonly Button _stop = new() { MinWidth = 210, MinHeight = 34, StyleClasses = { StyleClass.Negative } };
    private readonly TabContainer _tabs = new() { VerticalExpand = true };
    private readonly Dictionary<FusionCommand, Regulator> _settings = new();
    private readonly Dictionary<string, Label> _readings = new();
    private readonly Label _d = Caption("", Cold);
    private readonly Label _t = Caption("", Good);
    private readonly Label _he = Caption("", Warm);

    public ReactorWindow(Action<FusionControlMessage> send)
        : base("title", new Vector2(796, 624), send)
    {
        var header = Row(12);
        header.AddChild(Icon("balance"));
        _mode.MinWidth = 118;
        header.AddChild(_mode);
        header.AddChild(_hint);
        Body.AddChild(Surface(header, Steel));

        var instruments = Row();
        var monitor = Column(5);
        var legend = Row(6);
        legend.AddChild(Icon("plasma"));
        _temperature.HorizontalExpand = true;
        legend.AddChild(_temperature);
        legend.AddChild(_fusion);
        monitor.AddChild(legend);
        monitor.AddChild(_trace);
        var axis = Row();
        var time = Caption(T("history"), Muted, StyleClass.LabelSubText);
        time.HorizontalExpand = true;
        axis.AddChild(time);
        axis.AddChild(Caption(T("now"), Muted, StyleClass.LabelSubText));
        monitor.AddChild(axis);
        var screen = Surface(monitor, Ink);
        screen.HorizontalExpand = true;
        instruments.AddChild(screen);

        var stats = Column(5);
        var output = Row();
        output.AddChild(Icon("power"));
        var net = Caption(T("net"), Muted);
        net.HorizontalExpand = true;
        output.AddChild(net);
        output.AddChild(_net);
        stats.AddChild(output);
        stats.AddChild(Divider());
        _hull = Reading(stats, "hull");
        _integrity = Reading(stats, "integrity");
        _confinement = Reading(stats, "contain");
        _stability = Reading(stats, "stability");
        var summary = Surface(stats, Steel, 12, 9);
        summary.SetWidth = 294;
        instruments.AddChild(summary);
        Body.AddChild(instruments);

        AddTab("control", BuildControls());
        AddTab("balance", BuildBalance());
        AddTab("modules", BuildModules());
        Body.AddChild(_tabs);

        var footer = Row(8);
        footer.AddChild(Icon("feed"));
        foreach (var value in new[] { _d, _t, _he })
        {
            value.HorizontalExpand = true;
            footer.AddChild(value);
        }
        footer.AddChild(Icon("danger"));
        _stop.Text = T("stop");
        _stop.ToolTip = T("stop-tip");
        _stop.OnPressed += _ => Send(FusionCommand.Scram, 0);
        footer.AddChild(_stop);
        Body.AddChild(footer);
    }

    private void AddTab(string title, Control page)
    {
        page.Margin = new Thickness(10, 8);
        _tabs.AddChild(page);
        TabContainer.SetTabTitle(page, T(title));
    }

    private Control BuildControls()
    {
        var controls = Column(4);
        controls.Align = BoxContainer.AlignMode.Center;
        foreach (var command in new[] { FusionCommand.Feed, FusionCommand.TritiumFeed, FusionCommand.Exhaust, FusionCommand.Field, FusionCommand.Heater })
        {
            var setting = new Regulator(command, value => Send(command, value));
            controls.AddChild(setting);
            _settings.Add(command, setting);
        }
        controls.AddChild(Divider());
        var tuning = Row(10);
        _density.MouseFilter = MouseFilterMode.Stop;
        _density.ToolTip = T("density-tip");
        foreach (var value in new[] { _density, _required, _coupling })
        {
            value.HorizontalExpand = true;
            tuning.AddChild(value);
        }
        _purge.OnPressed += _ => Send(FusionCommand.Purge, 0);
        tuning.AddChild(_purge);
        controls.AddChild(tuning);
        return controls;
    }

    private Control BuildBalance()
    {
        var columns = Row(12);
        void AddReadings(string title, string icon, params string[] keys)
        {
            var list = Column(3);
            var heading = Row();
            heading.AddChild(Icon(icon));
            heading.AddChild(Caption(T(title), Text, StyleClass.LabelSubHeading));
            list.AddChild(heading);
            list.AddChild(Divider());
            foreach (var key in keys)
                _readings.Add(key, Reading(list, key));
            var panel = Surface(list, Steel);
            panel.HorizontalExpand = true;
            columns.AddChild(panel);
        }
        AddReadings("fuel", "feed", "intake-d", "intake-t", "vent", "burn", "mix", "density", "reserve");
        AddReadings("energy", "power", "fusion", "neutrons", "available", "delivered", "load", "heat", "radiation");
        return columns;
    }

    private static string Advice(FusionUiState s)
    {
        if (s.Hull >= 8000)
            return s.Scram ? "rupture-quench" : "rupture";
        if (s.Scram)
            return "shutdown";
        if (s.Hull >= 6000)
            return "overheat";
        if (s.Field > 0 && !s.Powered)
            return "blackout";
        if (s.Modules.Any(m => m?.Mode is FusionMode.Hot or FusionMode.Damaged))
            return "check";
        if (s.Modules.Any(m => m == null || !m.Enabled))
            return "missing";
        if (s.Modules.Any(m => m?.Flow <= 0))
            return "flow";
        if (s.Helium > 0.5f)
            return "ash";
        if (MathF.Abs(s.Deuterium - s.Tritium) > 0.3f)
            return "ratio";
        if (s.Feed == 0 && s.TritiumFeed == 0 && s.Burn <= 0)
            return "admit";
        if (MathF.Min(s.Deuterium, s.Tritium) <= 0)
            return "empty";
        if (s.Burn <= 0 && s.Density > 0.65f)
            return "dense";
        if (s.Burn <= 0 && s.Density < 0.35f)
            return "fill";
        if (s.Confinement < 0.95f)
            return "weak";
        if (s.Burn <= 0 && s.Coupling < 0.72f)
            return "tune";
        if (s.Burn > 0 && s.Heater > 0 && s.Plasma >= 68)
            return "cut-heat";
        if (s.Burn <= 0 && s.Heater == 0)
            return "start-heat";
        if (s.Burn > 0 && s.Exhaust == 0)
            return "ash";
        return s.Heater > 0 ? "warming" : "nominal";
    }

    internal override void Display(FusionUiState s)
    {
        Data = s;
        _mode.Text = NameOf(s.Mode);
        _mode.FontColorOverride = Signal(s.Mode);
        _hint.Text = T(s.Connected ? Advice(s) : "offline");
        _hint.FontColorOverride = !s.Connected || s.Mode >= FusionMode.Warning ? Warm : Text;
        _trace.History = s.History;
        _stop.Disabled = !s.Connected || s.Scram || (s.Field == 0 && s.Heater == 0 && s.Feed == 0 && s.TritiumFeed == 0 && s.Plasma == 0);
        _density.Text = $"{T("density")}  {s.Density:P0}";
        _required.Text = $"{T("required")}  {s.RequiredField:P0}";
        _coupling.Text = $"{T("coupling")}  {s.Coupling:P0}";
        _purge.Disabled = !s.Connected || s.Scram || s.Plasma > 0 || s.Heater > 0 || s.Density + s.Helium <= 0;
        _settings[FusionCommand.Feed].Sync(s.Feed, s);
        _settings[FusionCommand.TritiumFeed].Sync(s.TritiumFeed, s);
        _settings[FusionCommand.Exhaust].Sync(s.Exhaust, s);
        _settings[FusionCommand.Field].Sync(s.Field, s);
        _settings[FusionCommand.Heater].Sync(s.Heater, s);
        var supplied = s.Modules.Sum(m => m?.Delivered ?? 0);
        var available = s.Modules.Sum(m => m?.Offered ?? 0);
        var net = supplied - s.Load;
        _net.Text = s.Connected ? Power(net) : "-";
        _net.FontColorOverride = net < 0 ? Warm : Good;
        _temperature.Text = $"{T("plasma")}  {s.Plasma:F1} {T("mk")}";
        _fusion.Text = $"{T("fusion")}  {Power(s.Power)}";
        _hull.Text = $"{s.Hull:F0} K";
        _hull.FontColorOverride = s.Hull >= 6000 ? Alarm : Text;
        _integrity.FontColorOverride = s.Integrity < 0.5f ? Alarm : Text;
        _integrity.Text = $"{s.Integrity:P0}";
        _stability.Text = $"{s.Stability:P0}";
        _confinement.Text = $"{s.Confinement:P0}";
        _d.Text = $"{T("deuterium")}  {Moles(s.Deuterium)}";
        _t.Text = $"{T("tritium")}  {Moles(s.Tritium)}";
        _he.Text = $"{T("helium")}  {Moles(s.Helium)}";

        _readings["intake-d"].Text = Rate(s.IntakeD);
        _readings["intake-t"].Text = Rate(s.IntakeT);
        _readings["vent"].Text = Rate(s.Vent);
        _readings["burn"].Text = Rate(s.Burn);
        _readings["density"].Text = $"{s.Density:P0}";
        _readings["mix"].Text = s.Tritium <= 0 ? "-" : $"{s.Deuterium / s.Tritium:F2}";
        _readings["reserve"].Text = s.Burn <= 0 ? "-" :
            $"{MathF.Min(s.Deuterium, s.Tritium) / s.Burn:F1} {T("seconds")}";
        _readings["fusion"].Text = Power(s.Power);
        _readings["neutrons"].Text = Power(s.Neutrons);
        _readings["available"].Text = Power(available);
        _readings["delivered"].Text = Power(supplied);
        _readings["load"].Text = Power(s.Load);
        _readings["heat"].Text = Power(s.Heat);
        _readings["radiation"].Text = Power(s.Radiation);
        ShowModule();
    }

    private static Slider Dial(Color color) => new()
    {
        MinHeight = 22,
        HorizontalExpand = true,
        VerticalAlignment = VAlignment.Center,
        Rounded = true,
        BackgroundStyleBoxOverride = new StyleBoxFlat { BackgroundColor = Ink },
        ForegroundStyleBoxOverride = new StyleBoxFlat { BackgroundColor = Color.Transparent },
        FillStyleBoxOverride = new StyleBoxFlat { BackgroundColor = color },
        GrabberStyleBoxOverride = new StyleBoxFlat
        {
            BackgroundColor = Text,
            ContentMarginLeftOverride = 5,
            ContentMarginRightOverride = 5,
        },
    };

    private sealed class Regulator : BoxContainer
    {
        private readonly Slider _slider;
        private readonly Label _value = Caption("", Cold, StyleClass.LabelMonospaceText);
        private readonly Button _off = new() { Text = "0%", MinWidth = 58 };
        private readonly Button _full = new() { Text = "100%", MinWidth = 64 };
        private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
        private readonly Action<int> _change;
        private NetEntity _target;
        private bool _dragValid;
        private int? _pending;
        private TimeSpan _sent;

        public Regulator(FusionCommand command, Action<int> change)
        {
            _change = change;
            var key = command.ToString().ToLowerInvariant();
            _slider = Dial(command switch
            {
                FusionCommand.Heater => Color.FromHex("#B46E38"),
                FusionCommand.Field => Color.FromHex("#7467A6"),
                FusionCommand.Exhaust => Color.FromHex("#4B847B"),
                _ => Color.FromHex("#387DA0")
            });
            SeparationOverride = 10;
            MinHeight = 34;
            AddChild(Icon(command switch
            {
                FusionCommand.Feed => "deuterium",
                FusionCommand.TritiumFeed => "hydrogen",
                _ => key
            }));
            var title = Caption(T(key));
            title.MinWidth = 166;
            title.MouseFilter = MouseFilterMode.Stop;
            title.ToolTip = _slider.ToolTip = T(key + "-tip");
            AddChild(title);
            _value.MinWidth = 54;
            _value.Align = Label.AlignMode.Right;
            AddChild(_off);
            AddChild(_slider);
            AddChild(_full);
            AddChild(_value);
            _off.OnPressed += _ => Submit(0);
            _full.OnPressed += _ => Submit(100);

            // Slider changes its value before raising OnGrabbed on the initial click.
            _slider.OnGrabbed += slider =>
            {
                _dragValid = !slider.Disabled;
                Submit((int) slider.Value);
            };
            _slider.OnValueChanged += slider =>
            {
                if (!_slider.Grabbed || !_dragValid)
                    return;
                var value = (int) slider.Value;
                ShowValue(value);
                if (_timing.RealTime - _sent >= TimeSpan.FromMilliseconds(80))
                    Submit(value);
            };
            _slider.OnReleased += slider =>
            {
                if (_dragValid)
                    Submit((int) slider.Value);
                _dragValid = false;
            };
        }

        private void ShowValue(int value)
        {
            _value.Text = $"{value}%";
            _off.Disabled = _slider.Disabled || value == 0;
            _full.Disabled = _slider.Disabled || value == 100;
        }

        private void Submit(int value)
        {
            if (_slider.Disabled)
                return;

            _slider.SetValueWithoutEvent(value);
            ShowValue(value);
            if (_pending == value)
                return;
            _sent = _timing.RealTime;
            _pending = value;
            _change(value);
        }

        public void Sync(int value, FusionUiState state)
        {
            _slider.Disabled = !state.Connected || state.Scram;
            if (_target != state.Target || _slider.Disabled)
            {
                _dragValid = false;
                _pending = null;
            }
            _target = state.Target;

            // Ignore stale snapshots during a drag, but recover if a command is rejected.
            if (_pending == value || _timing.RealTime - _sent >= TimeSpan.FromSeconds(1))
                _pending = null;
            if ((_slider.Grabbed && _dragValid) || _pending != null)
                return;
            _slider.SetValueWithoutEvent(value);
            ShowValue(value);
        }
    }

    private sealed class Trace : Control
    {
        public byte[] History = [];

        public Trace()
        {
            MinHeight = 108;
            VerticalExpand = true;
            MouseFilter = MouseFilterMode.Stop;
            ToolTip = T("scale");
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            var size = Size - new Vector2(2);
            for (var x = 0; x <= 6; x++)
                handle.DrawLine(new Vector2(1 + size.X * x / 6, 1), new Vector2(1 + size.X * x / 6, Height - 1), Steel);
            for (var y = 0; y <= 6; y++)
                handle.DrawLine(new Vector2(1, 1 + size.Y * y / 6), new Vector2(Width - 1, 1 + size.Y * y / 6), y % 2 == 0 ? Rule : Steel);

            var step = size.X / (FusionUiState.Samples - 1);
            for (var trace = 0; trace < 2; trace++)
            {
                var color = trace == 0 ? Warm : Cold;
                var x = Width - 1 - step * (History.Length / 2 - 1);
                Vector2? previous = null;
                for (var i = trace; i < History.Length; i += 2)
                {
                    var point = new Vector2(x, Height - 1 - size.Y * History[i] / byte.MaxValue);
                    if (previous is {} p)
                    {
                        handle.DrawLine(p, point, color);
                        handle.DrawLine(p - Vector2.UnitY, point - Vector2.UnitY, color);
                    }
                    previous = point;
                    x += step;
                }
            }
        }
    }
}
