// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Linq;
using System.Numerics;
using Content.Client.Stylesheets;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.DeadSpace._Soyuz.Fusion;

internal sealed partial class ReactorWindow : FusionWindow
{
    private readonly Label _mode = Caption("", null, StyleClass.LabelSubHeading);
    private readonly Label _net = Caption("", Good, StyleClass.LabelHeading);
    private readonly Label _temperature = Caption("", Warm);
    private readonly Label _fusion = Caption("", Cold);
    private readonly Label _hull;
    private readonly Label _integrity;
    private readonly Label _stability;
    private readonly Label _confinement;
    private readonly Label _burn = Caption("", Good);
    private readonly Label _fuelStock = Caption("", Cold);
    private readonly Label _required = Caption("", Text);
    private readonly Label _coupling = Caption("", Warm);
    private readonly Button _auto = new() { Text = T("auto") };
    private readonly Button _purge = new() { Text = T("purge") };
    private readonly Trace _trace = new();
    private readonly Label _tempTop = Caption("", Warm, StyleClass.LabelSubText);
    private readonly Label _tempMid = Caption("", Warm, StyleClass.LabelSubText);
    private readonly Label _powerTop = Caption("", Cold, StyleClass.LabelSubText);
    private readonly Label _powerMid = Caption("", Cold, StyleClass.LabelSubText);
    private readonly Button _stop = new() { MinWidth = 210, MinHeight = 34, StyleClasses = { StyleClass.Negative } };
    private readonly TabContainer _tabs = new() { VerticalExpand = true };
    private readonly Dictionary<FusionCommand, Setpoint> _settings = new();
    private readonly Dictionary<string, Label> _readings = new();
    private readonly Label _d = Caption("", Cold);
    private readonly Label _t = Caption("", Good);
    private readonly Label _he = Caption("", Warm);

    public ReactorWindow(Action<FusionControlMessage> send)
        : base("title", new Vector2(796, 624), send)
    {
        var instruments = Row();
        var monitor = Column(5);
        var legend = Row(6);
        legend.AddChild(Icon("plasma"));
        _temperature.HorizontalExpand = true;
        legend.AddChild(_temperature);
        legend.AddChild(_fusion);
        monitor.AddChild(legend);
        var plot = Row(5);
        plot.VerticalExpand = true;
        plot.AddChild(ScaleLabels(_tempTop, _tempMid, Warm));
        _trace.HorizontalExpand = true;
        plot.AddChild(_trace);
        plot.AddChild(ScaleLabels(_powerTop, _powerMid, Cold));
        monitor.AddChild(plot);
        var axis = Row(0);
        foreach (var time in new[] { T("history"), "−45", "−30", "−15", T("now") })
        {
            var tick = Caption(time, Muted, StyleClass.LabelSubText);
            if (time != T("now"))
                tick.HorizontalExpand = true;
            axis.AddChild(tick);
        }
        monitor.AddChild(axis);
        var screen = Surface(monitor, Ink);
        screen.HorizontalExpand = true;
        instruments.AddChild(screen);

        var stats = Column(5);
        var overview = Row(10);
        var status = Column(2);
        status.HorizontalExpand = true;
        var statusTitle = Row(5);
        statusTitle.AddChild(Icon("balance"));
        statusTitle.AddChild(Caption(T("status"), Muted, StyleClass.LabelSubText));
        status.AddChild(statusTitle);
        status.AddChild(_mode);
        overview.AddChild(status);
        overview.AddChild(new PanelContainer
        {
            MinWidth = 1,
            PanelOverride = new StyleBoxFlat { BackgroundColor = Rule }
        });

        var output = Column(2);
        output.MinWidth = 152;
        var powerTitle = Row(5);
        powerTitle.Align = BoxContainer.AlignMode.End;
        powerTitle.AddChild(Icon("power"));
        powerTitle.AddChild(Caption(T("net"), Muted, StyleClass.LabelSubText));
        output.AddChild(powerTitle);
        _net.Align = Label.AlignMode.Right;
        output.AddChild(_net);
        overview.AddChild(output);
        stats.AddChild(overview);
        stats.AddChild(Divider());
        _hull = Reading(stats, "hull");
        _integrity = Reading(stats, "integrity");
        _confinement = Reading(stats, "contain");
        _stability = Reading(stats, "stability");
        var summary = Surface(stats, Steel, 12, 9);
        summary.MinWidth = 336;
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
        var controls = Column(3);
        controls.Align = BoxContainer.AlignMode.Center;
        var header = Row();
        _auto.OnPressed += _ => Send(FusionCommand.Auto, Data.Auto == FusionAutoStage.Off ? 1 : 0);
        header.AddChild(_auto);
        header.AddChild(new Control { HorizontalExpand = true });
        header.AddChild(_burn);
        header.AddChild(new Control { HorizontalExpand = true });
        header.AddChild(Caption(T("actual"), Cold));
        controls.AddChild(header);
        controls.AddChild(Divider());
        foreach (var command in new[] { FusionCommand.Feed, FusionCommand.TritiumFeed, FusionCommand.Exhaust, FusionCommand.Field, FusionCommand.Heater })
        {
            var setting = new Setpoint(command.ToString().ToLowerInvariant(), value => Send(command, value));
            controls.AddChild(setting);
            _settings.Add(command, setting);
        }
        _settings[FusionCommand.Feed].PairWith(_settings[FusionCommand.TritiumFeed],
            (d, t) => Send(FusionCommand.FuelRates, d, t));
        controls.AddChild(Divider());
        var tuning = Row(10);
        foreach (var value in new[] { _fuelStock, _required, _coupling })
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
            var list = Column(2);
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
        AddReadings("fuel", "feed", "intake-d", "intake-t", "vent", "fuel-loss", "burn", "mix", "fuel-stock", "reserve");
        AddReadings("energy", "power", "fusion", "neutrons", "available", "delivered", "load", "heat", "wall-out", "radiation");
        return columns;
    }

