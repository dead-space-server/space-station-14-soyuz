// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.Redspace.Core;

/// <summary>
/// Level history as a monitor trace: glowing line, phosphor sweep, pulsing leading point and event markers.
/// </summary>
public sealed class RedspaceCoreCardiogram : Control
{
    private const float SweepPeriod = 5f;

    private readonly RedspaceCoreColors _colors = new();

    private float[] _ages = Array.Empty<float>();
    private float[] _levels = Array.Empty<float>();
    private List<RedspaceCoreMarker> _markers = new();
    private float _window = 900f;
    private float _elapsed;
    private float _time;
    private float _level;
    private RedspaceState _state;

    public RedspaceCoreCardiogram()
    {
        MinSize = new Vector2(360, 180);
        RectClipContent = true;
    }

    public void SetData(
        float[] ages,
        float[] levels,
        List<RedspaceCoreMarker> markers,
        float windowSeconds,
        float level,
        RedspaceState state,
        RedspaceThresholdsPrototype? thresholds)
    {
        _ages = ages;
        _levels = levels;
        _markers = markers;
        _window = MathF.Max(1f, windowSeconds);
        _level = level;
        _state = state;
        _elapsed = 0f;
        _colors.Apply(thresholds);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        _time += args.DeltaSeconds;
        _elapsed += args.DeltaSeconds;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var scale = UIScale;
        var pad = 8f * scale;
        var plot = new UIBox2(pad, pad, PixelWidth - pad, PixelHeight - pad);

        handle.DrawRect(new UIBox2(0, 0, PixelWidth, PixelHeight), RedspaceCoreColors.Panel);

        float X(float age) => plot.Left + (1f - (age + _elapsed) / _window) * plot.Width;
        float Y(float level) => plot.Bottom - Math.Clamp(level, 0f, 100f) / 100f * plot.Height;

        var minutes = (int) (_window / 60f);
        for (var m = 0; m <= minutes; m++)
        {
            var x = X(m * 60f - _elapsed);
            if (x >= plot.Left && x <= plot.Right)
                handle.DrawLine(new Vector2(x, plot.Top), new Vector2(x, plot.Bottom), RedspaceCoreColors.Grid.WithAlpha(0.45f));
        }

        foreach (var (mark, state) in new[]
                 {
                     (_colors.UnstableFrom, RedspaceState.Unstable),
                     (_colors.CriticalFrom, RedspaceState.Critical),
                     (_colors.BreachFrom, RedspaceState.Breach),
                 })
        {
            var y = Y(mark);
            for (var x = plot.Left; x < plot.Right; x += 10f * scale)
            {
                handle.DrawLine(new Vector2(x, y), new Vector2(MathF.Min(x + 5f * scale, plot.Right), y), _colors.ForState(state).WithAlpha(0.5f));
            }
        }

        var sweepX = plot.Left + (_time / SweepPeriod % 1f) * plot.Width;
        var trail = plot.Width * 0.22f;

        for (var i = 1; i < _levels.Length; i++)
        {
            var x0 = MathF.Max(plot.Left, X(_ages[i - 1]));
            var x1 = MathF.Max(plot.Left, X(_ages[i]));
            if (x1 <= plot.Left || x1 <= x0)
                continue;

            var p0 = new Vector2(x0, Y(_levels[i - 1]));
            var p1 = new Vector2(x1, Y(_levels[i]));
            var color = _colors.ForLevel(_levels[i]);

            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip,
                new[] { p0, new Vector2(x0, plot.Bottom), p1, new Vector2(x1, plot.Bottom) },
                color.WithAlpha(0.10f));

            var distance = sweepX - (x0 + x1) / 2f;
            if (distance < 0f)
                distance += plot.Width;

            var glow = distance < trail ? 1f - distance / trail : 0f;
            var offset = new Vector2(0f, scale);

            handle.DrawLine(p0, p1, color);
            handle.DrawLine(p0 + offset, p1 + offset, color);

            if (glow > 0f)
            {
                handle.DrawLine(p0, p1, Color.White.WithAlpha(0.75f * glow));
                handle.DrawLine(p0 - offset, p1 - offset, color.WithAlpha(0.6f * glow));
            }
        }

        var stateColor = _colors.ForState(_state);
        const int slices = 24;
        var sliceWidth = trail / slices;
        for (var k = 0; k < slices; k++)
        {
            var right = sweepX - k * sliceWidth;
            if (right - sliceWidth < plot.Left)
                break;

            handle.DrawRect(new UIBox2(right - sliceWidth, plot.Top, right, plot.Bottom), stateColor.WithAlpha(0.10f * (1f - k / (float) slices)));
        }

        handle.DrawLine(new Vector2(sweepX, plot.Top), new Vector2(sweepX, plot.Bottom), stateColor.WithAlpha(0.8f));

        foreach (var marker in _markers)
        {
            if (marker.AgeSeconds + _elapsed > _window)
                continue;

            var x = X(marker.AgeSeconds);
            var y = Y(marker.Level);
            var color = RedspaceCoreColors.ForMarker(marker.Kind);
            var d = 4f * scale;

            handle.DrawLine(new Vector2(x, y), new Vector2(x, plot.Bottom), color.WithAlpha(0.35f));
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip,
                new[] { new Vector2(x, y - d), new Vector2(x - d, y), new Vector2(x + d, y), new Vector2(x, y + d) },
                color);
        }

        var head = new Vector2(X(0f), Y(_level));
        var beat = MathF.Abs(MathF.Sin(_time * (2f + _level * 0.04f) * MathF.PI * 0.5f));
        var ripple = _time * 1.2f % 1f;

        handle.DrawCircle(head, (4f + 3f * beat) * scale, stateColor.WithAlpha(0.35f));
        handle.DrawCircle(head, 3f * scale, Color.White);
        handle.DrawCircle(head, (4f + 16f * ripple) * scale, stateColor.WithAlpha(0.5f * (1f - ripple)), false);

        handle.DrawRect(new UIBox2(0, 0, PixelWidth, PixelHeight), RedspaceCoreColors.Grid, false);
    }
}
