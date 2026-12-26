using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.Shared.DeadSpace._Soyuz.Marta;

[CVarDefs]
public sealed class SoyuzMartaMentorCVars : CVars
{
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("soyuz.marta.mentor_enabled", true, CVar.SERVERONLY);

    /// <summary>Просить наставника могут игроки с меньшим числом часов на Союзе</summary>
    public static readonly CVarDef<float> MenteeMaxHours =
        CVarDef.Create("soyuz.marta.mentee_max_hours", 20f, CVar.SERVERONLY);

    /// <summary>Наставником может быть игрок, наигравший не меньше часов на Союзе</summary>
    public static readonly CVarDef<float> MentorMinHours =
        CVarDef.Create("soyuz.marta.mentor_min_hours", 5f, CVar.SERVERONLY);

    public static readonly CVarDef<float> CallCooldown =
        CVarDef.Create("soyuz.marta.call_cooldown", 900f, CVar.SERVERONLY);

    public static readonly CVarDef<float> RequestLifetime =
        CVarDef.Create("soyuz.marta.request_lifetime", 180f, CVar.SERVERONLY);

    public static readonly CVarDef<float> MinSessionSeconds =
        CVarDef.Create("soyuz.marta.min_session_seconds", 300f, CVar.SERVERONLY);

    public static readonly CVarDef<int> RewardCredits =
        CVarDef.Create("soyuz.marta.reward_credits", 25, CVar.SERVERONLY);

    public static readonly CVarDef<int> DailyRewardCap =
        CVarDef.Create("soyuz.marta.daily_reward_cap", 75, CVar.SERVERONLY);

    public static readonly CVarDef<float> PingCooldown =
        CVarDef.Create("soyuz.marta.ping_cooldown", 1.5f, CVar.SERVERONLY);

    public static readonly CVarDef<float> PingMaxDistance =
        CVarDef.Create("soyuz.marta.ping_max_distance", 25f, CVar.SERVERONLY);
}
