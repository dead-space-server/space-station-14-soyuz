// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using Content.Server.AlertLevel;
using Content.Shared.DeadSpace._Soyuz.Marta;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Marta;

/// <summary>
/// Отправляет клиентам лобби текущие коды станций, чтобы Марта могла волноваться
/// </summary>
public sealed class MartaLobbySystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    private TimeSpan _nextPoll;
    private string _lastKey = string.Empty;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<MartaRequestStateEvent>(OnRequest);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextPoll)
            return;

        _nextPoll = _timing.CurTime + PollInterval;

        var levels = CollectLevels();
        var key = string.Join('|', levels);
        if (key == _lastKey)
            return;

        _lastKey = key;
        RaiseNetworkEvent(new MartaAlertLevelsEvent(levels));
    }

    private void OnRequest(MartaRequestStateEvent ev, EntitySessionEventArgs args)
    {
        RaiseNetworkEvent(new MartaAlertLevelsEvent(CollectLevels()), args.SenderSession);
    }

    private List<string> CollectLevels()
    {
        var levels = new List<string>();
        var query = EntityQueryEnumerator<AlertLevelComponent>();
        while (query.MoveNext(out _, out var comp))
        {
            levels.Add(comp.CurrentLevel);
        }

        levels.Sort(StringComparer.Ordinal);
        return levels;
    }
}
