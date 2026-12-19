// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Content.Client.Stylesheets;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.DeadSpace._Soyuz.Fusion;

internal sealed class SeparatorWindow : FusionWindow
{
    private readonly Label _mode = Caption("", null, StyleClass.LabelHeading);
    private readonly Label _steam = Caption("", Text, StyleClass.LabelHeading);
    private readonly Label _production = Caption("", Cold, StyleClass.LabelHeading);
    private readonly Setpoint _rate;
    private readonly Button _switch = new() { MinWidth = 120, MinHeight = 34, VerticalAlignment = VAlignment.Center };

    public SeparatorWindow(Action<FusionControlMessage> send)
        : base("separator", new Vector2(450, 225), send)
    {
        var header = Row();
        header.AddChild(Machine("separator", 1));
        _mode.HorizontalExpand = true;
        header.AddChild(_mode);
        _switch.OnPressed += _ => Send(FusionCommand.Separator, Data.Running ? 0 : 1);
        header.AddChild(_switch);
        Body.AddChild(Surface(header, Ink));

        var readings = Row();
        void AddGas(string icon, string title, Label value)
        {
            var line = Row();
            line.AddChild(Icon(icon));
            var stats = Column(2);
            stats.AddChild(Caption(T(title), Muted));
            stats.AddChild(value);
            line.AddChild(stats);
            var panel = Surface(line, Steel);
            panel.HorizontalExpand = true;
            readings.AddChild(panel);
        }
        AddGas("steam", "vapor", _steam);
        AddGas("deuterium", "deuterium", _production);
        Body.AddChild(readings);
        _rate = new Setpoint("production", value => Send(FusionCommand.Production, value), true);
        Body.AddChild(_rate);
    }

    internal override void Display(FusionUiState s)
    {
        Data = s;
        _rate.Sync(s.Production, s, "rate");
        var mode = s.Connected ? s.Mode : FusionMode.Off;
        _mode.Text = !s.Connected ? T("anchor") : mode != FusionMode.Warning ? NameOf(mode) :
            !s.Powered ? T("blackout") : T("blocked");
        _mode.FontColorOverride = Signal(mode);
        _switch.Disabled = !s.Connected;
        SetAction(_switch, s.Running);
        _steam.Text = Moles(s.IntakeD);
        _production.Text = $"{s.Deuterium:F2} {T("rate")}";
    }
}