    private static BoxContainer ScaleLabels(Label top, Label middle, Color color)
    {
        var labels = Column(0);
        labels.AddChild(top);
        labels.AddChild(new Control { VerticalExpand = true });
        labels.AddChild(middle);
        labels.AddChild(new Control { VerticalExpand = true });
        labels.AddChild(Caption("0", color, StyleClass.LabelSubText));
        return labels;
    }

    internal override void Display(FusionUiState s)
    {
        Data = s;
        _mode.Text = s.Connected ? NameOf(s.Mode) : T("offline");
        _mode.FontColorOverride = s.Connected ? Signal(s.Mode) : Muted;
        _trace.History = s.History;
        _tempTop.Text = $"{s.PlasmaScale:0}";
        _tempMid.Text = $"{s.PlasmaScale / 2:0.#}";
        _powerTop.Text = $"{s.PowerScale:0}";
        _powerMid.Text = $"{s.PowerScale / 2:0.#}";
        _auto.Disabled = !s.Connected || s.Scram;
        _auto.Text = s.Auto == FusionAutoStage.Off ? T("auto") : T("auto-" + s.Auto.ToString().ToLowerInvariant());
        _auto.Modulate = s.Auto == FusionAutoStage.Off ? Color.White : Cold;
        _stop.Disabled = !s.Connected || s.Scram || (s.Auto == FusionAutoStage.Off && s.Field == 0 && s.Heater == 0 && s.Feed == 0 && s.TritiumFeed == 0 && s.Plasma == 0);
        _burn.Text = $"{T("burn")}  {Rate(s.Burn)}";
        var fuel = s.Deuterium + s.Tritium;
        var stock = Moles(fuel);
        _fuelStock.Text = $"{T("fuel-stock")}  {stock}";
        _required.FontColorOverride = fuel > 0 && s.ActualField < s.RequiredField ? Warm : Text;
        _required.Text = $"{T("required")}  {s.RequiredField:F2} {T("tesla")}";
        _coupling.Text = $"{T("coupling")}  {s.Coupling:P0}";
        _purge.Disabled = !s.Connected || s.Scram ||
            s.Auto is not (FusionAutoStage.Off or FusionAutoStage.PurgeRequired) || s.Plasma > 0 || s.Heater > 0 || fuel + s.Helium <= 0;
        _settings[FusionCommand.Feed].Sync(s.Feed, s, "rate", Rate(s.IntakeD));
        _settings[FusionCommand.TritiumFeed].Sync(s.TritiumFeed, s, "rate", Rate(s.IntakeT));
        _settings[FusionCommand.Exhaust].Sync(s.Exhaust, s, "rate", Rate(s.Vent + s.FuelLoss));
        _settings[FusionCommand.Field].Sync(s.Field, s, "tesla", $"{s.ActualField:F2} {T("tesla")}");
        _settings[FusionCommand.Heater].Sync(s.Heater, s, "mw", Power(s.Heating));
        var supplied = s.Modules.Sum(m => m?.Delivered ?? 0);
        var available = s.Modules.Sum(m => m?.Offered ?? 0);
        var net = supplied - s.Load;
        _net.Text = s.Connected ? Power(net) : "-";
        _net.FontColorOverride = !s.Connected ? Muted : net < 0 ? Warm : Good;
        _temperature.Text = $"{T("plasma")}  {s.Plasma:F1} {T("mk")}";
        _fusion.Text = $"{T("fusion")}  {Power(s.Power)}";
        _hull.Text = $"{s.Hull:F0} K";
        _hull.FontColorOverride = s.Connected && s.Hull >= s.Critical ? Alarm :
            s.Mode == FusionMode.Hot ? Warm : Text;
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
        _readings["fuel-loss"].Text = Rate(s.FuelLoss);
        _readings["fuel-loss"].FontColorOverride = s.FuelLoss > 0 ? Warm : Text;
        _readings["burn"].Text = Rate(s.Burn);
        _readings["fuel-stock"].Text = stock;
        _readings["mix"].Text = s.Tritium <= 0 ? "-" : $"{s.Deuterium / s.Tritium:F2}";
        var limitingFuel = MathF.Min(s.Deuterium, s.Tritium);
        var loss = s.FuelLoss * limitingFuel / MathF.Max(0.001f, s.Deuterium + s.Tritium);
        _readings["reserve"].Text = s.Burn + loss <= 0 ? "-" :
            $"{limitingFuel / (s.Burn + loss):F1} {T("seconds")}";
        _readings["fusion"].Text = Power(s.Power);
        _readings["neutrons"].Text = Power(s.Neutrons);
        _readings["available"].Text = Power(available);
        _readings["delivered"].Text = Power(supplied);
        _readings["load"].Text = Power(s.Load);
        _readings["heat"].Text = Power(s.Heat);
        _readings["wall-out"].Text = Power(s.Modules.Sum(m => m?.Contact ?? 0));
        _readings["radiation"].Text = Power(s.Radiation);
        ShowModule();
    }

    private sealed class Trace : Control
    {
        public byte[] History = [];

        public Trace()
        {
            MinHeight = 94;
            VerticalExpand = true;
            Margin = new Thickness(0, 7);
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            var size = Size - new Vector2(2);
            for (var x = 0; x <= 8; x++)
                handle.DrawLine(new Vector2(1 + size.X * x / 8, 1), new Vector2(1 + size.X * x / 8, Height - 1), Steel);
            for (var y = 0; y <= 4; y++)
                handle.DrawLine(new Vector2(1, 1 + size.Y * y / 4), new Vector2(Width - 1, 1 + size.Y * y / 4), y % 2 == 0 ? Rule : Steel);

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
                    if (i + 2 >= History.Length)
                        handle.DrawRect(new UIBox2(point - new Vector2(3, 2), point + new Vector2(1, 2)), color);
                    previous = point;
                    x += step;
                }
            }
        }
    }
}
