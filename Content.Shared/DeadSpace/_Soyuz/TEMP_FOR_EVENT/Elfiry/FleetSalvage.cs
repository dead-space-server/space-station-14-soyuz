// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;

[RegisterComponent, NetworkedComponent]
public sealed partial class FleetCutterComponent : Component
{
    public TimeSpan NextCut;
    public TimeSpan NextSound;
    public EntityUid? LastTarget;
    public Vector2i LastPoint;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class FleetScannerComponent : Component;

[RegisterComponent, NetworkedComponent]
public sealed partial class FleetJackComponent : Component;

[RegisterComponent, NetworkedComponent]
public sealed partial class FleetReceivingPadComponent : Component;

[RegisterComponent, NetworkedComponent]
public sealed partial class FleetSalvageComponent : Component
{
    [DataField] public int Value = 15000;
    public bool Redeemed;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class FleetHullComponent : Component
{
    [DataField] public bool Engine;
    // Two bits per cell. Untouched hulls allocate no grid.
    [DataField, AutoNetworkedField] public byte[] Cuts = [];
    [DataField, AutoNetworkedField] public byte Mounts;
    [DataField, AutoNetworkedField] public bool Isolated;
    [DataField, AutoNetworkedField] public bool Drained;
    [DataField, AutoNetworkedField] public bool Braced;
    [DataField] public int Integrity = 100;
    public bool Released;

    public const int Side = 32;
    public const int Cells = Side * Side;
    public const int Through = 3;

    public int Depth(int i) => Cuts.Length == 0 ? 0 : Cuts[i / 4] >> (i % 4 * 2) & Through;

    public static Vector2i Mount(int index) => new((index & 1) == 0 ? 4 : 27, (index & 2) == 0 ? 4 : 27);
}

[Serializable, NetSerializable]
public sealed class FleetCutEvent(NetEntity target, byte x, byte y, bool first) : EntityEventArgs
{
    public readonly NetEntity Target = target;
    public readonly byte X = x;
    public readonly byte Y = y;
    public readonly bool First = first;
}
