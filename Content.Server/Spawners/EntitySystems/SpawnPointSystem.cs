using Content.Server.DeadSpace.CentComm; // DS14-Soyuz
using Content.Server.GameTicking;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Roles;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Spawners.EntitySystems;

public sealed partial class SpawnPointSystem : EntitySystem
{
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private StationSystem _stationSystem = default!;
    [Dependency] private StationSpawningSystem _stationSpawning = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<PlayerSpawningEvent>(OnPlayerSpawning);
    }

    // DS14-Soyuz-start
    /// <summary>
    /// Проверка чья это роль (ГШ или станции)
    /// </summary>
    public bool IsGeneralStaffJob(ProtoId<JobPrototype>? job)
    {
        if (job == null)
            return false;

        var query = EntityQueryEnumerator<SpawnPointComponent>();
        while (query.MoveNext(out var spawnPoint))
        {
            if (spawnPoint.GeneralStaffRole && spawnPoint.Job == job)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Проверка где стоит спавн поинт
    /// </summary>
    public bool IsOnCentComm(EntityUid uid, TransformComponent xform)
    {
        if (xform.MapUid is { } map && HasComp<CentCommStationComponent>(map))
            return true;

        var station = _stationSystem.GetOwningStation(uid, xform);
        return station != null && HasComp<CentCommStationComponent>(station.Value);
    }
    // DS14-Soyuz-end

    private void OnPlayerSpawning(PlayerSpawningEvent args)
    {
        if (args.SpawnResult != null)
            return;

        // DS14-Soyuz-start
        var roundStart = _gameTicker.RunLevel != GameRunLevel.InRound;
        var generalStaff = roundStart && IsGeneralStaffJob(args.Job);
        // DS14-Soyuz-end

        var points = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        var possiblePositions = new List<EntityCoordinates>();

        while (points.MoveNext(out var uid, out var spawnPoint, out var xform))
        {
            // DS14-Soyuz-start
            if (roundStart)
            {
                if (IsOnCentComm(uid, xform) != generalStaff)
                    continue;
            }

            if (!generalStaff && args.Station != null && _stationSystem.GetOwningStation(uid, xform) != args.Station)
                continue;
            // DS14-Soyuz-end

            if (_gameTicker.RunLevel == GameRunLevel.InRound && spawnPoint.SpawnType == SpawnPointType.LateJoin)
            {
                possiblePositions.Add(xform.Coordinates);
            }

            if (_gameTicker.RunLevel != GameRunLevel.InRound &&
                spawnPoint.SpawnType == SpawnPointType.Job &&
                (args.Job == null || spawnPoint.Job == null || spawnPoint.Job == args.Job))
            {
                possiblePositions.Add(xform.Coordinates);
            }
        }

        if (possiblePositions.Count == 0)
        {
            // Ok we've still not returned, but we need to put them /somewhere/.
            // TODO: Refactor gameticker spawning code so we don't have to do this!
            var points2 = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();

            if (points2.MoveNext(out _, out var xform))
            {
                Log.Error($"Unable to pick a valid spawn point, picking random spawner as a backup.\nRunLevel: {_gameTicker.RunLevel} Station: {ToPrettyString(args.Station)} Job: {args.Job}");
                possiblePositions.Add(xform.Coordinates);
            }
            else
            {
                Log.Error($"No spawn points were available!\nRunLevel: {_gameTicker.RunLevel} Station: {ToPrettyString(args.Station)} Job: {args.Job}");
                return;
            }
        }

        var spawnLoc = _random.Pick(possiblePositions);

        args.SpawnResult = _stationSpawning.SpawnPlayerMob(
            spawnLoc,
            args.Job,
            args.HumanoidCharacterProfile,
            args.Station);
    }
}
