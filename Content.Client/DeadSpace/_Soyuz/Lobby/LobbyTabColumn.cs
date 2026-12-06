// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.Lobby;

/// <summary>
/// Контейнер закладок лобби: раз в кадр обновляет все закладки внутри, в том числе во вложенных рядах и слотах.
/// Mirrored = столбик у правого края, закладки растут влево
/// </summary>
public sealed class LobbyTabColumn : AdaptiveColumn
{
    public bool Mirrored { get; set; }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        TickChildren(this, args.DeltaSeconds);
    }

    private void TickChildren(Control parent, float dt)
    {
        foreach (var child in parent.Children)
        {
            if (child is LobbyTab tab)
                tab.Tick(dt, Mirrored);
            else
                TickChildren(child, dt);
        }
    }
}
