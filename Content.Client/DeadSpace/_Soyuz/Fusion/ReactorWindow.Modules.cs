// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using System.Numerics;
using Content.Client.Stylesheets;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.DeadSpace._Soyuz.Fusion;

internal sealed partial class ReactorWindow
{
    private readonly Button[] _modules = new Button[4];
    private readonly Label _moduleStatus = Caption("", Text, StyleClass.LabelSubHeading);
    private readonly Button _toggle = new() { MinWidth = 128 };
    private readonly BoxContainer _moduleDetails = Column(3);
    private readonly Dictionary<string, Label> _moduleValues = new();
    private readonly Slider _valve = Dial(Color.FromHex("#387DA0"));
    private readonly Label _opening = Caption("", Cold);
    private int _selected;
    private int _valveSlot;
    private NetEntity _valveTarget;

    private Control BuildModules()
    {
        var row = Row(14);
        var map = Column(5);
        map.Align = BoxContainer.AlignMode.Center;
        for (var i = 0; i < _modules.Length; i++)
        {
            var slot = i;
            var button = new Button { MinSize = new Vector2(115, 36), HorizontalAlignment = HAlignment.Center };
            button.OnPressed += _ =>
            {
                _selected = slot;
                ShowModule();
            };
            _modules[i] = button;
        }
        var center = Row(8);
        center.AddChild(_modules[3]);
        center.AddChild(Machine("core", 0.55f));
        center.AddChild(_modules[1]);
        map.AddChild(_modules[0]);
        map.AddChild(center);
        map.AddChild(_modules[2]);
        map.AddChild(Divider());
        var valve = Row();
        valve.AddChild(Icon("coolant"));
        valve.AddChild(Caption(T("valve")));
        valve.AddChild(_valve);
        _opening.MinWidth = 45;
        valve.AddChild(_opening);
        _valve.OnGrabbed += _ =>
        {
            _valveSlot = _selected;
            _valveTarget = Data.Target;
        };
        _valve.OnValueChanged += slider => _opening.Text = $"{slider.Value:F0}%";
        _valve.OnReleased += slider =>
        {
            if (!slider.Disabled && _valveTarget == Data.Target && _valveSlot == _selected)
                Send(FusionCommand.Valve, (int) slider.Value, _selected);
        };
        map.AddChild(valve);
        row.AddChild(Surface(map, Ink));
        var details = Column(4);
        var title = Row();
        title.AddChild(Icon("hull"));
        _moduleStatus.HorizontalExpand = true;
        title.AddChild(_moduleStatus);
        title.AddChild(_toggle);
        _toggle.OnPressed += _ => Send(FusionCommand.Module, _selected);
        details.AddChild(title);
        details.AddChild(Divider());
        foreach (var key in new[] { "module-temp", "delivered-max", "capture", "contact", "coolant", "return", "flow-rate", "cooling" })
            _moduleValues[key] = Reading(_moduleDetails, key);
        details.AddChild(_moduleDetails);
        var panel = Surface(details, Steel);
        panel.HorizontalExpand = true;
        row.AddChild(panel);
        return row;
    }

    private void ShowModule()
    {
        for (var i = 0; i < _modules.Length; i++)
        {
            var module = Data.Modules[i];
            var button = _modules[i];
            var value = module == null ? "-" : $"{module.Delivered:F1}";
            button.Text = $"{T("side-" + i)}   {value} {T("mw")}";
            button.ToolTip = module == null ? T("not-installed") : NameOf(module.Mode);
            button.Pressed = i == _selected;
            if (module?.Mode >= FusionMode.Warning)
                button.AddStyleClass(StyleClass.Negative);
            else
                button.RemoveStyleClass(StyleClass.Negative);
        }
        var m = Data.Modules[_selected];
        _valve.Disabled = m == null;
        if (!_valve.Grabbed)
        {
            _valve.SetValueWithoutEvent(m?.Valve ?? 0);
            _opening.Text = m == null ? "-" : $"{m.Valve}%";
        }
        _toggle.Visible = _moduleDetails.Visible = m != null;
        _moduleStatus.FontColorOverride = m == null ? Muted : Signal(m.Mode);
        _moduleStatus.Text = T("side-" + _selected) + "   " + (m == null ? T("not-installed") : NameOf(m.Mode));
        if (m == null)
            return;

        var tripped = m.Mode == FusionMode.Trip;
        SetAction(_toggle, m.Enabled && !tripped, tripped ? "reset" : null);
        _toggle.Disabled = Data.Scram || tripped && m.Temperature >= 4500;
        _toggle.ToolTip = tripped ? T("reset-tip") : null;
        _moduleValues["module-temp"].Text = $"{m.Temperature:F0} K / {m.Integrity:P0}";
        _moduleValues["delivered-max"].Text = $"{m.Delivered:F1} / {Power(m.Offered)}";
        _moduleValues["capture"].Text = Power(m.Absorbed);
        _moduleValues["contact"].Text = Power(m.Contact);
        _moduleValues["coolant"].Text = m.Flow > 0 ? $"{m.Inlet:F0} / {m.Outlet:F0} K" : "-";
        _moduleValues["return"].Text = $"{m.ReturnTemperature:F0} K";
        _moduleValues["cooling"].Text = Power(m.Cooling);
        _moduleValues["flow-rate"].Text = $"{m.Flow:F1} {T("rate")}";
        _moduleValues["flow-rate"].FontColorOverride = m.Flow <= 0 ? Alarm : Cold;
    }
}
