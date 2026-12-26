// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using Content.Shared.CartridgeLoader;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.CartridgeLoader;

[Serializable, NetSerializable]
public sealed class ScanAtmosphereMessage : CartridgeMessageEvent;

[Serializable, NetSerializable]
public sealed class ToggleTRayScannerMessage : CartridgeMessageEvent;

[Serializable, NetSerializable]
public sealed class TRayScannerCartridgeState(bool enabled) : BoundUserInterfaceState
{
    public readonly bool Enabled = enabled;
}
