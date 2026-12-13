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
    private readonly Label _supply = Caption("", Muted);
    private readonly Label _message = Caption("");
    private readonly Label _limit = Caption("", Muted);
    private readonly Label _steam = Caption("", Text, StyleClass.LabelHeading);
    private readonly Label _production = Caption("", Cold, StyleClass.LabelHeading);
    private readonly Label _inlet = Caption("", Muted);
    private readonly Button _switch = new() { MinWidth = 128, MinHeight = 34, VerticalAlignment = VAlignment.Center };
    private readonly Meter _meter = new();
    private readonly Label _port = Caption("", Muted);
    private readonly Label _pressure = Caption("", Text, StyleClass.LabelMonospaceText);

    public SeparatorWindow(Action<FusionControlMessage> send)
        : base("separator", new Vector2(472, 336), send)
    {
        var header = Row(14);
        header.AddChild(Machine("separator", 1));
        var state = Column(1);
        state.HorizontalExpand = true;
        state.AddChild(_mode);
        state.AddChild(_supply);
        header.AddChild(state);
        _switch.OnPressed += _ => Send(FusionCommand.Separator, Data.Running ? 0 : 1);
        header.AddChild(_switch);
        Body.AddChild(Surface(header, Ink));

        var intake = Row(9);
        var steam = Column(2);
        steam.HorizontalExpand = true;
        steam.AddChild(_inlet);
        steam.AddChild(_steam);
        intake.AddChild(Icon("steam"));
        intake.AddChild(steam);
        intake.AddChild(Icon("deuterium"));
        var production = Column(2);
        production.HorizontalExpand = true;
        production.AddChild(Caption(T("product"), Muted));
        production.AddChild(_production);
        intake.AddChild(production);
        Body.AddChild(Surface(intake, Steel));

        var outlets = Column(7);
        var heading = Row();
        var title = Caption(T("outlets"), Text, StyleClass.LabelSubHeading);
        title.HorizontalExpand = true;
        heading.AddChild(title);
        heading.AddChild(_limit);
        outlets.AddChild(heading);
        outlets.AddChild(Divider());
        var line = Row();
        line.AddChild(Icon("deuterium"));
        line.AddChild(Caption(T("deuterium"), Cold));
        _port.HorizontalExpand = true;
        line.AddChild(_port);
        line.AddChild(_pressure);
        outlets.AddChild(line);
        outlets.AddChild(_meter);
        var section = Surface(outlets, Steel, 12, 9);
        section.VerticalExpand = true;
        Body.AddChild(section);
        Body.AddChild(_message);
    }

    private static string Port(Angle rotation, Direction port) =>
        T((port.ToAngle() + rotation).GetCardinalDir().ToString().ToLowerInvariant());

    internal override void Display(FusionUiState s, Angle rotation)
    {
        Data = s;
        var mode = s.Connected ? s.Mode : FusionMode.Off;
        _mode.Text = NameOf(mode);
        _mode.FontColorOverride = Signal(mode);
        _supply.Text = $"{T("hv")}   {s.Load * 1000:F0} {T("kw")}";
        _switch.Disabled = !s.Connected;
        SetAction(_switch, s.Running);

        _inlet.Text = $"{T("vapor")} ({Port(rotation, Direction.West)})";
        _steam.Text = Moles(s.IntakeD);
        _production.Text = $"{s.Deuterium:F2} {T("rate")}";
        _limit.Text = $"{T("limit")} {s.PressureLimit:F0} {T("kpa")}";
        _port.Text = Port(rotation, Direction.East);
        var ratio = s.PressureLimit > 0 ? s.OutputPressure / s.PressureLimit : 0;
        _pressure.Text = $"{s.OutputPressure:F0} {T("kpa")}";
        _pressure.FontColorOverride = ratio >= 0.95f ? Alarm : Text;
        _meter.Set(ratio, ratio >= 0.95f ? Alarm : Cold);

        var hint = !s.Connected ? "anchor" : s.Running && !s.Powered ? "blackout" :
            s.OutputPressure >= s.PressureLimit - 0.1f ? "drain-product" :
            s.IntakeD <= 0 ? "steam" : !s.Running ? "ready" :
            s.Deuterium <= 0 ? "blocked" : "separating";
        _message.Text = T(hint);
        _message.FontColorOverride = hint switch { "ready" => Muted, "separating" => Good, _ => Warm };
    }
}
