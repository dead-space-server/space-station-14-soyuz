// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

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

    protected void Send(FusionCommand command, int value)
    {
        if (Data.Connected && !Data.Scram)
            _send(new FusionControlMessage(command, value, Data.Target));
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
        if (key is "density" or "delivered" or "available" or "return")
        {
            row.MouseFilter = MouseFilterMode.Stop;
            row.ToolTip = T(key + "-tip");
        }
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
