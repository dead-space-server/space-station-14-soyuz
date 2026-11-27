// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

[Serializable, NetSerializable]
public enum RedspaceStabilizerVisuals : byte
{
    Broken,
}

[Serializable, NetSerializable]
public enum RedspaceStabilizerVisualLayers : byte
{
    Base,
    Glow,
}
