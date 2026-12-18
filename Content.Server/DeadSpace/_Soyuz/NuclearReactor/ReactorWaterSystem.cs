// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DeadSpace._Soyuz.NuclearReactor;
using Content.Shared.FixedPoint;

namespace Content.Server.DeadSpace._Soyuz.NuclearReactor;

/// <summary>
/// Поиск ближайшего бака питательной воды и обмен водой с ним.
/// </summary>
public sealed class ReactorWaterSystem : EntitySystem
{
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly SharedSolutionContainerSystem _solution = default!;

    public EntityUid? FindTank(EntityUid source, float range)
    {
        var coords = Transform(source).Coordinates;
        EntityUid? best = null;
        var bestDistance = float.MaxValue;

        foreach (var tank in _lookup.GetEntitiesInRange<ReactorWaterTankComponent>(coords, range))
        {
            if (!Transform(tank).Coordinates.TryDistance(EntityManager, coords, out var distance))
                continue;

            if (distance >= bestDistance)
                continue;

            bestDistance = distance;
            best = tank.Owner;
        }

        return best;
    }

    public bool TryGetLevel(EntityUid tank, out float water, out float capacity)
    {
        water = 0f;
        capacity = 0f;

        if (!TryComp(tank, out ReactorWaterTankComponent? comp) ||
            !_solution.TryGetSolution(tank, comp.SolutionName, out _, out var solution))
        {
            return false;
        }

        water = (float) solution.GetTotalPrototypeQuantity(comp.ReagentId);
        capacity = (float) solution.MaxVolume;
        return true;
    }

    public float TakeWater(EntityUid tank, float units)
    {
        if (units <= 0f ||
            !TryComp(tank, out ReactorWaterTankComponent? comp) ||
            !_solution.TryGetSolution(tank, comp.SolutionName, out var soln, out var solution))
        {
            return 0f;
        }

        var amount = MathF.Min(units, (float) solution.GetTotalPrototypeQuantity(comp.ReagentId));
        if (amount < 0.01f)
            return 0f;

        _solution.RemoveReagent(soln.Value, comp.ReagentId, FixedPoint2.New(amount));
        return amount;
    }

    public float AddWater(EntityUid tank, float units)
    {
        if (units <= 0f ||
            !TryComp(tank, out ReactorWaterTankComponent? comp) ||
            !_solution.TryGetSolution(tank, comp.SolutionName, out var soln, out var solution))
        {
            return 0f;
        }

        var amount = MathF.Min(units, (float) solution.AvailableVolume);
        if (amount < 0.01f)
            return 0f;

        _solution.TryAddReagent(soln.Value, comp.ReagentId, FixedPoint2.New(amount), out var accepted);
        return (float) accepted;
    }
}
