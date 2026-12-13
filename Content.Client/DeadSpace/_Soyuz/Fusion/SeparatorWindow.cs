// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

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
    private readonly Button _switch = new() { MinWidth = 120, MinHeight = 34, VerticalAlignment = VAlignment.Center };

    public SeparatorWindow(Action<FusionControlMessage> send)
        : base("separator", new Vector2(414, 182), send)
    {
        var header = Row();
        header.AddChild(Machine("separator", 1));
        _mode.HorizontalExpand = true;
        _mode.MouseFilter = MouseFilterMode.Stop;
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
    }

    internal override void Display(FusionUiState s)
    {
        Data = s;
        var mode = s.Connected ? s.Mode : FusionMode.Off;
        _mode.Text = NameOf(mode);
        _mode.FontColorOverride = Signal(mode);
        _mode.ToolTip = !s.Connected ? T("anchor") : mode != FusionMode.Warning ? null :
            !s.Powered ? T("blackout") : s.OutputPressure >= s.PressureLimit - 0.1f ? T("drain-product") :
            s.IntakeD <= 0 ? T("steam") : T("blocked");
        _switch.Disabled = !s.Connected;
        SetAction(_switch, s.Running);
        _steam.Text = Moles(s.IntakeD);
        _production.Text = $"{s.Deuterium:F2} {T("rate")}";
    }
}
