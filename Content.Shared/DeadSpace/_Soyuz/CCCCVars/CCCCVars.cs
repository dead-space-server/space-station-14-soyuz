using Robust.Shared.Configuration;

namespace Content.Shared.DeadSpace._Soyuz.CCCCVars;

/// <summary>
///     Soyuz modules console and client variables
/// </summary>
[CVarDefs]

public sealed partial class CCCCVars
{
    public static readonly CVarDef<bool> RoundEndCreditsClientEnabled =
        CVarDef.Create("soyuz.round_end_credits_client.enabled", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     Spawn additional grids on round start. The station map itself is always loaded.
    /// </summary>
    public static readonly CVarDef<bool> SoyuzRoundstartGridsEnabled =
        CVarDef.Create("soyuz.roundstart_grids.enabled", true, CVar.SERVERONLY);
}