// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Pure math of the redspace system, kept separate so it can be unit tested.
/// </summary>
public static class RedspaceMath
{
    public const float MinLevel = 0f;
    public const float MaxLevel = 100f;

    public static float Clamp(float level)
    {
        return Math.Clamp(level, MinLevel, MaxLevel);
    }

    /// <summary>
    /// NetRate = BaseGrowth - BaseDecay (only without growth factors) + SumModifiers.
    /// </summary>
    public static float ComputeNetRate(float baseGrowth, float baseDecay, float modifierSum, bool hasGrowthFactor)
    {
        return baseGrowth - (hasGrowthFactor ? 0f : baseDecay) + modifierSum;
    }

    public static float Advance(float level, float netRatePerMinute, float deltaSeconds)
    {
        return Clamp(level + netRatePerMinute * deltaSeconds / 60f);
    }

    /// <summary>
    /// Least squares linear regression over points inside [now - window, now].
    /// </summary>
    public static RedspaceForecast ComputeForecast(
        IReadOnlyList<RedspaceHistoryPoint> points,
        TimeSpan now,
        TimeSpan window,
        float epsilonPerMinute,
        int minPoints)
    {
        var from = now - window;
        var count = 0;
        double sumX = 0, sumY = 0;

        foreach (var p in points)
        {
            if (p.Time < from || p.Time > now)
                continue;

            sumX += (p.Time - from).TotalMinutes;
            sumY += p.Level;
            count++;
        }

        if (count < Math.Max(2, minPoints))
            return new RedspaceForecast(RedspaceTrend.Stable, 0f);

        var meanX = sumX / count;
        var meanY = sumY / count;
        double sxy = 0, sxx = 0;

        foreach (var p in points)
        {
            if (p.Time < from || p.Time > now)
                continue;

            var dx = (p.Time - from).TotalMinutes - meanX;
            sxy += dx * (p.Level - meanY);
            sxx += dx * dx;
        }

        if (sxx < 1e-9)
            return new RedspaceForecast(RedspaceTrend.Stable, 0f);

        var slope = MathF.Round((float) (sxy / sxx), 2);
        var trend = Math.Abs(slope) < epsilonPerMinute
            ? RedspaceTrend.Stable
            : slope > 0f ? RedspaceTrend.Rising : RedspaceTrend.Falling;

        return new RedspaceForecast(trend, slope);
    }
}
