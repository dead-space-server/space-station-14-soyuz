// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.Client.DeadSpace._Soyuz.Redspace.UI;

/// <summary>
/// Line chart of the redspace level with state bands and event markers (vertical line + dot, tooltip on hover).
/// </summary>
public sealed class RedspaceGraphControl : Control
{
    [Dependency] private readonly IUserInterfaceManager _ui = default!;
    [Dependency] private readonly ILocalizationManager _loc = default!;

    private static readonly Color BackgroundColor = new(0.07f, 0.07f, 0.09f, 1f);
    private static readonly Color BorderColor = new(0.35f, 0.35f, 0.4f, 1f);

    private const float Padding = 4f;
    private const float HoverRadius = 8f;

    private IReadOnlyList<RedspaceHistoryPoint> _points = Array.Empty<RedspaceHistoryPoint>();
    private TimeSpan _window = TimeSpan.FromMinutes(15);
    private float _unstableFrom = 30f;
    private float _criticalFrom = 60f;
    private float _breachFrom = 85f;

    private readonly Color[] _stateColors =
    {
        Color.FromHex("#4CAF50"),
        Color.FromHex("#FFC107"),
        Color.FromHex("#FF5722"),
        Color.FromHex("#7A1FA2"),
    };

    public TimeSpan Now;

    public RedspaceGraphControl()
    {
        IoCManager.InjectDependencies(this);
        MinSize = new Vector2(240, 120);
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Pass;
        TooltipDelay = 0.1f;
        TooltipSupplier = SupplyTooltip;
    }

    public void SetData(IReadOnlyList<RedspaceHistoryPoint> points, TimeSpan window, RedspaceThresholdsPrototype? thresholds)
    {
        _points = points;
        _window = window;

        if (thresholds == null)
            return;

        _unstableFrom = thresholds.UnstableFrom;
        _criticalFrom = thresholds.CriticalFrom;
        _breachFrom = thresholds.BreachFrom;

        foreach (var state in Enum.GetValues<RedspaceState>())
        {
            if (thresholds.States.TryGetValue(state, out var info))
                _stateColors[(int) state] = info.Color;
        }
    }

    #region Layout

    private UIBox2 GetPlot()
    {
        var pad = Padding * UIScale;
        return new UIBox2(pad, pad, PixelWidth - pad, PixelHeight - pad);
    }

    private static float LevelToY(UIBox2 plot, float level)
    {
        return plot.Bottom - Math.Clamp(level, RedspaceMath.MinLevel, RedspaceMath.MaxLevel) / RedspaceMath.MaxLevel * plot.Height;
    }

    private float TimeToX(UIBox2 plot, TimeSpan time)
    {
        var start = Now - _window;
        var t = (float) ((time - start).TotalSeconds / _window.TotalSeconds);
        return plot.Left + t * plot.Width;
    }

    private Color ColorForLevel(float level)
    {
        if (level >= _breachFrom)
            return _stateColors[(int) RedspaceState.Breach];
        if (level >= _criticalFrom)
            return _stateColors[(int) RedspaceState.Critical];
        if (level >= _unstableFrom)
            return _stateColors[(int) RedspaceState.Unstable];
        return _stateColors[(int) RedspaceState.Stable];
    }

    private static Color MarkerColor(RedspaceMarkerKind kind)
    {
        return kind switch
        {
            RedspaceMarkerKind.Event => Color.FromHex("#FF9800"),
            RedspaceMarkerKind.Threshold => Color.FromHex("#E91E63"),
            RedspaceMarkerKind.Admin => Color.FromHex("#40C4FF"),
            RedspaceMarkerKind.AbilityGained => Color.FromHex("#8BC34A"),
            RedspaceMarkerKind.AbilityLost => Color.FromHex("#9E9E9E"),
            RedspaceMarkerKind.Demon => Color.FromHex("#B388FF"),
            _ => Color.White,
        };
    }

    #endregion

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var scale = UIScale;
        var plot = GetPlot();
        var full = UIBox2.FromDimensions(Vector2.Zero, new Vector2(PixelWidth, PixelHeight));
        var windowStart = Now - _window;

        handle.DrawRect(full, BackgroundColor);

        DrawBand(handle, plot, RedspaceMath.MinLevel, _unstableFrom, RedspaceState.Stable);
        DrawBand(handle, plot, _unstableFrom, _criticalFrom, RedspaceState.Unstable);
        DrawBand(handle, plot, _criticalFrom, _breachFrom, RedspaceState.Critical);
        DrawBand(handle, plot, _breachFrom, RedspaceMath.MaxLevel, RedspaceState.Breach);

