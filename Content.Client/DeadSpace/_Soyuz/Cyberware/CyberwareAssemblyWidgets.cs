// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using System.Numerics;
using System.Text;
using Content.Client.Stylesheets;
using Content.Shared.DeadSpace._Soyuz.Cyberware;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

/// <summary>Палитра и фигуры в стиле окна хирургии.</summary>
public static class SoyuzCyberwareDraw
{
    public static readonly Color Accent = new(0.78f, 0.27f, 0.27f);
    public static readonly Color Back = new(0.07f, 0.09f, 0.11f);
    public static readonly Color Disc = new(0.14f, 0.16f, 0.19f);
    public static readonly Color Cavity = new(0.22f, 0.07f, 0.08f);
    public static readonly Color Good = new(0.3f, 0.82f, 0.38f);
    public static readonly Color Bad = new(0.86f, 0.24f, 0.2f);
    public static readonly Color Gold = new(0.95f, 0.76f, 0.25f);
    public static readonly Color Copper = new(0.72f, 0.45f, 0.2f);
    public static readonly Color Current = new(1f, 0.88f, 0.4f);
    public static readonly Color Text = new(0.86f, 0.88f, 0.91f);
    public static readonly Color Dim = new(0.6f, 0.64f, 0.68f);

    public static Font SoyuzFont(int size, bool bold = false)
    {
        return IoCManager.Resolve<IResourceCache>().NotoStack(variation: bold ? "Bold" : "Regular", size: size);
    }

    public static float SoyuzMeasure(Font font, string text, float scale)
    {
        var width = 0f;

        foreach (var rune in text.EnumerateRunes())
        {
            if (font.TryGetCharMetrics(rune, scale, out var metrics))
                width += metrics.Advance;
        }

        return width;
    }

    public static void SoyuzRound(DrawingHandleScreen handle, UIBox2 box, float radius, Color fill)
    {
        radius = MathF.Max(0f, MathF.Min(radius, MathF.Min(box.Width, box.Height) / 2f));
        handle.DrawRect(new UIBox2(box.Left + radius, box.Top, box.Right - radius, box.Bottom), fill);
        handle.DrawRect(new UIBox2(box.Left, box.Top + radius, box.Right, box.Bottom - radius), fill);
        handle.DrawCircle(new Vector2(box.Left + radius, box.Top + radius), radius, fill);
        handle.DrawCircle(new Vector2(box.Right - radius, box.Top + radius), radius, fill);
        handle.DrawCircle(new Vector2(box.Left + radius, box.Bottom - radius), radius, fill);
        handle.DrawCircle(new Vector2(box.Right - radius, box.Bottom - radius), radius, fill);
    }

    public static UIBox2 SoyuzShrink(UIBox2 box, float by)
    {
        return new UIBox2(box.Left + by, box.Top + by, box.Right - by, box.Bottom - by);
    }

    /// <summary>Скруглённая панель с цветной кромкой. Цвета должны быть непрозрачными.</summary>
    public static void SoyuzFrame(DrawingHandleScreen handle, UIBox2 box, float radius, float border, Color edge, Color fill)
    {
        SoyuzRound(handle, box, radius, edge);
        SoyuzRound(handle, SoyuzShrink(box, border), radius - border, fill);
    }
}

/// <summary>Фон окна и подложка списка деталей.</summary>
public sealed class SoyuzCyberwarePanel : Control
{
    public Color Edge = SoyuzCyberwareDraw.Accent;
    public Color Fill = SoyuzCyberwareDraw.Back;
    private float _time;

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _time += args.DeltaSeconds;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var scale = UIScale;
        SoyuzCyberwareDraw.SoyuzFrame(handle, new UIBox2(Vector2.Zero, PixelSize), 12f * scale, 2f * scale, Edge, Fill);

        float width = PixelSize.X;
        float height = PixelSize.Y;
        var grid = Color.White.WithAlpha(0.025f);

        for (var x = 24f * scale; x < width; x += 24f * scale)
        {
            handle.DrawLine(new Vector2(x, 3f), new Vector2(x, height - 3f), grid);
        }

        for (var y = 24f * scale; y < height; y += 24f * scale)
        {
            handle.DrawLine(new Vector2(3f, y), new Vector2(width - 3f, y), grid);
        }

        // Полоса сканера медленно идёт сверху вниз.
        var scan = _time * 0.12f % 1f * height;
        handle.DrawRect(new UIBox2(4f, scan, width - 4f, MathF.Min(height - 4f, scan + 3f * scale)), Edge.WithAlpha(0.12f));
    }
}

/// <summary>Кнопка-капсула с цветным кольцом.</summary>
public sealed class SoyuzCyberwareRoundButton : Control
{
    private readonly Font _font = SoyuzCyberwareDraw.SoyuzFont(11, true);
    private bool _hover;

