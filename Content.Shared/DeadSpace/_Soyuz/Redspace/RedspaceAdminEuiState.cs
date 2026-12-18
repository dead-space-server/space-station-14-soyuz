// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

[Serializable, NetSerializable]
public sealed class RedspaceAdminEventEntry
{
    public readonly string Id;
    public readonly string Name;
    public readonly float MinInstability;
    public readonly float MaxInstability;
    public readonly float Weight;

    public RedspaceAdminEventEntry(string id, string name, float minInstability, float maxInstability, float weight)
    {
        Id = id;
        Name = name;
        MinInstability = minInstability;
        MaxInstability = maxInstability;
        Weight = weight;
    }
}

[Serializable, NetSerializable]
public sealed class RedspaceAdminAbilityEntry
{
    public readonly string Id;
    public readonly string Name;

    public RedspaceAdminAbilityEntry(string id, string name)
    {
        Id = id;
        Name = name;
    }
}

[Serializable, NetSerializable]
public sealed class RedspaceAdminPlayerEntry
{
    public readonly NetEntity Entity;
    public readonly string Name;
    public readonly List<string> Abilities;

    public RedspaceAdminPlayerEntry(NetEntity entity, string name, List<string> abilities)
    {
        Entity = entity;
        Name = name;
        Abilities = abilities;
    }
}

/// <summary>
/// State of the redspace admin panel.
/// </summary>
[Serializable, NetSerializable]
public sealed class RedspaceAdminEuiState : EuiStateBase
{
    public readonly bool HasScale;
    public readonly float Level;
    public readonly RedspaceState State;
    public readonly string StateName;
    public readonly bool DriftPaused;
    public readonly float NetRatePerMinute;
    public readonly RedspaceTrend Trend;
    public readonly float SlopePerMinute;
    public readonly List<RedspaceAdminEventEntry> Events;
    public readonly List<RedspaceAdminAbilityEntry> Abilities;
    public readonly List<RedspaceAdminPlayerEntry> Players;

    public RedspaceAdminEuiState(
        bool hasScale,
        float level,
        RedspaceState state,
        string stateName,
        bool driftPaused,
        float netRatePerMinute,
        RedspaceTrend trend,
        float slopePerMinute,
        List<RedspaceAdminEventEntry> events,
        List<RedspaceAdminAbilityEntry> abilities,
        List<RedspaceAdminPlayerEntry> players)
    {
        HasScale = hasScale;
        Level = level;
        State = state;
        StateName = stateName;
        DriftPaused = driftPaused;
        NetRatePerMinute = netRatePerMinute;
        Trend = trend;
        SlopePerMinute = slopePerMinute;
        Events = events;
        Abilities = abilities;
        Players = players;
    }

    public static RedspaceAdminEuiState NoScale()
    {
        return new RedspaceAdminEuiState(false, 0f, RedspaceState.Stable, string.Empty, false, 0f, RedspaceTrend.Stable, 0f,
            new List<RedspaceAdminEventEntry>(), new List<RedspaceAdminAbilityEntry>(), new List<RedspaceAdminPlayerEntry>());
    }
}

[Serializable, NetSerializable]
public sealed class RedspaceAdminRefreshMessage : EuiMessageBase
{
}

[Serializable, NetSerializable]
public sealed class RedspaceAdminSetLevelMessage : EuiMessageBase
{
    public readonly float Level;

    public RedspaceAdminSetLevelMessage(float level)
    {
        Level = level;
    }
}

[Serializable, NetSerializable]
public sealed class RedspaceAdminSetDriftPausedMessage : EuiMessageBase
{
    public readonly bool Paused;

    public RedspaceAdminSetDriftPausedMessage(bool paused)
    {
        Paused = paused;
    }
}

[Serializable, NetSerializable]
public sealed class RedspaceAdminForceEventMessage : EuiMessageBase
{
    public readonly string EventId;

    public RedspaceAdminForceEventMessage(string eventId)
    {
        EventId = eventId;
    }
}

[Serializable, NetSerializable]
public sealed class RedspaceAdminResetHistoryMessage : EuiMessageBase
{
}

[Serializable, NetSerializable]
public sealed class RedspaceAdminGrantAbilityMessage : EuiMessageBase
{
    public readonly NetEntity Target;
    public readonly string AbilityId;
    public readonly bool Permanent;
    public readonly float DurationMinutes;

    public RedspaceAdminGrantAbilityMessage(NetEntity target, string abilityId, bool permanent, float durationMinutes)
    {
        Target = target;
        AbilityId = abilityId;
        Permanent = permanent;
        DurationMinutes = durationMinutes;
    }
}

[Serializable, NetSerializable]
public sealed class RedspaceAdminRevokeAbilityMessage : EuiMessageBase
{
    public readonly NetEntity Target;
    public readonly string AbilityId;

    public RedspaceAdminRevokeAbilityMessage(NetEntity target, string abilityId)
    {
        Target = target;
        AbilityId = abilityId;
    }
}

[Serializable, NetSerializable]
public sealed class RedspaceAdminRevokeAllMessage : EuiMessageBase
{
    public readonly NetEntity Target;

    public RedspaceAdminRevokeAllMessage(NetEntity target)
    {
        Target = target;
    }
}
