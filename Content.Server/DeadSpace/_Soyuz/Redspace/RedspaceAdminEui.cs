// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Globalization;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Content.Shared.Eui;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Admin panel of the redspace system: level, drift, events, history and abilities of players.
/// Every message is checked against the admin flags again on the server.
/// </summary>
public sealed class RedspaceAdminEui : BaseEui
{
    private const AdminFlags RequiredFlags = AdminFlags.Fun;
    private const float MinDurationMinutes = 0.5f;
    private const float MaxDurationMinutes = 120f;

    [Dependency] private readonly IEntityManager _entities = default!;
    [Dependency] private readonly IEntitySystemManager _systems = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly ILocalizationManager _loc = default!;
    [Dependency] private readonly IAdminManager _admin = default!;
    [Dependency] private readonly IAdminLogManager _adminLog = default!;

    public RedspaceAdminEui()
    {
        IoCManager.InjectDependencies(this);
    }

    public override void Opened()
    {
        base.Opened();
        StateDirty();
    }

    public override EuiStateBase GetNewState()
    {
        var instability = _systems.GetEntitySystem<RedspaceInstabilitySystem>();
        if (!instability.TryGetGlobal(out var scale))
            return RedspaceAdminEuiState.NoScale();

        var info = instability.GetStateInfo(scale);
        var stateName = info == null ? string.Empty : RedspaceLoc.Resolve(_loc, info.Name);

        var trend = RedspaceTrend.Stable;
        var slope = 0f;
        if (_entities.TryGetComponent(scale.Owner, out RedspaceForecastComponent? forecast))
        {
            trend = forecast.Trend;
            slope = forecast.SlopePerMinute;
        }

        var events = new List<RedspaceAdminEventEntry>();
        foreach (var proto in _proto.EnumeratePrototypes<RedspaceEventPrototype>())
        {
            events.Add(new RedspaceAdminEventEntry(
                proto.ID,
                RedspaceLoc.Resolve(_loc, proto.Name),
                proto.MinInstability,
                proto.MaxInstability,
                proto.Weight));
        }

        events.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));

        var abilities = new List<RedspaceAdminAbilityEntry>();
        foreach (var proto in _proto.EnumeratePrototypes<RedspaceAbilityPrototype>())
        {
            abilities.Add(new RedspaceAdminAbilityEntry(proto.ID, RedspaceLoc.Resolve(_loc, proto.Name)));
        }

        abilities.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));

        return new RedspaceAdminEuiState(
            true,
            scale.Comp.Level,
            scale.Comp.State,
            stateName,
            scale.Comp.DriftPaused,
            scale.Comp.NetRatePerMinute,
            trend,
            slope,
            events,
            abilities,
            GetPlayers());
    }

    private List<RedspaceAdminPlayerEntry> GetPlayers()
    {
        var players = new List<RedspaceAdminPlayerEntry>();
        var query = _entities.EntityQueryEnumerator<ActorComponent, MetaDataComponent>();

        while (query.MoveNext(out var uid, out var actor, out var meta))
        {
            var held = new List<string>();
            if (_entities.TryGetComponent(uid, out RedspaceAbilityHolderComponent? holder))
            {
                foreach (var ability in holder.Abilities)
                {
                    if (!_proto.TryIndex(ability.Ability, out var proto))
                        continue;

                    var kind = _loc.GetString(ability.IsPermanent ? "redspace-ability-kind-permanent" : "redspace-ability-kind-temporary");
                    held.Add($"{RedspaceLoc.Resolve(_loc, proto.Name)} ({kind})");
                }
            }

            players.Add(new RedspaceAdminPlayerEntry(
                _entities.GetNetEntity(uid),
                $"{meta.EntityName} ({actor.PlayerSession.Name})",
                held));
        }

        players.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return players;
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        if (!_admin.HasAdminFlag(Player, RequiredFlags))
            return;

        switch (msg)
        {
            case RedspaceAdminSetLevelMessage setLevel:
                SetLevel(setLevel.Level);
                break;
            case RedspaceAdminSetDriftPausedMessage setPaused:
                SetDriftPaused(setPaused.Paused);
                break;
            case RedspaceAdminForceEventMessage forceEvent:
                ForceEvent(forceEvent.EventId);
                break;
            case RedspaceAdminResetHistoryMessage:
                ResetHistory();
                break;
            case RedspaceAdminGrantAbilityMessage grant:
                Grant(grant);
                break;
            case RedspaceAdminRevokeAbilityMessage revoke:
                Revoke(revoke);
                break;
            case RedspaceAdminRevokeAllMessage revokeAll:
                RevokeAll(revokeAll);
                break;
        }

        StateDirty();
    }

    private bool TryGetScale(out Entity<RedspaceInstabilityComponent> scale)
    {
        return _systems.GetEntitySystem<RedspaceInstabilitySystem>().TryGetGlobal(out scale);
    }

    private bool TryGetTarget(NetEntity net, out EntityUid target)
    {
        target = default;
        if (!_entities.TryGetEntity(net, out var uid) || !_entities.EntityExists(uid.Value))
            return false;

        target = uid.Value;
        return true;
    }

    private void Log(string action)
    {
        _adminLog.Add(LogType.AdminCommands, LogImpact.High, $"{Player.Name} used the redspace admin panel: {action}");
    }

    private void SetLevel(float level)
    {
        if (!float.IsFinite(level) || !TryGetScale(out var scale))
            return;

        level = RedspaceMath.Clamp(level);
        _systems.GetEntitySystem<RedspaceInstabilitySystem>().SetLevel(scale, level);
        _systems.GetEntitySystem<RedspaceHistorySystem>().AddMarker(
            scale.Owner,
            RedspaceMarkerKind.Admin,
            "redspace-marker-admin-level",
            level.ToString("F1", CultureInfo.InvariantCulture));

        Log($"set level to {level.ToString("F1", CultureInfo.InvariantCulture)}");
    }

    private void SetDriftPaused(bool paused)
    {
        if (!TryGetScale(out var scale))
            return;

        _systems.GetEntitySystem<RedspaceInstabilitySystem>().SetDriftPaused(scale, paused);
        _systems.GetEntitySystem<RedspaceHistorySystem>().AddMarker(
            scale.Owner,
            RedspaceMarkerKind.Admin,
            paused ? "redspace-marker-admin-drift-paused" : "redspace-marker-admin-drift-resumed");

        Log(paused ? "paused drift" : "resumed drift");
    }

    private void ForceEvent(string eventId)
    {
        if (!TryGetScale(out var scale) || !_proto.HasIndex<RedspaceEventPrototype>(eventId))
            return;

        if (_systems.GetEntitySystem<RedspaceEventSchedulerSystem>().TryStartEvent(scale.Owner, eventId))
            Log($"started event {eventId}");
    }

    private void ResetHistory()
    {
        if (!TryGetScale(out var scale))
            return;

        var history = _systems.GetEntitySystem<RedspaceHistorySystem>();
        history.Clear(scale.Owner);
        _systems.GetEntitySystem<RedspaceForecastSystem>().ForceRecompute(scale.Owner);
        history.AddMarker(scale.Owner, RedspaceMarkerKind.Admin, "redspace-marker-admin-history-reset");

        Log("reset history");
    }

    private void Grant(RedspaceAdminGrantAbilityMessage msg)
    {
        if (!TryGetTarget(msg.Target, out var target) || !_proto.HasIndex<RedspaceAbilityPrototype>(msg.AbilityId))
            return;

        var minutes = float.IsFinite(msg.DurationMinutes)
            ? Math.Clamp(msg.DurationMinutes, MinDurationMinutes, MaxDurationMinutes)
            : MinDurationMinutes;

        var granted = _systems.GetEntitySystem<RedspaceAbilitySystem>()
            .TryGrant(target, msg.AbilityId, msg.Permanent, TimeSpan.FromMinutes(minutes));

        if (granted)
            Log($"granted {msg.AbilityId} to {target} (permanent: {msg.Permanent})");
    }

    private void Revoke(RedspaceAdminRevokeAbilityMessage msg)
    {
        if (!TryGetTarget(msg.Target, out var target))
            return;

        if (_systems.GetEntitySystem<RedspaceAbilitySystem>().Revoke(target, msg.AbilityId))
            Log($"revoked {msg.AbilityId} from {target}");
    }

    private void RevokeAll(RedspaceAdminRevokeAllMessage msg)
    {
        if (!TryGetTarget(msg.Target, out var target))
            return;

        if (_systems.GetEntitySystem<RedspaceAbilitySystem>().RevokeAll(target) > 0)
            Log($"revoked all abilities from {target}");
    }
}
