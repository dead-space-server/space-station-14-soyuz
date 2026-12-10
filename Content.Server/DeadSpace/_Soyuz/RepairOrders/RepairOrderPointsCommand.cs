// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Administration;
using Content.Server.Station.Systems;
using Content.Shared.Administration;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Station.Components;
using Robust.Shared.Console;

namespace Content.Server.DeadSpace._Soyuz.RepairOrders;

[AdminCommand(AdminFlags.Admin)]
public sealed class RepairOrderPointsCommand : IConsoleCommand
{
    [Dependency] private readonly IEntityManager _entities = default!;
    [Dependency] private readonly ISharedAdminLogManager _adminLog = default!;

    public string Command => "repairorderpoints";
    public string Description => "Показывает балансы станций и начисляет или снимает очки ремонта.";
    public string Help => "repairorderpoints [<сетевой ID станции> <изменение баланса>]";

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length == 0)
        {
            foreach (var station in _entities.System<StationSystem>().GetStationsSet())
            {
                var name = _entities.GetComponent<MetaDataComponent>(station).EntityName;
                var points = _entities.GetComponentOrNull<RepairOrderStationComponent>(station)?.RepairPoints ?? 0;
                shell.WriteLine($"{_entities.GetNetEntity(station)} | {name} | {points} очков ремонта");
            }
            return;
        }

        if (args.Length != 2 || !long.TryParse(args[1], out var delta))
        {
            shell.WriteError(Help);
            return;
        }

        if (!NetEntity.TryParse(args[0], out var stationNet) ||
            !_entities.TryGetEntity(stationNet, out var stationUid) || stationUid is not { } target ||
            !_entities.HasComponent<StationDataComponent>(target))
        {
            shell.WriteError("Укажите сетевой ID станции из списка repairorderpoints.");
            return;
        }

        var previous = _entities.GetComponentOrNull<RepairOrderStationComponent>(target)?.RepairPoints ?? 0;
        var balance = (Int128) previous + delta;
        if (balance < long.MinValue || balance > long.MaxValue)
        {
            shell.WriteError("Изменение выходит за допустимые пределы баланса.");
            return;
        }

        _entities.EnsureComponent<RepairOrderStationComponent>(target).RepairPoints = (long) balance;
        var orders = _entities.System<RepairOrderSystem>();
        orders.RunPostCommitEffect("admin repair points UI refresh", () => orders.RefreshStationUis(target));

        var actor = shell.Player?.Name ?? "server console";
        var stationName = _entities.GetComponent<MetaDataComponent>(target).EntityName;
        _adminLog.Add(LogType.AdminCommands, LogImpact.High,
            $"{actor} changed repair order points for {stationName} ({stationNet}) from {previous} to {balance}");
        shell.WriteLine($"{stationName} ({stationNet}) | {previous} → {balance} очков ремонта");
    }
}
