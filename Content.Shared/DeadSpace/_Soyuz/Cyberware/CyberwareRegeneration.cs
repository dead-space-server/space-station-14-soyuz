// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Mobs;
using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.Cyberware;

/// <summary>
/// Регенерация от импланта: раз в интервал лечит указанное число единиц урона.
/// Урон группы делится поровну только между типами, которые сейчас повреждены.
/// </summary>
[RegisterComponent]
public sealed partial class SoyuzCyberwareRegenerationComponent : Component
{
    [DataField]
    public float Interval = 1f;

    [DataField]
    public List<MobState> AllowedStates = new() { MobState.Alive, MobState.Critical };

    /// <summary>Сколько урона группы лечится за интервал (положительное число).</summary>
    [DataField]
    public Dictionary<ProtoId<DamageGroupPrototype>, float> Groups = new();

    /// <summary>
    /// Сколько урона типа лечится за интервал (положительное число).
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<DamageTypePrototype>, float> Types = new();

    [ViewVariables]
    public TimeSpan NextTick;
}
