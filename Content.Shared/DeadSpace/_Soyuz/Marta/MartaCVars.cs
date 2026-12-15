// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.Shared.DeadSpace._Soyuz.Marta;

[CVarDefs]
public sealed class MartaCVars : CVars
{
    /// <summary>
    /// Включена ли Марта в лобби (настройка игрока)
    /// </summary>
    public static readonly CVarDef<bool> MartaEnabled =
        CVarDef.Create("soyuz.marta_enabled", true, CVar.CLIENTONLY | CVar.ARCHIVE);
}
