
using Content.Server.Administration;
using Content.Server.Body.Components;
using Content.Shared.Administration;
using Content.Shared.Body.Systems;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DeadSpace._Soyuz.Cyberware;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Console;
using Robust.Shared.Containers;

namespace Content.Server.DeadSpace._Soyuz.Cyberware;

/// <summary>Показывает, что система протезирования сейчас применила к управляемому персонажу.</summary>
[AdminCommand(AdminFlags.Debug)]
public sealed class SoyuzCyberwareDebugCommand : IConsoleCommand
{
    [Dependency] private readonly IEntityManager _entMan = default!;

    public string Command => "cyberware_debug";
    public string Description => "Показывает импланты, суммарные параметры и применённые значения тела.";
    public string Help => "cyberware_debug";

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player?.AttachedEntity is not { } uid)
        {
            shell.WriteError("Нет управляемого персонажа.");
            return;
        }

        var containers = _entMan.System<SharedContainerSystem>();

        if (!_entMan.TryGetComponent(uid, out SoyuzCyberwareImplantedComponent? implanted))
        {
            shell.WriteLine("На персонаже нет компонента протезирования: импланты не устанавливались.");
            return;
        }

        shell.WriteLine($"Суммарная цена: {implanted.TotalCost}");

        if (containers.TryGetContainer(uid, SoyuzCyberwareImplantedComponent.ContainerId, out var body))
        {
            foreach (var item in body.ContainedEntities)
            {
                var count = _entMan.TryGetComponent(item, out SoyuzCyberwareImplantComponent? imp) ? imp.Effects.Count : -1;
                shell.WriteLine($"Имплант {_entMan.ToPrettyString(item)}: эффектов {count}");
            }
        }

        foreach (var (name, value) in implanted.Aggregate.Added)
        {
            shell.WriteLine($"Параметр (сложение) {name}: {value}");
        }

        foreach (var (name, value) in implanted.Aggregate.Multiplied)
        {
            shell.WriteLine($"Параметр (умножение) {name}: {value}");
        }

        var thresholds = _entMan.System<MobThresholdSystem>();

        if (thresholds.TryGetThresholdForState(uid, MobState.Critical, out var crit))
            shell.WriteLine($"Порог крита: {crit}");

        if (thresholds.TryGetThresholdForState(uid, MobState.Dead, out var dead))
            shell.WriteLine($"Порог смерти: {dead}");

        if (_entMan.TryGetComponent(uid, out PassiveDamageComponent? passive))
            shell.WriteLine($"PassiveDamage есть, лечит за тик: {passive.Damage.GetTotal()}");
        else
            shell.WriteLine("PassiveDamage нет.");

        foreach (var organ in _entMan.System<SharedBodySystem>().GetBodyOrganEntityComps<MetabolizerComponent>(uid))
        {
            shell.WriteLine($"Метаболизатор {_entMan.ToPrettyString(organ.Owner)}: множитель интервала {organ.Comp1.UpdateIntervalMultiplier}, реагентов {organ.Comp1.MaxReagentsProcessable}");
        }
    }
}
