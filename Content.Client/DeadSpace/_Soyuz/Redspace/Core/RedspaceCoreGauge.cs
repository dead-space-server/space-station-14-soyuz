// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.Redspace.Core;

/// <summary>
/// Radial level gauge: colored threshold arcs, animated needle, pulsing core and rotating rings.
/// The numbers are drawn by labels placed over the control.
/// </summary>
public sealed class RedspaceCoreGauge : Control
{
    private const float StartAngle = 135f;
    private const float SweepAngle = 270f;

    private readonly RedspaceCoreColors _colors = new();

    private float _time;
    private float _display;
    private float _target;
    private RedspaceState _state;

    public RedspaceCoreGauge()
    {
        MinSize = new Vector2(300, 300);
    }

    public void SetData(float level, RedspaceState state, RedspaceThresholdsPrototype? thresholds)
    {
        _target = Math.Clamp(level, 0f, 100f);
        _state = state;
        _colors.Apply(thresholds);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        _time += args.DeltaSeconds;
        _display += (_target - _display) * (1f - MathF.Exp(-6f * args.DeltaSeconds));
    }

    private static float Angle(float level)
    {
        return StartAngle + SweepAngle * Math.Clamp(level, 0f, 100f) / 100f;
    }

    private static Vector2 Dir(float degrees)
    {
        var rad = degrees * MathF.PI / 180f;
        return new Vector2(MathF.Cos(rad), MathF.Sin(rad));
    }

    private static void DrawArc(DrawingHandleScreen handle, Vector2 center, float rIn, float rOut, float a0, float a1, Color color)
    {
        var steps = Math.Max(2, (int) (MathF.Abs(a1 - a0) / 2f));
        var vertices = new Vector2[(steps + 1) * 2];

        for (var i = 0; i <= steps; i++)
        {
            var dir = Dir(a0 + (a1 - a0) * i / steps);
            vertices[i * 2] = center + dir * rOut;
            vertices[i * 2 + 1] = center + dir * rIn;
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, vertices, color);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var scale = UIScale;
        var center = new Vector2(PixelWidth, PixelHeight) / 2f;
        var radius = MathF.Min(PixelWidth, PixelHeight) / 2f - 8f * scale;
        var thickness = radius * 0.12f;
        var rOut = radius;
        var rIn = radius - thickness;
        var stateColor = _colors.ForState(_state);

        for (var i = 0; i < 6; i++)
        {
            handle.DrawCircle(center, radius * (1.04f - i * 0.05f), stateColor.WithAlpha(0.03f));
        }

        handle.DrawCircle(center, rIn - 3f * scale, RedspaceCoreColors.Background.WithAlpha(0.92f));

        DrawArc(handle, center, rIn, rOut, Angle(0f), Angle(_colors.UnstableFrom), _colors.ForState(RedspaceState.Stable).WithAlpha(0.28f));
        DrawArc(handle, center, rIn, rOut, Angle(_colors.UnstableFrom), Angle(_colors.CriticalFrom), _colors.ForState(RedspaceState.Unstable).WithAlpha(0.28f));
        DrawArc(handle, center, rIn, rOut, Angle(_colors.CriticalFrom), Angle(_colors.BreachFrom), _colors.ForState(RedspaceState.Critical).WithAlpha(0.28f));
        DrawArc(handle, center, rIn, rOut, Angle(_colors.BreachFrom), Angle(100f), _colors.ForState(RedspaceState.Breach).WithAlpha(0.28f));

        var bands = new (float From, float To, RedspaceState State)[]
        {
            (0f, _colors.UnstableFrom, RedspaceState.Stable),
            (_colors.UnstableFrom, _colors.CriticalFrom, RedspaceState.Unstable),
            (_colors.CriticalFrom, _colors.BreachFrom, RedspaceState.Critical),
            (_colors.BreachFrom, 100f, RedspaceState.Breach),
        };

        foreach (var (from, to, state) in bands)
        {
            if (_display <= from)
                continue;

            var color = _colors.ForState(state);
            DrawArc(handle, center, rIn, rOut, Angle(from), Angle(MathF.Min(to, _display)), color);
            DrawArc(handle, center, rOut, rOut + 3f * scale, Angle(from), Angle(MathF.Min(to, _display)), color.WithAlpha(0.35f));
        }

        for (var v = 0; v <= 100; v += 5)
        {
            var major = v % 10 == 0;
            var dir = Dir(Angle(v));
            var outer = rIn - 4f * scale;
            var inner = outer - (major ? 0.10f : 0.05f) * radius;
            handle.DrawLine(center + dir * inner, center + dir * outer, Color.White.WithAlpha(major ? 0.55f : 0.25f));
        }

        foreach (var mark in new[] { _colors.UnstableFrom, _colors.CriticalFrom, _colors.BreachFrom })
        {
            var dir = Dir(Angle(mark));
            handle.DrawLine(center + dir * (rIn - 2f * scale), center + dir * (rOut + 6f * scale), Color.White.WithAlpha(0.8f));
        }

        var spin = 8f + _display * 0.9f;
        for (var k = 0; k < 40; k++)
        {
            var a = k * 9f + _time * spin;
            DrawArc(handle, center, radius * 0.58f, radius * 0.61f, a, a + 3.5f, stateColor.WithAlpha(0.45f));
        }

        for (var k = 0; k < 24; k++)
        {
            var a = k * 15f - _time * spin * 0.6f;
            DrawArc(handle, center, radius * 0.50f, radius * 0.52f, a, a + 6f, stateColor.WithAlpha(0.3f));
        }

        var pulse = MathF.Sin(_time * (2f + _display * 0.06f));
        var pulseRadius = radius * 0.66f + pulse * radius * 0.012f;
        DrawArc(handle, center, pulseRadius - 1.5f * scale, pulseRadius + 1.5f * scale, 0f, 360f, stateColor.WithAlpha(0.55f + 0.25f * pulse));

        if (_state == RedspaceState.Breach)
            handle.DrawCircle(center, rIn, stateColor.WithAlpha(0.07f * MathF.Abs(MathF.Sin(_time * 6f))));

        var jitter = _state switch
        {
            RedspaceState.Critical => 0.6f,
            RedspaceState.Breach => 1.8f,
            _ => 0f,
        };

        var needleAngle = Angle(_display) + MathF.Sin(_time * 37f) * jitter;
        var needleDir = Dir(needleAngle);
        var side = new Vector2(-needleDir.Y, needleDir.X);
        var tip = center + needleDir * (rIn - 10f * scale);
        var half = 5f * scale;

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, new[] { tip, center + side * half, center - side * half }, Color.White.WithAlpha(0.9f));
        handle.DrawCircle(center, 8f * scale, stateColor);
        handle.DrawCircle(center, 4f * scale, RedspaceCoreColors.Background);
    }
}
