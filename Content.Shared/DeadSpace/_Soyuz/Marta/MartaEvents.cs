// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using Robust.Shared.GameObjects;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Marta;

[Serializable, NetSerializable]
public sealed class MartaRequestStateEvent : EntityEventArgs
{
}

/// <summary>
/// Текущие коды всех станций, клиент лобби по ним выбирает настроение Марты
/// </summary>
[Serializable, NetSerializable]
public sealed class MartaAlertLevelsEvent : EntityEventArgs
{
    public readonly List<string> Levels;

    public MartaAlertLevelsEvent(List<string> levels)
    {
        Levels = levels;
    }
}
