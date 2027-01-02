namespace Content.Shared.DeadSpace._Soyuz.Berserk;

[Serializable, Robust.Shared.Serialization.NetSerializable]
public enum AstraLimiterChoice : byte { None, Manual, Automatic }

public enum AstraLimiterStatus : byte
{
    Locked, NeedHeat, Available, Manual, Automatic, Cooling, Release, Psychosis
}

/// Pure rules shared with the HUD and deterministic tests. All times are seconds.
public static class AstraRules
{
    public const int BloodlustThreshold = 100;
    public const int ReleaseInstability = 15;
    public const double PsychosisDelay = 14.0;
    public const int AutoMinSeconds = 75;
    public const int AutoMaxSeconds = 125;

    // A manual choice can always be withdrawn before the discharge, including after cooling off.
    public static AstraLimiterStatus LimiterStatus(AstraComponent a, bool alive)
    {
        if (a.Blood > 0)
            return AstraLimiterStatus.Psychosis;
        if (a.Mode == 2)
            return AstraLimiterStatus.Cooling;
        if (a.Mode == 3)
            return AstraLimiterStatus.Release;
        if (!alive || !a.Installed || a.Mode != 1 || a.Locked || a.Heat >= 100)
            return AstraLimiterStatus.Locked;
        if (a.Limiter == AstraLimiterChoice.Automatic)
            return AstraLimiterStatus.Automatic;
        if (a.Limiter == AstraLimiterChoice.Manual)
            return AstraLimiterStatus.Manual;
        if (a.Stage >= 5 || a.PsychosisIn > 0)
            return AstraLimiterStatus.Locked;
        return a.Heat >= 50 ? AstraLimiterStatus.Available : AstraLimiterStatus.NeedHeat;
    }

    public static bool CanToggleLimiter(AstraComponent a, bool alive) =>
        LimiterStatus(a, alive) is AstraLimiterStatus.Available or AstraLimiterStatus.Manual;

    public static bool ReleaseTriggersPsychosis(AstraComponent a) =>
        a.Mode == 1 && a.Arm && a.Blood <= 0 && a.PsychosisIn <= 0 &&
        a.Instability + ReleaseInstability >= BloodlustThreshold;

    public static int Stage(int value) => value switch
    {
        >= 85 => 5,
        >= 75 => 4,
        >= 55 => 3,
        >= 25 => 2,
        _ => 1,
    };
    public static int Tier(float rage) => rage switch { < 25 => 0, < 50 => 1, < 75 => 2, < 100 => 3, _ => 4 };
    // External damage only modifies the next scheduled roll. It cannot start a second timer.
    public static float Chance(int stage, float amount) => stage switch
    {
        4 => amount >= 50 ? .20f : amount >= 25 ? .175f : .15f,
        5 => amount >= 30 ? .25f : amount >= 15 ? .225f : .20f,
        _ => 0f,
    };
    public static float VentFactor(int stage) => stage switch { 1 => 1, 2 => .9f, 3 => .8f, _ => 0 };
    public static float Ordinary(float hit, float current, float? threshold) =>
        threshold is { } limit ? Math.Clamp((limit - 1 - current) * 4, 0, hit) : hit;
    public static int Extensions(float rage) => Math.Clamp((int)(rage / 20) - 1, 0, 4);
    public static float Remaining(float seconds, float delta) => Math.Max(0, seconds - delta);
}
