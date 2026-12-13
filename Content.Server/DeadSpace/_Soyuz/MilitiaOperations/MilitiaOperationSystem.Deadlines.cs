// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using System.Linq;
using Content.Server.AlertLevel;
using Content.Server.Radio.EntitySystems;
using Content.Server.Station.Components;
using Content.Shared.Radio;
using Content.Shared.Station.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.MilitiaOperations;

public sealed partial class MilitiaOperationSystem
{
    private static readonly TimeSpan EvacuationTime = TimeSpan.FromMinutes(5);
    private static readonly ProtoId<RadioChannelPrototype> MilitiaChannel = "Security";

    [Dependency] private readonly RadioSystem _radio = default!;

    private void InitializeDeadlines()
    {
        SubscribeLocalEvent<AlertLevelChangedEvent>(OnOperationAlertChanged);
    }

    private EntityUid? GetOperationStation(EntityUid console)
    {
        var station = _stations.GetOwningStation(console) ?? _stations.GetStationInMap(Transform(console).MapID);
        if (HasComp<AlertLevelComponent>(station))
            return station;

        // A console on an independent shuttle still follows the crew's station in a single-station round.
        var stations = EntityQueryEnumerator<StationEventEligibleComponent, AlertLevelComponent>();
        return stations.MoveNext(out var fallback, out _, out _) && !stations.MoveNext(out _, out _, out _)
            ? fallback
            : station;
    }

    private string? GetStationAlert(EntityUid? station)
        => CompOrNull<AlertLevelComponent>(station)?.CurrentLevel;

    private static bool BlocksOperationStart(string? level)
        => level is "gamma" or "sierra" or "enigma" or "delta" or "epsilon" or "reinheit";

    private void OnOperationAlertChanged(AlertLevelChangedEvent args)
    {
        if (!BlocksOperationStart(args.AlertLevel))
            return;

        var states = EntityQueryEnumerator<MilitiaOperationStateComponent>();
        while (states.MoveNext(out _, out var state))
        {
            if (state.Active is { } active && active.Station == args.Station)
                RecallOperation(active);
        }
    }

    private void CheckOperationWarning(MilitiaActiveOperation active)
    {
        if (!active.Recalled && BlocksOperationStart(GetStationAlert(active.Station)))
            RecallOperation(active);

        if (active.DeadlineWarningSent || active.Deadline - _timing.CurTime > EvacuationTime)
            return;

        active.DeadlineWarningSent = true;
        AnnounceOperation(active, "militia-operation-radio-deadline");
    }

    private void RecallOperation(MilitiaActiveOperation active)
    {
        var now = _timing.CurTime;
        if (active.Recalled || active.Deadline <= now)
            return;

        active.Recalled = true;
        active.DeadlineWarningSent = true;
        var recallDeadline = now + EvacuationTime;
        if (active.Deadline < recallDeadline)
        {
            AnnounceOperation(active, "militia-operation-radio-recall-soon");
            return;
        }

        active.Deadline = recallDeadline;
        AnnounceOperation(active, "militia-operation-radio-recall");
    }

    private void AnnounceOperation(MilitiaActiveOperation active, string message)
    {
        var target = active.Grids.FirstOrDefault(OperationGridExists);
        var source = active.Console;
        if (source is not { } console || TerminatingOrDeleted(console) ||
            Transform(console).MapID == MapId.Nullspace ||
            target.IsValid() && Transform(console).MapID != Transform(target).MapID)
        {
            source = target.IsValid() ? target : null;
        }

        if (source == null && active.Station is { } station && HasComp<StationDataComponent>(station))
            source = _stations.GetLargestGrid(station);

        if (source is not { } sender || TerminatingOrDeleted(sender))
            return;

        try
        {
            _radio.SendRadioMessage(sender, Loc.GetString(message, ("name", Loc.GetString(active.Name))), MilitiaChannel, sender);
        }
        catch (Exception exception)
        {
            _log.Error($"Could not send operation announcement for {active.Id}: {exception}");
        }
    }
}
