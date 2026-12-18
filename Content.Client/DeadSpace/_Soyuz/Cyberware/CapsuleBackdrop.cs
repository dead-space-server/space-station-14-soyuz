// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

/// <summary>Фон окна: вертикальная капсула, в которой стоит пациент, со свечением и сеткой.</summary>
public sealed class SoyuzCapsuleBackdrop : Control
{
    private static readonly Color Glow = new(0.9f, 0.2f, 0.2f, 0.07f);
    private static readonly Color Scan = new(1f, 0.4f, 0.3f, 0.06f);
    private static readonly Color Shell = new(0.16f, 0.07f, 0.08f, 0.9f);
    private static readonly Color Mattress = new(0.28f, 0.1f, 0.11f, 0.9f);
    private static readonly Color Edge = new(0.94f, 0.4f, 0.25f, 0.85f);
    private static readonly Color Light = new(1f, 0.7f, 0.3f, 0.9f);

    /// <summary>Масштаб окна: ограничивает размер капсулы, чтобы она не заезжала на слоты.</summary>
    public float ShellScale = 1f;

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var width = (float) PixelSize.X;
        var height = (float) PixelSize.Y;
        var cx = width / 2f;
        var cy = height / 2f;

        handle.DrawCircle(new Vector2(cx, cy), MathF.Min(width, height) * 0.42f, Glow);

        for (var y = 6f; y < height; y += 9f)
        {
            handle.DrawLine(new Vector2(0f, y), new Vector2(width, y), Scan);
        }

        var bh = MathF.Min(height * 0.94f, 640f * ShellScale);
        var bw = MathF.Min(MathF.Min(bh * 0.4f, 236f * ShellScale), width * 0.96f);
        var left = cx - bw / 2f;
        var top = cy - bh / 2f;

        var shell = new UIBox2(new Vector2(left, top), new Vector2(left + bw, top + bh));
        handle.DrawRect(shell, Shell);
        handle.DrawRect(shell, Edge, false);

        var inner = new UIBox2(new Vector2(left + 14f, top + 14f), new Vector2(left + bw - 14f, top + bh - 14f));
        handle.DrawRect(inner, Mattress);
        handle.DrawRect(inner, Edge, false);

        var plate = new UIBox2(new Vector2(left + bw * 0.3f, top + 4f), new Vector2(left + bw * 0.7f, top + 10f));
        handle.DrawRect(plate, Light);

        for (var i = 0; i < 6; i++)
        {
            var y = top + bh * (0.2f + i * 0.13f);
            handle.DrawRect(new UIBox2(new Vector2(left + 4f, y), new Vector2(left + 8f, y + 14f)), Light);
            handle.DrawRect(new UIBox2(new Vector2(left + bw - 8f, y), new Vector2(left + bw - 4f, y + 14f)), Light);
        }
    }
}
