// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// State of the redspace monitor PDA program. Points are a delta unless <see cref="IsFull"/> is set;
/// the client merges them by timestamp (a point with the same Time replaces the old one).
/// </summary>
[Serializable, NetSerializable]
public sealed class RedspaceMonitorUiState : BoundUserInterfaceState
{
    public const string FallbackThresholds = "SoyuzRedspaceThresholdsDefault";

    public readonly bool HasAccess;
    public readonly bool HasData;
    public readonly bool IsFull;
    public readonly TimeSpan ServerTime;
    public readonly TimeSpan ChartWindow;
    public readonly float Level;
    public readonly RedspaceState State;
    public readonly ProtoId<RedspaceThresholdsPrototype> Thresholds;
    public readonly RedspaceTrend Trend;
    public readonly float SlopePerMinute;
    public readonly float NetRatePerMinute;
    public readonly List<RedspaceHistoryPoint> Points;

    public RedspaceMonitorUiState(
        bool hasAccess,
        bool hasData,
        bool isFull,
        TimeSpan serverTime,
        TimeSpan chartWindow,
        float level,
        RedspaceState state,
        ProtoId<RedspaceThresholdsPrototype> thresholds,
        RedspaceTrend trend,
        float slopePerMinute,
        float netRatePerMinute,
        List<RedspaceHistoryPoint> points)
    {
        HasAccess = hasAccess;
        HasData = hasData;
        IsFull = isFull;
        ServerTime = serverTime;
        ChartWindow = chartWindow;
        Level = level;
        State = state;
        Thresholds = thresholds;
        Trend = trend;
        SlopePerMinute = slopePerMinute;
        NetRatePerMinute = netRatePerMinute;
        Points = points;
    }

    public static RedspaceMonitorUiState Denied(TimeSpan serverTime, TimeSpan window)
    {
        return new RedspaceMonitorUiState(false, false, true, serverTime, window, 0f, RedspaceState.Stable,
            FallbackThresholds, RedspaceTrend.Stable, 0f, 0f, new List<RedspaceHistoryPoint>());
    }

    public static RedspaceMonitorUiState NoSignal(TimeSpan serverTime, TimeSpan window)
    {
        return new RedspaceMonitorUiState(true, false, true, serverTime, window, 0f, RedspaceState.Stable,
            FallbackThresholds, RedspaceTrend.Stable, 0f, 0f, new List<RedspaceHistoryPoint>());
    }
}