    public string Text = string.Empty;
    public Color Ring = SoyuzCyberwareDraw.Dim;
    public bool Disabled;
    public event Action? Pressed;

    public SoyuzCyberwareRoundButton()
    {
        MinHeight = 32;
        HorizontalExpand = true;
        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var box = new UIBox2(Vector2.Zero, PixelSize);
        var ring = Disabled ? SoyuzCyberwareDraw.Disc : Ring;
        var fill = Disabled ? SoyuzCyberwareDraw.Back
            : _hover ? Color.InterpolateBetween(SoyuzCyberwareDraw.Disc, Ring, 0.3f)
            : SoyuzCyberwareDraw.Disc;
        SoyuzCyberwareDraw.SoyuzFrame(handle, box, box.Height / 2f, 2f * UIScale, ring, fill);

        var width = SoyuzCyberwareDraw.SoyuzMeasure(_font, Text, UIScale);
        var position = new Vector2((box.Width - width) / 2f, (box.Height - _font.GetLineHeight(UIScale)) / 2f);
        handle.DrawString(_font, position, Text, UIScale, Disabled ? SoyuzCyberwareDraw.Dim.WithAlpha(0.45f) : SoyuzCyberwareDraw.Text);
    }

    protected override void MouseEntered()
    {
        base.MouseEntered();
        _hover = true;
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _hover = false;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (Disabled || args.Function != EngineKeyFunctions.UIClick)
            return;

        args.Handle();
        Pressed?.Invoke();
    }
}

/// <summary>Карточка чипа: миниатюра формы, название, остаток и расход энергии.</summary>
public sealed class SoyuzCyberwareChipCard : Control
{
    private readonly Font _font = SoyuzCyberwareDraw.SoyuzFont(10, true);
    private readonly Font _small = SoyuzCyberwareDraw.SoyuzFont(9);
    private readonly List<Vector2i> _cells;
    private readonly List<Vector2i> _pins;
    private readonly Color _color;
    private bool _hover;

    public string Title = string.Empty;
    public string Info = string.Empty;
    public bool Selected;
    public bool Empty;
    public event Action? Pressed;

    public SoyuzCyberwareChipCard(List<Vector2i> cells, List<Vector2i> pins, Color color)
    {
        _cells = cells;
        _pins = pins;
        _color = color;
        MinHeight = 46;
        HorizontalExpand = true;
        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var scale = UIScale;
        var box = new UIBox2(Vector2.Zero, PixelSize);
        var edge = Selected ? SoyuzCyberwareDraw.Good : _hover ? SoyuzCyberwareDraw.Accent : SoyuzCyberwareDraw.Disc;
        SoyuzCyberwareDraw.SoyuzFrame(handle, box, 10f * scale, 2f * scale, edge, SoyuzCyberwareDraw.Disc);

        var width = 1;
        var height = 1;

        foreach (var cell in _cells)
        {
            width = Math.Max(width, cell.X + 1);
            height = Math.Max(height, cell.Y + 1);
        }

        var area = 36f * scale;
        var size = MathF.Min(14f * scale, area / Math.Max(width, height));
        var origin = new Vector2(6f * scale + (area - width * size) / 2f, (box.Height - height * size) / 2f);
        var alpha = Empty ? 0.3f : 1f;

        foreach (var cell in _cells)
        {
            var start = origin + new Vector2(cell.X, cell.Y) * size;
            var tile = new UIBox2(start, start + new Vector2(size, size));
            SoyuzCyberwareDraw.SoyuzRound(handle, SoyuzCyberwareDraw.SoyuzShrink(tile, 1f), 2f * scale, _color.WithAlpha(alpha * (_pins.Count > 0 ? 0.3f : 1f)));

            foreach (var pin in _pins)
            {
                if (Math.Abs(cell.X - pin.X) + Math.Abs(cell.Y - pin.Y) != 1 || _cells.Contains(pin))
                    continue;

                var center = tile.Center;
                var end = center + new Vector2(pin.X - cell.X, pin.Y - cell.Y) * (size / 2f);
                var half = new Vector2(size * 0.14f, size * 0.14f);
                handle.DrawRect(new UIBox2(Vector2.Min(center, end) - half, Vector2.Max(center, end) + half), _color.WithAlpha(alpha));
            }
        }

        var x = 48f * scale;
        var color = Empty ? SoyuzCyberwareDraw.Dim.WithAlpha(0.5f) : SoyuzCyberwareDraw.Text;
        handle.DrawString(_font, new Vector2(x, 7f * scale), Title, scale, color);
        handle.DrawString(_small, new Vector2(x, box.Height - 6f * scale - _small.GetLineHeight(scale)), Info, scale, SoyuzCyberwareDraw.Dim);
    }

