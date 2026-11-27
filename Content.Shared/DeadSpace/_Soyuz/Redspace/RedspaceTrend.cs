// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

[Serializable, NetSerializable]
public enum RedspaceTrend : byte
{
    Stable,
    Rising,
    Falling,
}

/// <summary>
/// Result of the trend forecast: direction and rate in level points per minute.
/// </summary>
public readonly record struct RedspaceForecast(RedspaceTrend Trend, float SlopePerMinute);
