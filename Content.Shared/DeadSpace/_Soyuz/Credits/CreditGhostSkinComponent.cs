// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Utility;

namespace Content.Shared.DeadSpace._Soyuz.Credits;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class CreditGhostSkinComponent : Component
{
    [DataField, AutoNetworkedField]
    public ResPath Rsi;

    [DataField, AutoNetworkedField]
    public string State = string.Empty;
}
