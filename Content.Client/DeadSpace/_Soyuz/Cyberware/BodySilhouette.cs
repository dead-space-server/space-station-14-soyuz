// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

/// <summary>Силуэт тела по центру окна капсулы.</summary>
public sealed class BodySilhouette : Control
{
    private static readonly Color Body = new(0.85f, 0.25f, 0.27f, 0.42f);
    private static readonly Color Core = new(0.95f, 0.45f, 0.35f, 0.55f);

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var width = (float) PixelSize.X;
        var height = (float) PixelSize.Y;
        var h = MathF.Min(height * 0.92f, width * 1.9f);
        var cx = width / 2f;
        var top = (height - h) / 2f;

        handle.DrawCircle(new Vector2(cx, top + 0.07f * h), 0.05f * h, Body);
        Rect(handle, cx - 0.017f * h, top + 0.12f * h, cx + 0.017f * h, top + 0.16f * h, Body);
        Rect(handle, cx - 0.115f * h, top + 0.16f * h, cx + 0.115f * h, top + 0.36f * h, Body);
        Rect(handle, cx - 0.085f * h, top + 0.36f * h, cx + 0.085f * h, top + 0.53f * h, Body);
        Rect(handle, cx - 0.03f * h, top + 0.2f * h, cx + 0.03f * h, top + 0.42f * h, Core);

        Rect(handle, cx - 0.175f * h, top + 0.17f * h, cx - 0.125f * h, top + 0.5f * h, Body);
        Rect(handle, cx + 0.125f * h, top + 0.17f * h, cx + 0.175f * h, top + 0.5f * h, Body);
        handle.DrawCircle(new Vector2(cx - 0.15f * h, top + 0.53f * h), 0.025f * h, Body);
        handle.DrawCircle(new Vector2(cx + 0.15f * h, top + 0.53f * h), 0.025f * h, Body);

        Rect(handle, cx - 0.09f * h, top + 0.53f * h, cx - 0.01f * h, top + 0.97f * h, Body);
        Rect(handle, cx + 0.01f * h, top + 0.53f * h, cx + 0.09f * h, top + 0.97f * h, Body);
    }

    private static void Rect(DrawingHandleScreen handle, float x1, float y1, float x2, float y2, Color color)
    {
        handle.DrawRect(new UIBox2(new Vector2(x1, y1), new Vector2(x2, y2)), color);
    }
}
