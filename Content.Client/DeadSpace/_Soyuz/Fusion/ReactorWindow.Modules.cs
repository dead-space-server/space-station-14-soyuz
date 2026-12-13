// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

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
        title.AddChild(_toggle);
        _toggle.OnPressed += _ => Send(FusionCommand.Module, _selected);
        details.AddChild(title);
        details.AddChild(Divider());

        var columns = Row(12);
        void AddColumn(string icon, string heading, params string[] readings)
        {
            var group = Column(3);
            group.HorizontalExpand = true;
            var header = Row();
            header.AddChild(Icon(icon));
            header.AddChild(Caption(T(heading), Cold));
            group.AddChild(header);
            foreach (var key in readings)
                _moduleValues[key] = Reading(group, key);
            columns.AddChild(group);
        }

        AddColumn("power", "module-power", "module-temp", "integrity", "delivered", "available", "capture", "contact");
        AddColumn("coolant", "loop", "flow-rate", "inlet", "outlet", "return", "cooling");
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
        _toggle.Visible = _moduleDetails.Visible = m != null;
        _moduleStatus.FontColorOverride = m == null ? Muted : Signal(m.Mode);
        _moduleStatus.Text = T("side-" + _selected) + "   " + (m == null ? T("not-installed") : NameOf(m.Mode));
        if (m == null)
            return;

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
        _moduleValues["flow-rate"].FontColorOverride = m.Flow <= 0 ? Alarm : Cold;
    }

    private sealed class ModuleSelector : ContainerButton
    {
        private readonly StyleBoxFlat _style = new() { BorderThickness = new Thickness(3, 0, 0, 0) };
        private readonly Label _side;
        private readonly Label _output = Caption("");
        private readonly Meter _bar = new() { MinHeight = 5 };
        private bool _selected;

        public ModuleSelector(string side)
        {
            StyleBoxOverride = _style;
            MinHeight = 49;
            SetWidth = 206;
            var row = Row(9);
            row.Margin = new Thickness(8, 4);
            row.AddChild(Machine("converter", 0.5f));
            var stats = Column(4);
            stats.HorizontalExpand = true;
            stats.VerticalAlignment = VAlignment.Center;
            var line = Row(4);
            _side = Caption(side);
            _side.HorizontalExpand = true;
            line.AddChild(_side);
            line.AddChild(_output);
            stats.AddChild(line);
            stats.AddChild(_bar);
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
            _bar.Set((m?.Delivered ?? 0) / 30f, color);
            ToolTip = m == null ? T("not-installed") : NameOf(m.Mode);
        }
    }
}
