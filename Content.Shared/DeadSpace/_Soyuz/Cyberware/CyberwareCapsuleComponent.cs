// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.Cyberware;

/// <summary>Капсула модификации: хранит импланты и даёт доступ к окну протезирования пристёгнутому пациенту.</summary>
[RegisterComponent]
public sealed partial class SoyuzCyberwareCapsuleComponent : Component
{
    public const string StorageContainerId = "cyberware_storage";

    [DataField]
    public int StorageCapacity = 12;
}
