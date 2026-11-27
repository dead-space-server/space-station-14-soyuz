// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

public enum RedspaceTeleportOutcome : byte
{
    Normal,
    Miss,
    Random,
    Anomaly,
}

/// <summary>
/// Pure math of the interference, kept separate so it can be unit tested.
/// </summary>
public static class RedspaceInterferenceMath
{
    /// <summary>
    /// Maps a roll in [0, 1) to an outcome: miss, then random, then anomaly, otherwise normal.
    /// </summary>
    public static RedspaceTeleportOutcome ChooseTeleportOutcome(RedspaceInterferenceEntry entry, float roll)
    {
        var threshold = MathF.Max(0f, entry.TeleporterMiss);
        if (roll < threshold)
            return RedspaceTeleportOutcome.Miss;

        threshold += MathF.Max(0f, entry.TeleporterRandom);
        if (roll < threshold)
            return RedspaceTeleportOutcome.Random;

        threshold += MathF.Max(0f, entry.TeleporterAnomaly);
        if (roll < threshold)
            return RedspaceTeleportOutcome.Anomaly;

        return RedspaceTeleportOutcome.Normal;
    }
}
