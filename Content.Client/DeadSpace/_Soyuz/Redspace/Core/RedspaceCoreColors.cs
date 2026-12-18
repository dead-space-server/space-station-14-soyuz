// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Redspace;
using Robust.Shared.Maths;

namespace Content.Client.DeadSpace._Soyuz.Redspace.Core;

/// <summary>
/// Shared palette of the core interface: state colors come from the thresholds prototype.
/// </summary>
public sealed class RedspaceCoreColors
{
    public static readonly Color Background = Color.FromHex("#0A0D14");
    public static readonly Color Panel = Color.FromHex("#10151F");
    public static readonly Color Grid = Color.FromHex("#26324A");

    public float UnstableFrom = 30f;
    public float CriticalFrom = 60f;
    public float BreachFrom = 85f;

    private readonly Color[] _states =
    {
        Color.FromHex("#4CAF50"),
        Color.FromHex("#FFC107"),
        Color.FromHex("#FF5722"),
        Color.FromHex("#7A1FA2"),
    };

    public void Apply(RedspaceThresholdsPrototype? thresholds)
    {
        if (thresholds == null)
            return;

        UnstableFrom = thresholds.UnstableFrom;
        CriticalFrom = thresholds.CriticalFrom;
        BreachFrom = thresholds.BreachFrom;

        foreach (var state in Enum.GetValues<RedspaceState>())
        {
            if (thresholds.States.TryGetValue(state, out var info))
                _states[(int) state] = info.Color;
        }
    }

    public Color ForState(RedspaceState state)
    {
        return _states[(int) state];
    }

    public Color ForLevel(float level)
    {
        if (level >= BreachFrom)
            return _states[(int) RedspaceState.Breach];
        if (level >= CriticalFrom)
            return _states[(int) RedspaceState.Critical];
        if (level >= UnstableFrom)
            return _states[(int) RedspaceState.Unstable];
        return _states[(int) RedspaceState.Stable];
    }

    public static Color ForMarker(RedspaceMarkerKind kind)
    {
        return kind switch
        {
            RedspaceMarkerKind.Event => Color.FromHex("#FF9800"),
            RedspaceMarkerKind.Threshold => Color.FromHex("#E91E63"),
            RedspaceMarkerKind.Admin => Color.FromHex("#40C4FF"),
            RedspaceMarkerKind.AbilityGained => Color.FromHex("#8BC34A"),
            RedspaceMarkerKind.AbilityLost => Color.FromHex("#9E9E9E"),
            RedspaceMarkerKind.Demon => Color.FromHex("#B388FF"),
            RedspaceMarkerKind.Core => Color.FromHex("#FFD54F"),
            _ => Color.White,
        };
    }

    public static Color Lerp(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return new Color(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, a.A + (b.A - a.A) * t);
    }
}
