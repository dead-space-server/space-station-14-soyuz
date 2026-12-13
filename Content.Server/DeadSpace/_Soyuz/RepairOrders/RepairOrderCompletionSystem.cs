// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using Content.Server.Popups;
using Content.Server.Station.Systems;
using Content.Shared.Access.Systems;
using Content.Shared.DeadSpace._Soyuz.RepairOrders;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.RepairOrders;

/// <summary>
/// Authoritatively finalizes active orders and removes their repair grids from the playable map.
/// </summary>
public sealed class RepairOrderCompletionSystem : EntitySystem
{
    [Dependency] private readonly AccessReaderSystem _access = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly ILogManager _logManager = default!;
    [Dependency] private readonly IPrototypeManager _prototype = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly RepairOrderSystem _repairOrders = default!;
    [Dependency] private readonly RepairOrderExpirationSystem _expiration = default!;
    [Dependency] private readonly RepairOrderRewardSystem _rewards = default!;
    [Dependency] private readonly RepairOrderValidationSystem _validation = default!;
    [Dependency] private readonly StationSystem _station = default!;

    private ISawmill _sawmill = default!;

    public override void Initialize()
    {
        base.Initialize();

        _sawmill = _logManager.GetSawmill("repair_orders");
        Subs.BuiEvents<RepairOrderConsoleComponent>(RepairOrderUiKey.Key, subs =>
        {
            subs.Event<RepairOrderCompleteMessage>(OnComplete);
        });
    }