    protected override void MouseEntered()
    {
        base.MouseEntered();
        _hover = true;
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _hover = false;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        args.Handle();
        Pressed?.Invoke();
    }
}

/// <summary>Шкала энергии и шкала качества.</summary>
public sealed class SoyuzCyberwareMeter : Control
{
    private static readonly Color[] Steps =
    {
        new(0.62f, 0.45f, 0.3f), new(0.45f, 0.6f, 0.75f), new(0.3f, 0.82f, 0.38f), new(0.95f, 0.76f, 0.25f)
    };

    private readonly Font _font = SoyuzCyberwareDraw.SoyuzFont(10, true);

    public int Used;
    public int Max;
    public SoyuzCyberwareQuality Quality;
    public string EnergyText = string.Empty;
    public string[] QualityNames = Array.Empty<string>();

    public static Color SoyuzStepColor(SoyuzCyberwareQuality quality)
    {
        return Steps[Math.Clamp((int) quality - 1, 0, Steps.Length - 1)];
    }

    public SoyuzCyberwareMeter()
    {
        MinHeight = 48;
        HorizontalExpand = true;
        RectClipContent = true;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var scale = UIScale;
        float width = PixelSize.X;
        var label = 120f * scale;
        var bar = 18f * scale;

        handle.DrawString(_font, new Vector2(0f, 1f * scale), EnergyText, scale, Used > Max ? SoyuzCyberwareDraw.Bad : SoyuzCyberwareDraw.Text);

        if (Max > 0)
        {
            var step = (width - label) / Max;

            for (var i = 0; i < Max; i++)
            {
                var color = i >= Used ? SoyuzCyberwareDraw.Disc : Used > Max ? SoyuzCyberwareDraw.Bad : SoyuzCyberwareDraw.Current;
                var segment = new UIBox2(label + i * step + scale, 2f * scale, label + (i + 1) * step - scale, bar);
                SoyuzCyberwareDraw.SoyuzRound(handle, segment, 3f * scale, color);
            }
        }

        if (QualityNames.Length != Steps.Length)
            return;

        var part = width / Steps.Length;

        for (var i = 0; i < Steps.Length; i++)
        {
            var lit = (int) Quality > i;
            var box = new UIBox2(i * part + 2f * scale, bar + 6f * scale, (i + 1) * part - 2f * scale, PixelSize.Y);
            SoyuzCyberwareDraw.SoyuzFrame(handle, box, box.Height / 2f, 2f * scale,
                lit ? Steps[i] : SoyuzCyberwareDraw.Disc,
                lit ? Color.InterpolateBetween(SoyuzCyberwareDraw.Back, Steps[i], 0.35f) : SoyuzCyberwareDraw.Back);

            var textWidth = SoyuzCyberwareDraw.SoyuzMeasure(_font, QualityNames[i], scale);
            var position = new Vector2(box.Center.X - textWidth / 2f, box.Center.Y - _font.GetLineHeight(scale) / 2f);
            handle.DrawString(_font, position, QualityNames[i], scale, lit ? SoyuzCyberwareDraw.Text : SoyuzCyberwareDraw.Dim);
        }
    }
}

/// <summary>Кардиограмма в шапке: оживает, когда ядро запитано.</summary>
public sealed class SoyuzCyberwarePulse : Control
{
    public Color Color = SoyuzCyberwareDraw.Accent;
    public bool Alive;
    private float _time;

    public SoyuzCyberwarePulse()
    {
        MinSize = new Vector2(130, 36);
        VerticalAlignment = VAlignment.Center;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _time += args.DeltaSeconds;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var box = new UIBox2(Vector2.Zero, PixelSize);
        SoyuzCyberwareDraw.SoyuzFrame(handle, box, 8f * UIScale, UIScale, SoyuzCyberwareDraw.Disc, Color.Black);

        const int points = 64;
        var previous = Vector2.Zero;

        for (var i = 0; i < points; i++)
        {
            var share = i / (points - 1f);
            var phase = (share * 2f + _time * 0.8f) % 1f;
            var beat = !Alive ? 0f
                : phase is > 0.40f and < 0.45f ? -0.25f
                : phase is >= 0.45f and < 0.50f ? 0.9f
                : phase is >= 0.50f and < 0.56f ? -0.4f
                : phase is > 0.70f and < 0.82f ? 0.18f
                : 0f;
            var point = new Vector2(4f + share * (box.Width - 8f), box.Height * (0.62f - beat * 0.45f));

            if (i > 0)
                handle.DrawLine(previous, point, Color.WithAlpha(0.25f + 0.75f * share));

            previous = point;
        }
    }
}
