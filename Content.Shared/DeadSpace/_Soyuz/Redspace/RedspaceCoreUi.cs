// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

[Serializable, NetSerializable]
public enum RedspaceCoreUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum RedspaceCoreVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum RedspaceCoreVisualLayers : byte
{
    Glow,
}

[Serializable, NetSerializable]
public sealed class RedspaceCoreMarker
{
    public readonly long Id;
    public readonly float AgeSeconds;
    public readonly float RoundSeconds;
    public readonly float Level;
    public readonly RedspaceMarkerKind Kind;
    public readonly string Text;
    public readonly string? Detail;

    public RedspaceCoreMarker(long id, float ageSeconds, float roundSeconds, float level, RedspaceMarkerKind kind, string text, string? detail)
    {
        Id = id;
        AgeSeconds = ageSeconds;
        RoundSeconds = roundSeconds;
        Level = level;
        Kind = kind;
        Text = text;
        Detail = detail;
    }
}

/// <summary>
/// Full snapshot for the core interface. History arrays are chronological, ages are seconds before the snapshot.
/// </summary>
[Serializable, NetSerializable]
public sealed class RedspaceCoreUiState : BoundUserInterfaceState
{
    public readonly bool HasScale;
    public readonly float Level;
    public readonly RedspaceState State;
    public readonly ProtoId<RedspaceThresholdsPrototype> Thresholds;
    public readonly RedspaceTrend Trend;
    public readonly float SlopePerMinute;
    public readonly float NetRatePerMinute;
    public readonly float WindowSeconds;
    public readonly float DischargeAmount;
    public readonly float DischargeCooldownRemaining;
    public readonly float DischargeCooldownTotal;
    public readonly float MinLevelToDischarge;
    public readonly float[] Ages;
    public readonly float[] Levels;
    public readonly List<RedspaceCoreMarker> Markers;

    public RedspaceCoreUiState(
        bool hasScale,
        float level,
        RedspaceState state,
        ProtoId<RedspaceThresholdsPrototype> thresholds,
        RedspaceTrend trend,
        float slopePerMinute,
        float netRatePerMinute,
        float windowSeconds,
        float dischargeAmount,
        float dischargeCooldownRemaining,
        float dischargeCooldownTotal,
        float minLevelToDischarge,
        float[] ages,
        float[] levels,
        List<RedspaceCoreMarker> markers)
    {
        HasScale = hasScale;
        Level = level;
        State = state;
        Thresholds = thresholds;
        Trend = trend;
        SlopePerMinute = slopePerMinute;
        NetRatePerMinute = netRatePerMinute;
        WindowSeconds = windowSeconds;
        DischargeAmount = dischargeAmount;
        DischargeCooldownRemaining = dischargeCooldownRemaining;
        DischargeCooldownTotal = dischargeCooldownTotal;
        MinLevelToDischarge = minLevelToDischarge;
        Ages = ages;
        Levels = levels;
        Markers = markers;
    }

    public static RedspaceCoreUiState NoScale()
    {
        return new RedspaceCoreUiState(false, 0f, RedspaceState.Stable, RedspaceMonitorUiState.FallbackThresholds,
            RedspaceTrend.Stable, 0f, 0f, 900f, 0f, 0f, 0f, 0f, Array.Empty<float>(), Array.Empty<float>(), new List<RedspaceCoreMarker>());
    }
}

[Serializable, NetSerializable]
public sealed class RedspaceCoreDischargeMessage : BoundUserInterfaceMessage
{
}
