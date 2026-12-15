using System.Linq; // DS14-Soyuz
using Content.Server.GameTicking;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Preferences;
using Content.Shared.Roles; // DS14-Soyuz
using Robust.Server.Containers;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Spawners.EntitySystems;

public sealed partial class ContainerSpawnPointSystem : EntitySystem
{
    [Dependency] private ContainerSystem _container = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private StationSpawningSystem _stationSpawning = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawningEvent>(HandlePlayerSpawning, before: new []{ typeof(SpawnPointSystem) });
    }

    public void HandlePlayerSpawning(PlayerSpawningEvent args)
    {
        if (args.SpawnResult != null)
            return;

        // If it's just a spawn pref check if it's for cryo (silly).
        // DS14-Soyuz-start
        var priorityCryo = args.HumanoidCharacterProfile?.SpawnPriority == SpawnPriorityPreference.Cryosleep;
        var priorityArrivals = args.HumanoidCharacterProfile?.SpawnPriority == SpawnPriorityPreference.Arrivals;
        var priorityNone = args.HumanoidCharacterProfile?.SpawnPriority == SpawnPriorityPreference.None;

        if (!priorityCryo && !priorityArrivals && !priorityNone &&
            (!_proto.Resolve(args.Job, out var jobProto) || jobProto.JobEntity == null))
        {
            return;
        }
        // DS14-Soyuz-end

        // DS14-Soyuz-start
        if (TrySpawnAtSpawnPoint(args)) // Try spawn at role spawn point
            return;

        if (TrySpawnInCryo(args)) // Try spawn in cryo
            return;

        if (priorityCryo || priorityArrivals || priorityNone) // Try spawn anywhere on entity with ContainerSpawnComponent
        {
            if (!TryGetSpawn(args))
                TryForceCryo(args);
        }
        // DS14-Soyuz-end
    }

    // DS14-Soyuz-start
    /// <summary>
    /// Try spawn player at his Spawn Point
    /// </summary>
    private bool TrySpawnAtSpawnPoint(PlayerSpawningEvent args)
    {
        var query = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        var possiblePoints = new List<Entity<SpawnPointComponent, TransformComponent>>();

        while (query.MoveNext(out var uid, out var spawnPoint, out var xform))
        {
            if (args.Station != null && _station.GetOwningStation(uid, xform) != args.Station)
                continue;

            if (spawnPoint.SpawnType == SpawnPointType.LateJoin &&
                _gameTicker.RunLevel == GameRunLevel.InRound)
            {
                // Late join
            }
            else if (spawnPoint.SpawnType == SpawnPointType.Job &&
                _gameTicker.RunLevel != GameRunLevel.InRound)
            {
                // Start round
            }
            else if (spawnPoint.SpawnType == SpawnPointType.Unset)
            {
                // For everyone
            }
            else
            {
                continue;
            }

            if (spawnPoint.Job != null && spawnPoint.Job != args.Job)
                continue;

            possiblePoints.Add((uid, spawnPoint, xform));
        }

        if (possiblePoints.Count == 0)
            return false;

        _random.Shuffle(possiblePoints);
        var chosen = possiblePoints[0];

        args.SpawnResult = _stationSpawning.SpawnPlayerMob(
            chosen.Comp2.Coordinates,
            args.Job,
            args.HumanoidCharacterProfile,
            args.Station);

        return args.SpawnResult != null;
    }

    /// <summary>
    /// Try spawn player in Cryo
    /// </summary>
    private bool TrySpawnInCryo(PlayerSpawningEvent args)
    {
        var query = EntityQueryEnumerator<ContainerSpawnPointComponent, ContainerManagerComponent, TransformComponent>();
        var possibleContainers = new List<Entity<ContainerSpawnPointComponent, ContainerManagerComponent, TransformComponent>>();

        while (query.MoveNext(out var uid, out var spawnPoint, out var container, out var xform))
        {
            if (args.Station != null && _station.GetOwningStation(uid, xform) != args.Station)
                continue;

            if (spawnPoint.Job == "StationAi") // Zaebal
                continue;

            if (TryComp<SpawnPointComponent>(uid, out var spawnPointComp) && !spawnPointComp.GeneralStaffRole)
                continue;

            // If it's unset, then we allow it to be used for both roundstart and midround joins
            if (spawnPoint.SpawnType == SpawnPointType.Unset)
            {
                // make sure we also check the job here for various reasons.
                if (spawnPoint.Job == null || spawnPoint.Job == args.Job)
                    possibleContainers.Add((uid, spawnPoint, container, xform));
                continue;
            }

            if (_gameTicker.RunLevel == GameRunLevel.InRound && spawnPoint.SpawnType == SpawnPointType.LateJoin)
            {
                possibleContainers.Add((uid, spawnPoint, container, xform));
            }

            if (_gameTicker.RunLevel != GameRunLevel.InRound &&
                spawnPoint.SpawnType == SpawnPointType.Job &&
                (args.Job == null || spawnPoint.Job == args.Job))
            {
                possibleContainers.Add((uid, spawnPoint, container, xform));
            }
        }

        if (possibleContainers.Count == 0)
            return false;
        var baseCoords = possibleContainers[0].Comp3.Coordinates;

        args.SpawnResult = _stationSpawning.SpawnPlayerMob(
            baseCoords,
            args.Job,
            args.HumanoidCharacterProfile,
            args.Station);

        _random.Shuffle(possibleContainers);
        foreach (var (uid, spawnPoint, manager, xform) in possibleContainers)
        {
            if (!_container.TryGetContainer(uid, spawnPoint.ContainerId, out var container, manager))
                continue;

            if (!_container.Insert(args.SpawnResult.Value, container, containerXform: xform))
                continue;

            var ev = new ContainerSpawnEvent(args.SpawnResult.Value);
            RaiseLocalEvent(uid, ref ev);

            return true;
        }

        Del(args.SpawnResult);
        args.SpawnResult = null;
        return false;
    }

    /// <summary>
    /// Find the free point, but not on General Staff.
    /// </summary>
    private bool TryGetSpawn(PlayerSpawningEvent args)
    {
        var query = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        var possiblePoints = new List<Entity<SpawnPointComponent, TransformComponent>>();

        while (query.MoveNext(out var uid, out var spawnPoint, out var xform))
        {
            if (args.Station != null && _station.GetOwningStation(uid, xform) != args.Station)
                continue;

            if (!spawnPoint.GeneralStaffRole)
                continue;

            if (spawnPoint.SpawnType != SpawnPointType.LateJoin)
                continue;

            if (spawnPoint.Job != null && spawnPoint.Job != args.Job)
                continue;

            possiblePoints.Add((uid, spawnPoint, xform));
        }

        if (possiblePoints.Count == 0)
            return false;

        _random.Shuffle(possiblePoints);
        var chosen = possiblePoints[0];

        args.SpawnResult = _stationSpawning.SpawnPlayerMob(
            chosen.Comp2.Coordinates,
            args.Job,
            args.HumanoidCharacterProfile,
            args.Station);

        return args.SpawnResult != null;
    }

    /// <summary>
    /// Force spawn in cryo if there are no regular spawn points on the station.
    /// </summary>
    private bool TryForceCryo(PlayerSpawningEvent args)
    {
        var query = EntityQueryEnumerator<ContainerSpawnPointComponent, TransformComponent>();
        var candidates = new List<Entity<ContainerSpawnPointComponent, TransformComponent>>();

        while (query.MoveNext(out var uid, out var spawnPoint, out var xform))
        {
            if (args.Station == null || _station.GetOwningStation(uid, xform) == args.Station)
                candidates.Add((uid, spawnPoint, xform));
        }

        if (candidates.Count == 0)
            return false;

        _random.Shuffle(candidates);
        var chosen = candidates[0];

        args.SpawnResult = _stationSpawning.SpawnPlayerMob(
            chosen.Comp2.Coordinates,
            args.Job,
            args.HumanoidCharacterProfile,
            args.Station);

        return args.SpawnResult != null;
    }
    // DS14-Soyuz-end
}

/// <summary>
/// Raised on a container when a player is spawned into it.
/// </summary>
[ByRefEvent]
public record struct ContainerSpawnEvent(EntityUid Player);