    private void OnComplete(Entity<RepairOrderConsoleComponent> console, ref RepairOrderCompleteMessage args)
    {
        var stationUid = _station.GetOwningStation(console.Owner);
        if (stationUid == null || !TryComp<RepairOrderStationComponent>(stationUid.Value, out var state))
        {
            Fail(console.Owner, args.Actor, "repair-orders-error-no-station", "console has no owning station");
            return;
        }

        if (!_access.IsAllowed(args.Actor, console.Owner))
        {
            Fail(console.Owner, args.Actor, "repair-orders-error-access", "actor lacks engineering access");
            return;
        }

        if (state.Active is not { } active || active.RuntimeId != args.RuntimeId)
        {
            Fail(console.Owner, args.Actor, "repair-orders-error-complete-unavailable", $"active order {args.RuntimeId} is missing");
            return;
        }

        if (state.Completing)
        {
            Fail(console.Owner, args.Actor, "repair-orders-error-complete-busy", "another completion is in progress");
            return;
        }

        if (!_prototype.TryIndex<RepairOrderPrototype>(active.Prototype, out var order))
        {
            Fail(console.Owner, args.Actor, "repair-orders-error-complete-unavailable", $"prototype {active.Prototype} is missing");
            return;
        }

        // A client request arriving after the authoritative deadline must enter Expired, even if the station
        // timeout update has not run yet this tick.
        if (_timing.CurTime >= active.ExpiresAt)
        {
            _expiration.TryExpireActiveOrder(stationUid.Value, state, console.Owner, args.Actor);
            return;
        }

        if (!args.Retain && _repairOrders.TryFindPlayerOnRepairGrid(active.GridUid, out var player))
        {
            Fail(
                console.Owner,
                args.Actor,
                "repair-orders-error-occupied",
                $"player {ToPrettyString(player)} is still aboard repair grid {active.GridUid}");
            return;
        }

        if (args.Retain && (!RepairOrderDifficulty.CanRetain(order.Difficulty) ||
            HasComp<RepairOrderCleanupComponent>(active.GridUid) || HasComp<RepairRetainedGridComponent>(active.GridUid)))
        {
            Fail(console.Owner, args.Actor, "repair-orders-retain-unavailable", "order cannot be retained");
            return;
        }

        state.Completing = true;

        var committed = false;
        var actor = args.Actor;
        var preparedRetention = false;
        try
        {
            _repairOrders.RefreshStationUis(stationUid.Value);
            // A final full pass makes submission independent of deferred realtime cell updates.
            if (!_validation.TryRevalidateForCompletion(active.GridUid, out var fullyMatchesTarget))
            {
                Fail(
                    console.Owner,
                    args.Actor,
                    "repair-orders-error-blueprint",
                    $"grid {active.GridUid} has no ready repair blueprint");
                return;
            }

            if ((!fullyMatchesTarget && !args.AllowIncomplete) ||
                (active.Exclusions is { } exclusions && exclusions.Totals.WaivedPoints > exclusions.Totals.MaxWaivedPoints))
            {
                Fail(
                    console.Owner,
                    args.Actor,
                    "repair-orders-error-incomplete",
                    $"grid {active.GridUid} does not fully match its target blueprint");
                return;
            }

            if (!fullyMatchesTarget && _timing.CurTime < active.StartedAt + RepairOrderProgress.EarlySubmissionDelay)
            {
                Fail(console.Owner, args.Actor, "repair-orders-error-submit-early-delay",
                    $"order {active.RuntimeId} was accepted less than ten minutes ago");
                return;
            }

            var quotedReward = RepairOrderRewardBudget.ForSuccessfulCompletion(active.FinalPoints);
            var retentionCost = 0L;
            if (args.Retain)
            {
                if (RepairOrderDifficulty.GetRetentionCost(order.Difficulty, active.MaxPoints) is not { } price)
                {
                    Fail(console.Owner, args.Actor, "repair-orders-retain-unavailable", "order has no valid retention price");
                    return;
                }
                if (args.ExpectedRetentionCost != price)
                {
                    Fail(console.Owner, args.Actor, "repair-orders-retain-price-changed", "retention quote is stale");
                    return;
                }
                if (state.RepairPoints < price)
                {
                    Fail(console.Owner, args.Actor, "repair-orders-shop-error-points", "insufficient retention balance");
                    return;
                }
                retentionCost = price;
            }
            var rewardBudget = args.Retain ? 0 : quotedReward;
            if (!_rewards.TryCalculateReputation(order, active, out var earnedReputation))
            {
                Fail(console.Owner, args.Actor, "repair-orders-error-complete-unavailable",
                    $"invalid reputation configuration for order {active.Prototype}");
                return;
            }

            var completed = new CompletedRepairOrder(
                active.RuntimeId,
                active.Prototype,
                active.CompletedTasks,
                active.TotalTasks,
                active.FinalPoints,
                active.MaxPoints,
                rewardBudget,
                earnedReputation,
                args.Retain ? RepairOrderResult.Retained : RepairOrderResult.Completed)
            {
                RetentionCost = retentionCost,
            };

            _repairOrders.RememberRepairConsole(stationUid.Value, console.Owner);

            if (args.Retain)
            {
                EnsureComp<RepairRetainedGridComponent>(active.GridUid).Station = stationUid.Value;
                preparedRetention = true;
            }

            if (!_repairOrders.TryCommitCompletion(stationUid.Value, active, completed, out var repairGrid))
            {
                Fail(
                    console.Owner,
                    args.Actor,
                    "repair-orders-error-complete-unavailable",
                    $"active order {active.RuntimeId} changed before completion commit");
                return;
            }

            committed = true;

            // The completed snapshot contains every persistent result; runtime cleanup remains player-safe.
            if (!args.Retain)
                _repairOrders.CleanupTerminalGrid(stationUid.Value, repairGrid);
            else
                _repairOrders.RunPostCommitEffect("retained object registration", () => _repairOrders.RegisterRetainedGrid(repairGrid));

            _repairOrders.RunPostCommitEffect("completion log", () => _sawmill.Info(
                $"Completed repair order {completed.RuntimeId} ({completed.Prototype}) for station {stationUid}: " +
                $"{completed.CompletedTasks}/{completed.TotalTasks} tasks, {completed.FinalPoints}/{completed.MaxPoints} points, " +
                $"earned {completed.RewardBudget} repair points and {completed.EarnedReputation} reputation; " +
                $"grid {repairGrid}: {completed.Result}."));
            _repairOrders.RunPostCommitEffect("completion popup", () => _popup.PopupEntity(
                Loc.GetString(completed.Result == RepairOrderResult.Retained ? "repair-orders-retain-success" : "repair-orders-complete-success"),
                console.Owner,
                actor,
                PopupType.Medium));
        }
        catch (Exception exception)
        {
            if (committed)
            {
                _repairOrders.RunPostCommitEffect("completion error log", () => _sawmill.Error(
                    $"Repair order {active.RuntimeId} ({active.Prototype}) was committed for station {stationUid}, " +
                    $"but post-commit processing failed: {exception}"));
                return;
            }

            _sawmill.Error(
                $"Failed to complete repair order {active.RuntimeId} ({active.Prototype}) for station {stationUid}: {exception}");
            _popup.PopupEntity(
                Loc.GetString("repair-orders-error-complete-unavailable"),
                console.Owner,
                args.Actor,
                PopupType.Medium);
        }
        finally
        {
            if (!committed && preparedRetention && Exists(active.GridUid))
                RemComp<RepairRetainedGridComponent>(active.GridUid);
            state.Completing = false;
            if (committed)
            {
                _repairOrders.RunPostCommitEffect("completion offer refresh", () =>
                    _repairOrders.GenerateOffer((stationUid.Value, state), refresh: true, resetTimer: false));
                _repairOrders.RunPostCommitEffect("completion UI refresh", () => _repairOrders.RefreshStationUis(stationUid.Value));
            }
            else
                _repairOrders.RefreshStationUis(stationUid.Value);
        }
    }

    private void Fail(EntityUid console, EntityUid actor, string locKey, string reason)
    {
        _sawmill.Warning($"Repair order completion at {ToPrettyString(console)} rejected: {reason}.");
        _popup.PopupEntity(Loc.GetString(locKey), console, actor, PopupType.Medium);
    }
}
