// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System;
using System.Collections.Generic;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using NUnit.Framework;

namespace Content.Tests.DeadSpace._Soyuz.Redspace;

[TestFixture]
[TestOf(typeof(RedspaceMath))]
public sealed class RedspaceForecastTest
{
    private static readonly TimeSpan Now = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(4);

    private static List<RedspaceHistoryPoint> Linear(float start, float slopePerMinute, TimeSpan from, TimeSpan to)
    {
        var list = new List<RedspaceHistoryPoint>();
        for (var t = from; t <= to; t += TimeSpan.FromSeconds(5))
        {
            list.Add(new RedspaceHistoryPoint(t, start + slopePerMinute * (float) (t - from).TotalMinutes));
        }

        return list;
    }

    [Test]
    public void Rising_IsDetected()
    {
        var points = Linear(20f, 0.6f, Now - Window, Now);
        var result = RedspaceMath.ComputeForecast(points, Now, Window, 0.05f, 4);

        Assert.That(result.Trend, Is.EqualTo(RedspaceTrend.Rising));
        Assert.That(result.SlopePerMinute, Is.EqualTo(0.6f).Within(0.01f));
    }

    [Test]
    public void Falling_IsDetected()
    {
        var points = Linear(50f, -1.2f, Now - Window, Now);
        var result = RedspaceMath.ComputeForecast(points, Now, Window, 0.05f, 4);

        Assert.That(result.Trend, Is.EqualTo(RedspaceTrend.Falling));
        Assert.That(result.SlopePerMinute, Is.EqualTo(-1.2f).Within(0.01f));
    }

    [Test]
    public void Flat_IsStable()
    {
        var points = Linear(40f, 0f, Now - Window, Now);
        var result = RedspaceMath.ComputeForecast(points, Now, Window, 0.05f, 4);

        Assert.That(result.Trend, Is.EqualTo(RedspaceTrend.Stable));
    }

    [Test]
    public void SlopeBelowEpsilon_IsStable()
    {
        var points = Linear(40f, 0.02f, Now - Window, Now);
        var result = RedspaceMath.ComputeForecast(points, Now, Window, 0.05f, 4);

        Assert.That(result.Trend, Is.EqualTo(RedspaceTrend.Stable));
    }

    [Test]
    public void TooFewPoints_IsStable()
    {
        var points = new List<RedspaceHistoryPoint>
        {
            new(Now - TimeSpan.FromSeconds(10), 10f),
            new(Now, 90f),
        };
        var result = RedspaceMath.ComputeForecast(points, Now, Window, 0.05f, 4);

        Assert.That(result.Trend, Is.EqualTo(RedspaceTrend.Stable));
        Assert.That(result.SlopePerMinute, Is.EqualTo(0f));
    }

    [Test]
    public void PointsOutsideWindow_AreIgnored()
    {
        var points = Linear(0f, 5f, TimeSpan.FromMinutes(1), Now - Window - TimeSpan.FromSeconds(5));
        points.AddRange(Linear(40f, 0f, Now - Window, Now));

        var result = RedspaceMath.ComputeForecast(points, Now, Window, 0.05f, 4);

        Assert.That(result.Trend, Is.EqualTo(RedspaceTrend.Stable));
    }
}
