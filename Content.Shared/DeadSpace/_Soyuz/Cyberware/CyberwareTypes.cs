// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Cyberware;

[Serializable, NetSerializable]
public enum SoyuzCyberwareClass : byte
{
    Civil,
    Military,
    Experimental
}

[Serializable, NetSerializable]
public enum SoyuzCyberwareRemovalMode : byte
{
    /// <summary>Извлекается без потерь.</summary>
    Safe,

    /// <summary>Ломается при извлечении, предмет уничтожается.</summary>
    Fragile,

    /// <summary>Извлечь через капсулу нельзя.</summary>
    Locked
}

public enum SoyuzCyberwareSlotSide : byte
{
    Left,
    Right
}
