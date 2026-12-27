// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Client.Stylesheets;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.DeadSpace._Soyuz.Fusion;

internal sealed partial class ReactorWindow
{
    private readonly ModuleSelector[] _modules = new ModuleSelector[4];
    private readonly Label _moduleStatus = Caption("", Text, StyleClass.LabelSubHeading);
    private readonly Label _average = Caption("", Muted);
    private readonly Button _toggle = new() { MinWidth = 128 };
    private readonly BoxContainer _moduleDetails = Column(6);
    private readonly Dictionary<string, Label> _moduleValues = new();
    private int _selected;

    private Control BuildModules()
    {
        var row = Row(10);
        var list = Column(3);
        list.Align = BoxContainer.AlignMode.Center;
        for (var i = 0; i < _modules.Length; i++)
        {
            var slot = i;
            var selector = new ModuleSelector(T("side-" + i));
            selector.OnPressed += _ =>
            {
                _selected = slot;
                ShowModule();
            };
            _modules[i] = selector;
            list.AddChild(selector);
        }
        row.AddChild(Surface(list, Ink, 5, 5));

        var details = Column(6);
        var title = Row();
        title.AddChild(Icon("hull"));
        _moduleStatus.HorizontalExpand = true;
        title.AddChild(_moduleStatus);
        title.AddChild(_average);
        title.AddChild(_toggle);
        _toggle.OnPressed += _ => Send(FusionCommand.Module, _selected);
        details.AddChild(title);
        details.AddChild(Divider());

        var columns = Row(12);
        void AddColumn(string icon, string heading, params string[] readings)
        {
            var group = Column(2);
            group.HorizontalExpand = true;
            var header = Row();
            header.AddChild(Icon(icon));
            header.AddChild(Caption(T(heading), Cold));
            group.AddChild(header);
            foreach (var key in readings)
                _moduleValues[key] = Reading(group, key);
            columns.AddChild(group);
        }

        AddColumn("power", "module-power", "insert", "module-temp", "integrity", "delivered", "available", "capture", "contact");
        AddColumn("coolant", "loop", "flow-rate", "pressure-in", "pressure-out", "inlet", "outlet", "return", "cooling");
        _moduleDetails.AddChild(columns);
        details.AddChild(_moduleDetails);
        var panel = Surface(details, Steel);
        panel.HorizontalExpand = true;
        row.AddChild(panel);
        return row;
    }

    private void ShowModule()
    {
        for (var i = 0; i < _modules.Length; i++)
            _modules[i].UpdateReading(Data.Modules[i], i == _selected);

        var m = Data.Modules[_selected];
        _average.Visible = _toggle.Visible = _moduleDetails.Visible = m != null;
        _moduleStatus.FontColorOverride = m == null ? Muted : Signal(m.Mode);
        _moduleStatus.Text = T("side-" + _selected) + "   " + (m == null ? T("not-installed") : NameOf(m.Mode));
        if (m == null)
            return;

        _moduleValues["insert"].Text = T("insert-" + m.Insert.ToString().ToLowerInvariant());
        _average.Text = $"{T("module-average")} {m.OperatingTemperature:F0} K";
        SetAction(_toggle, m.Enabled);
        _toggle.Disabled = Data.Scram;
        _moduleValues["module-temp"].Text = $"{m.Temperature:F0} K";
        _moduleValues["module-temp"].FontColorOverride = m.Temperature >= 4500 ? Alarm : Text;
        _moduleValues["integrity"].FontColorOverride = m.Integrity < 0.5f ? Alarm : Text;
        _moduleValues["integrity"].Text = $"{m.Integrity:P0}";
        _moduleValues["delivered"].Text = Power(m.Delivered);
        _moduleValues["delivered"].FontColorOverride = Good;
        _moduleValues["available"].Text = Power(m.Offered);
        _moduleValues["capture"].Text = Power(m.Absorbed);
        _moduleValues["contact"].Text = Power(m.Contact);
        _moduleValues["inlet"].Text = m.Flow > 0 ? $"{m.Inlet:F0} K" : "—";
        _moduleValues["outlet"].Text = m.Flow > 0 ? $"{m.Outlet:F0} K" : "—";
        _moduleValues["outlet"].FontColorOverride = Warm;
        _moduleValues["return"].Text = $"{m.ReturnTemperature:F0} K";
        _moduleValues["cooling"].Text = Power(m.Cooling);
        _moduleValues["flow-rate"].Text = $"{m.Flow:F1} {T("rate")}";
        _moduleValues["flow-rate"].FontColorOverride = m.Enabled && m.Flow <= 0 ? Alarm : Cold;
        _moduleValues["pressure-in"].Text = $"{m.InletPressure:F0} {T("kpa")}";
        _moduleValues["pressure-out"].Text = $"{m.OutletPressure:F0} {T("kpa")}";
        _moduleValues["pressure-out"].FontColorOverride = m.Enabled && m.Flow <= 0 && m.OutletPressure >= m.InletPressure ? Warm : Text;
    }

    private sealed class ModuleSelector : ContainerButton
    {
        private readonly StyleBoxFlat _style = new() { BorderThickness = new Thickness(3, 0, 0, 0) };
        private readonly Label _side;
        private readonly Label _output = Caption("");
        private readonly Label _efficiency = Caption("", Cold, StyleClass.LabelSubText);
        private readonly Meter _bar = new() { MinHeight = 5, VerticalAlignment = VAlignment.Center };
        private bool _selected;

        public ModuleSelector(string side)
        {
            StyleBoxOverride = _style;
            MinHeight = 49;
            SetWidth = 206;
            var row = Row(9);
            row.Margin = new Thickness(8, 4);
            row.AddChild(Machine("converter", 0.5f));
            var stats = Column(1);
            stats.HorizontalExpand = true;
            stats.VerticalAlignment = VAlignment.Center;
            var line = Row(4);
            _side = Caption(side);
            _side.HorizontalExpand = true;
            line.AddChild(_side);
            line.AddChild(_output);
            stats.AddChild(line);
            var efficiency = Row(5);
            efficiency.AddChild(_efficiency);
            efficiency.AddChild(_bar);
            stats.AddChild(efficiency);
            row.AddChild(stats);
            AddChild(row);
            OnMouseEntered += _ => _style.BackgroundColor = Rule;
            OnMouseExited += _ => _style.BackgroundColor = _selected ? Steel : Ink;
        }

        public void UpdateReading(ConverterReading? m, bool selected)
        {
            _selected = selected;
            _style.BackgroundColor = IsHovered ? Rule : selected ? Steel : Ink;
            var color = m == null ? Muted : Signal(m.Mode);
            _style.BorderColor = selected ? Cold : Ink;
            _side.FontColorOverride = selected ? Cold : Muted;
            _output.FontColorOverride = color;
            _output.Text = m == null ? "—" : $"{m.Delivered:F1} {T("mw")}";
            _efficiency.Visible = _bar.Visible = m != null;
            if (m == null)
                return;
            _efficiency.Text = $"{T("module-efficiency")} {m.Efficiency:P1}";
            _bar.Set(m.Efficiency, Cold);
        }
    }
}
