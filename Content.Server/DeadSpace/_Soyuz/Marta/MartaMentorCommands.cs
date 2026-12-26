using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Content.Server.Administration.Managers;
using Content.Shared.Administration;

namespace Content.Server.DeadSpace._Soyuz.Marta;

/// <summary>
/// Личное сообщение второй стороне сессии наставничества: /marta текст
/// </summary>
[AnyCommand]
public sealed partial class SoyuzMartaSayCommand : IConsoleCommand
{
    [Dependency] private IEntitySystemManager _systems = default!;

    public string Command => "marta";

    public string Description => "Написать наставнику или подопечному в сессии Марты";

    public string Help => "marta <текст>";

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        _systems.GetEntitySystem<SoyuzMartaMentorSystem>().Relay(shell.Player, argStr);
    }
}
