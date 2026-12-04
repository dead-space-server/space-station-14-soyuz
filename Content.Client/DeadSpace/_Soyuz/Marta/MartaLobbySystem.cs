// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using Content.Shared.DeadSpace._Soyuz.Marta;
using Robust.Shared.GameObjects;

namespace Content.Client.DeadSpace._Soyuz.Marta;

/// <summary>
/// Хранит коды станций, присланные сервером, и сообщает об изменении панели Марты в лобби
/// </summary>
public sealed class MartaLobbySystem : EntitySystem
{
    public IReadOnlyList<string> Levels { get; private set; } = Array.Empty<string>();

    public event Action<IReadOnlyList<string>>? LevelsChanged;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<MartaAlertLevelsEvent>(OnLevels);
    }

    public void RequestState()
    {
        RaiseNetworkEvent(new MartaRequestStateEvent());
    }

    private void OnLevels(MartaAlertLevelsEvent ev)
    {
        Levels = ev.Levels;
        LevelsChanged?.Invoke(Levels);
    }
}
