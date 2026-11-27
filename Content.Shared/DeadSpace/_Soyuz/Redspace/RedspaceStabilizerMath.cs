// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Pure math of stabilizers, kept separate so it can be unit tested.
/// </summary>
public static class RedspaceStabilizerMath
{
    /// <summary>
    /// 1 up to maxInputLevel, then linear falloff to minEfficiency at overloadThreshold, constant afterwards.
    /// </summary>
    public static float ComputeEfficiency(float level, float maxInputLevel, float overloadThreshold, float minEfficiency)
    {
        if (level <= maxInputLevel)
            return 1f;

        if (overloadThreshold <= maxInputLevel)
            return minEfficiency;

        var t = Math.Clamp((level - maxInputLevel) / (overloadThreshold - maxInputLevel), 0f, 1f);
        return 1f + (minEfficiency - 1f) * t;
    }
}
