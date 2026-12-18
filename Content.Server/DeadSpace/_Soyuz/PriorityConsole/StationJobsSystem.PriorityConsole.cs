// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Linq;
using Content.Server.DeadSpace.CentComm;
using Content.Server.Station.Components;
using Content.Shared.Access.Systems;
using Content.Shared.DeadSpace._Soyuz.PriorityConsole;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Roles;
using Robust.Server.GameObjects;

namespace Content.Server.Station.Systems;

public sealed partial class StationJobsSystem
{
    [Dependency] private StationSystem _station = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;

    private void InitializePriorityConsoles()
    {
        SubscribeLocalEvent<PriorityConsoleComponent, BoundUIOpenedEvent>(OnPriorityConsoleOpened);
        SubscribeLocalEvent<PriorityConsoleComponent, SetRecommendedJobMessage>(OnSetRecommendedJob);
    }

    private void OnPriorityConsoleOpened(EntityUid uid, PriorityConsoleComponent component, BoundUIOpenedEvent args)
    {
        if (args.UiKey is PriorityConsoleUiKey.Key)
            UpdatePriorityConsole(uid);
    }

    private void RefreshPriorityConsoles()
    {
        var query = EntityQueryEnumerator<PriorityConsoleComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (_ui.IsUiOpen(uid, PriorityConsoleUiKey.Key))
                UpdatePriorityConsole(uid);
        }
    }

    private void UpdatePriorityConsole(EntityUid uid)
    {
        var station = _station.GetOwningStation(uid);
        if (station is not { } id || !_cachedAvailableJobs.JobsAvailableByStation.TryGetValue(GetNetEntity(id), out var jobs))
        {
            _ui.SetUiState(uid, PriorityConsoleUiKey.Key, new PriorityConsoleState(default, new(), new()));
            return;
        }

        var net = GetNetEntity(id);
        var available = jobs.Where(pair => pair.Value != 0).ToDictionary(pair => pair.Key, pair => pair.Value);
        _cachedAvailableJobs.RecommendedJobs.TryGetValue(net, out var selected);
        _ui.SetUiState(uid, PriorityConsoleUiKey.Key, new PriorityConsoleState(net, available, selected ?? new()));
    }

    private void OnSetRecommendedJob(EntityUid uid, PriorityConsoleComponent component, SetRecommendedJobMessage args)
    {
        if (args.UiKey is not PriorityConsoleUiKey.Key || !_ui.IsUiOpen(uid, PriorityConsoleUiKey.Key, args.Actor) ||
            !_access.IsAllowed(args.Actor, uid) || !_power.IsPowered(uid) || !Transform(uid).Anchored ||
            _gameTicker.DisallowLateJoin || _station.GetOwningStation(uid) is not { } station ||
            GetNetEntity(station) != args.Station || HasComp<CentCommStationComponent>(station) ||
            !TryComp<StationJobsComponent>(station, out var jobs))
            return;

        if (args.Job is not { } job)
        {
            if (args.Enabled || jobs.RecommendedJobs.Count == 0)
                return;

            jobs.RecommendedJobs.Clear();
        }
        else
        {
            if (string.IsNullOrEmpty(job.Id) || !jobs.JobList.TryGetValue(job, out var slots) || slots == 0 ||
                !_prototypeManager.EnumeratePrototypes<DepartmentPrototype>().Any(dept => dept.Roles.Contains(job)))
                return;

            var changed = args.Enabled ? jobs.RecommendedJobs.Add(job) : jobs.RecommendedJobs.Remove(job);
            if (!changed)
                return;
        }

        UpdateJobsAvailable();
    }
}
