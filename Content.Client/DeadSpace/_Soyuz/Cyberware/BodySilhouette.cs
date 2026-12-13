// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

/// <summary>Силуэт тела по центру окна капсулы с лёгкой сеткой.</summary>
public sealed class BodySilhouette : Control
{
    private static readonly Color Body = new(0.85f, 0.25f, 0.27f, 0.34f);
    private static readonly Color Outline = new(1f, 0.55f, 0.45f, 0.75f);
    private static readonly Color Core = new(1f, 0.5f, 0.35f, 0.5f);
    private static readonly Color Glow = new(0.9f, 0.2f, 0.2f, 0.08f);
    private static readonly Color Scan = new(1f, 0.4f, 0.3f, 0.07f);

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var width = (float) PixelSize.X;
        var height = (float) PixelSize.Y;
        var h = MathF.Min(height * 0.92f, width * 1.9f);
        var cx = width / 2f;
        var top = (height - h) / 2f;

        handle.DrawCircle(new Vector2(cx, top + 0.45f * h), 0.34f * h, Glow);

        for (var y = 6f; y < height; y += 9f)
        {
            handle.DrawLine(new Vector2(0f, y), new Vector2(width, y), Scan);
        }

        handle.DrawCircle(new Vector2(cx, top + 0.07f * h), 0.05f * h, Body);
        Part(handle, cx - 0.017f * h, top + 0.12f * h, cx + 0.017f * h, top + 0.16f * h);
        Part(handle, cx - 0.115f * h, top + 0.16f * h, cx + 0.115f * h, top + 0.36f * h);
        Part(handle, cx - 0.085f * h, top + 0.36f * h, cx + 0.085f * h, top + 0.53f * h);
        Part(handle, cx - 0.175f * h, top + 0.17f * h, cx - 0.125f * h, top + 0.5f * h);
        Part(handle, cx + 0.125f * h, top + 0.17f * h, cx + 0.175f * h, top + 0.5f * h);
        Part(handle, cx - 0.09f * h, top + 0.53f * h, cx - 0.01f * h, top + 0.97f * h);
        Part(handle, cx + 0.01f * h, top + 0.53f * h, cx + 0.09f * h, top + 0.97f * h);
        handle.DrawCircle(new Vector2(cx - 0.15f * h, top + 0.53f * h), 0.025f * h, Body);
        handle.DrawCircle(new Vector2(cx + 0.15f * h, top + 0.53f * h), 0.025f * h, Body);

        handle.DrawRect(new UIBox2(new Vector2(cx - 0.03f * h, top + 0.2f * h), new Vector2(cx + 0.03f * h, top + 0.42f * h)), Core);
    }

    private static void Part(DrawingHandleScreen handle, float x1, float y1, float x2, float y2)
    {
        var box = new UIBox2(new Vector2(x1, y1), new Vector2(x2, y2));
        handle.DrawRect(box, Body);
        handle.DrawRect(box, Outline, false);
    }
}
