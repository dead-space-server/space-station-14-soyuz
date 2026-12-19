// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.Upgrader;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.Upgrader;

/// <summary>
/// Колесо: зелёный сектор это шанс на победу, стрелка сверху неподвижна.
/// </summary>
public sealed class UpgraderWheel : Control
{
    [Dependency] private readonly IGameTiming _timing = default!;

    private const float Turns = 5f;

    private static readonly Color WinColor = Color.FromHex("#2e8b57");
    private static readonly Color LoseColor = Color.FromHex("#7a1f1f");
    private static readonly Color RimColor = Color.FromHex("#d9d9d9");

    private float _chance = 0.5f;
    private bool _spinning;
    private TimeSpan _start;
    private TimeSpan _end;
    private float _final;
    private float _angle;

    public UpgraderWheel()
    {
        IoCManager.InjectDependencies(this);
        MinSize = new Vector2(240, 240);
    }

    public void Set(float chance, bool spinning, TimeSpan start, TimeSpan end, bool won, float roll, UpgraderResult result)
    {
        _chance = chance;
        _spinning = spinning;
        _start = start;
        _end = end;

        var w = chance * 360f;
        var a = won ? w * (0.1f + 0.8f * roll) : w + (360f - w) * (0.05f + 0.9f * roll);
        _final = 360f * Turns - a;

        if (!spinning)
            _angle = result == UpgraderResult.None ? 0f : _final;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (!_spinning)
            return;

        var total = (_end - _start).TotalSeconds;
        var p = total <= 0 ? 1.0 : Math.Clamp((_timing.CurTime - _start).TotalSeconds / total, 0.0, 1.0);
        var ease = 1.0 - Math.Pow(1.0 - p, 3.0);
        _angle = (float) (_final * ease);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var size = new Vector2(PixelSize.X, PixelSize.Y);
        var center = size / 2f;
        var radius = MathF.Min(size.X, size.Y) / 2f - 20f;
        if (radius <= 0)
            return;

        handle.DrawCircle(center, radius, LoseColor);

        var winDeg = _chance * 360f;
        var segments = Math.Max(2, (int) (winDeg / 4f));
        var fan = new Vector2[segments + 2];
        fan[0] = center;
        for (var i = 0; i <= segments; i++)
            fan[i + 1] = Point(center, radius, winDeg * i / segments + _angle);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, fan, WinColor);

        handle.DrawLine(center, Point(center, radius, _angle), RimColor);
        handle.DrawLine(center, Point(center, radius, winDeg + _angle), RimColor);
        handle.DrawCircle(center, radius, RimColor, false);
        handle.DrawCircle(center, 8f, RimColor);

        var pointer = new[]
        {
            new Vector2(center.X, center.Y - radius + 6f),
            new Vector2(center.X - 10f, center.Y - radius - 16f),
            new Vector2(center.X + 10f, center.Y - radius - 16f),
        };
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, pointer, Color.White);
    }

    private static Vector2 Point(Vector2 center, float radius, float degrees)
    {
        var rad = MathF.PI / 180f * degrees;
        return center + new Vector2(MathF.Sin(rad), -MathF.Cos(rad)) * radius;
    }
}