        Vector2? prev = null;
        var lastLevel = 0f;

        foreach (var point in _points)
        {
            var x = Math.Clamp(TimeToX(plot, point.Time), plot.Left, plot.Right);
            var cur = new Vector2(x, LevelToY(plot, point.Level));

            if (point.Time >= windowStart && prev != null)
                DrawSegment(handle, prev.Value, cur, ColorForLevel(point.Level), scale);

            prev = cur;
            lastLevel = point.Level;
        }

        if (prev != null)
        {
            var end = new Vector2(Math.Clamp(TimeToX(plot, Now), plot.Left, plot.Right), prev.Value.Y);
            DrawSegment(handle, prev.Value, end, ColorForLevel(lastLevel), scale);
        }

        foreach (var (x, y, point) in EnumerateMarkers(plot))
        {
            var color = MarkerColor(point.Tags[0].Kind);
            handle.DrawLine(new Vector2(x, plot.Top), new Vector2(x, plot.Bottom), color.WithAlpha(0.35f));
            handle.DrawCircle(new Vector2(x, y), 3f * scale, color);
        }

        handle.DrawRect(full, BorderColor, false);
    }

    private void DrawBand(DrawingHandleScreen handle, UIBox2 plot, float from, float to, RedspaceState state)
    {
        var color = _stateColors[(int) state];
        var top = LevelToY(plot, to);
        var bottom = LevelToY(plot, from);

        handle.DrawRect(new UIBox2(plot.Left, top, plot.Right, bottom), color.WithAlpha(0.10f));

        if (to < RedspaceMath.MaxLevel)
            handle.DrawLine(new Vector2(plot.Left, top), new Vector2(plot.Right, top), color.WithAlpha(0.4f));
    }

    private static void DrawSegment(DrawingHandleScreen handle, Vector2 from, Vector2 to, Color color, float scale)
    {
        var offset = new Vector2(0f, scale);
        handle.DrawLine(from, to, color);
        handle.DrawLine(from + offset, to + offset, color);
    }

    private IEnumerable<(float X, float Y, RedspaceHistoryPoint Point)> EnumerateMarkers(UIBox2 plot)
    {
        var windowStart = Now - _window;

        foreach (var point in _points)
        {
            if (point.Tags.Count == 0 || point.Time < windowStart || point.Time > Now)
                continue;

            yield return (TimeToX(plot, point.Time), LevelToY(plot, point.Level), point);
        }
    }

    #region Tooltip

    private Control? SupplyTooltip(Control sender)
    {
        var mouse = (_ui.MousePositionScaled.Position - GlobalPosition) * UIScale;
        var plot = GetPlot();
        var radius = HoverRadius * UIScale;

        RedspaceHistoryPoint? best = null;
        var bestDistance = radius;

        foreach (var (x, _, point) in EnumerateMarkers(plot))
        {
            var distance = MathF.Abs(x - mouse.X);
            if (distance > bestDistance)
                continue;

            bestDistance = distance;
            best = point;
        }

        if (best == null)
            return null;

        var panel = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = new Color(0.1f, 0.1f, 0.12f, 0.95f),
                BorderColor = BorderColor,
                BorderThickness = new Thickness(1),
            },
        };
        panel.AddChild(new Label
        {
            Text = BuildTooltipText(best),
            Margin = new Thickness(6, 4),
        });

        return panel;
    }

    private string BuildTooltipText(RedspaceHistoryPoint point)
    {
        var ago = Now - point.Time;
        if (ago < TimeSpan.Zero)
            ago = TimeSpan.Zero;

        var totalSeconds = (int) ago.TotalSeconds;
        var agoText = totalSeconds < 60
            ? Loc.GetString("redspace-monitor-ago-seconds", ("seconds", totalSeconds))
            : Loc.GetString("redspace-monitor-ago-minutes", ("minutes", totalSeconds / 60), ("seconds", totalSeconds % 60));

        var lines = new List<string>();
        foreach (var tag in point.Tags)
        {
            var detail = tag.Detail == null ? string.Empty : RedspaceLoc.Resolve(_loc, tag.Detail);
            var text = RedspaceLoc.Resolve(_loc, tag.Text, ("detail", detail));
            lines.Add(Loc.GetString("redspace-monitor-tooltip-line", ("ago", agoText), ("text", text)));
        }

        return string.Join('\n', lines);
    }

    #endregion
}
