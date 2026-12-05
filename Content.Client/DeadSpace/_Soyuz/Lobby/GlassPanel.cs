// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client.DeadSpace._Soyuz.Lobby;

/// <summary>
/// Панель лобби с полупрозрачным стеклом
/// </summary>
public sealed class GlassPanel : PanelContainer
{
    private const int Bands = 24;

    public Color Tint { get; set; } = Color.FromHex("#8a1115");

    /// <summary>Непрозрачность заливки, 0 прозрачно, 1 сплошная</summary>
    public float TintAlpha { get; set; } = 0.3f;

    public Color Accent { get; set; } = Color.FromHex("#a3141a");

    public bool DrawBorder { get; set; }

    public bool BottomLine { get; set; }

    public bool LeftTick { get; set; }

    public float BorderAlpha { get; set; } = 0.85f;

    public float LineAlpha { get; set; } = 0.6f;

    public float TickAlpha { get; set; } = 0.9f;

    /// <summary>Размер среза углов в логических пикселях</summary>
    public float Chamfer { get; set; }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var w = (float) PixelWidth;
        var h = (float) PixelHeight;
        if (w <= 0 || h <= 0)
            return;

        var scale = Size.Y > 0f ? h / Size.Y : 1f;
        var c = Chamfer * scale;
        var rowH = c > 0f ? Math.Max(2f, MathF.Round(2f * scale)) : Math.Max(2f, MathF.Ceiling(h / Bands));

        for (var y = 0f; y < h; y += rowH)
        {
            var rh = Math.Min(rowH, h - y);
            var t = y / h;
            var alpha = Math.Clamp(TintAlpha * (1.2f - 0.4f * t), 0f, 1f);
            var inset = c > 0f ? InsetAt(y + rh / 2f, h, c) : 0f;
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(inset, y), new Vector2(w - inset * 2f, rh)), Tint.WithAlpha(alpha));
        }

        if (DrawBorder)
        {
            var border = Accent.WithAlpha(BorderAlpha);
            if (c > 0f)
            {
                handle.DrawLine(new Vector2(c, 0.5f), new Vector2(w - c, 0.5f), border);
                handle.DrawLine(new Vector2(w - c, 0.5f), new Vector2(w - 0.5f, c), border);
                handle.DrawLine(new Vector2(w - 0.5f, c), new Vector2(w - 0.5f, h - c), border);
                handle.DrawLine(new Vector2(w - 0.5f, h - c), new Vector2(w - c, h - 0.5f), border);
                handle.DrawLine(new Vector2(w - c, h - 0.5f), new Vector2(c, h - 0.5f), border);
                handle.DrawLine(new Vector2(c, h - 0.5f), new Vector2(0.5f, h - c), border);
                handle.DrawLine(new Vector2(0.5f, h - c), new Vector2(0.5f, c), border);
                handle.DrawLine(new Vector2(0.5f, c), new Vector2(c, 0.5f), border);
            }
            else
            {
                handle.DrawRect(UIBox2.FromDimensions(Vector2.Zero, new Vector2(w, h)), border, false);
            }
        }

        if (BottomLine)
            handle.DrawLine(new Vector2(c, h - 0.5f), new Vector2(w - c, h - 0.5f), Accent.WithAlpha(LineAlpha));

        if (LeftTick)
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(0f, c), new Vector2(Math.Max(2f, 2f * scale), h - c * 2f)), Accent.WithAlpha(TickAlpha));
    }

    private static float InsetAt(float y, float h, float c)
    {
        if (y < c)
            return c - y;

        return y > h - c ? y - (h - c) : 0f;
    }
}
