// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Globalization;
using Content.Server.Administration;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Robust.Shared.Console;
using Robust.Shared.IoC;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

[AdminCommand(AdminFlags.Fun)]
public sealed class RedspaceCommand : IConsoleCommand
{
    [Dependency] private readonly EuiManager _eui = default!;

    public string Command => "redspace";
    public string Description => "Opens the redspace admin panel.";
    public string Help => "redspace";

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError("This command can only be used by a player.");
            return;
        }

        _eui.OpenEui(new RedspaceAdminEui(), player);
    }
}

[AdminCommand(AdminFlags.Fun)]
public sealed class RedspaceLevelCommand : IConsoleCommand
{
    [Dependency] private readonly IEntitySystemManager _systems = default!;

    public string Command => "redspace_level";
    public string Description => "Sets the redspace instability level (0-100).";
    public string Help => "redspace_level <0-100>";

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1 ||
            !float.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var level) ||
            !float.IsFinite(level))
        {
            shell.WriteError(Help);
            return;
        }

        var instability = _systems.GetEntitySystem<RedspaceInstabilitySystem>();
        if (!instability.TryGetGlobal(out var scale))
        {
            shell.WriteError("The redspace scale does not exist yet.");
            return;
        }

        instability.SetLevel(scale, RedspaceMath.Clamp(level));
        shell.WriteLine($"Level set to {scale.Comp.Level.ToString("F1", CultureInfo.InvariantCulture)}.");
    }
}

[AdminCommand(AdminFlags.Fun)]
public sealed class RedspaceDriftCommand : IConsoleCommand
{
    [Dependency] private readonly IEntitySystemManager _systems = default!;

    public string Command => "redspace_drift";
    public string Description => "Pauses or resumes the natural redspace drift.";
    public string Help => "redspace_drift <pause|resume>";

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1 || args[0] is not ("pause" or "resume"))
        {
            shell.WriteError(Help);
            return;
        }

        var instability = _systems.GetEntitySystem<RedspaceInstabilitySystem>();
        if (!instability.TryGetGlobal(out var scale))
        {
            shell.WriteError("The redspace scale does not exist yet.");
            return;
        }

        instability.SetDriftPaused(scale, args[0] == "pause");
        shell.WriteLine(args[0] == "pause" ? "Drift paused." : "Drift resumed.");
    }
}
