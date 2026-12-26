using System;
using Content.Shared.Actions;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Marta;

public sealed partial class SoyuzMartaCallActionEvent : InstantActionEvent
{
}

public sealed partial class SoyuzMartaDismissActionEvent : InstantActionEvent
{
}

/// <summary>
/// Серверное событие: сессия наставничества засчитана, credits уже ограничены суточным лимитом
/// </summary>
public sealed class SoyuzMartaSessionCompletedEvent : EntityEventArgs
{
    public readonly NetUserId Mentor;
    public readonly NetUserId Mentee;
    public readonly int Credits;
    public readonly TimeSpan Duration;

    public SoyuzMartaSessionCompletedEvent(NetUserId mentor, NetUserId mentee, int credits, TimeSpan duration)
    {
        Mentor = mentor;
        Mentee = mentee;
        Credits = credits;
        Duration = duration;
    }
}

[Serializable, NetSerializable]
public sealed class SoyuzMartaRequestNotifyEvent : EntityEventArgs
{
    public readonly int Id;
    public readonly string Mentee;
    public readonly string Role;
    public readonly double RoleHours;
    public readonly bool Highlight;
    public readonly int TtlSeconds;

    public SoyuzMartaRequestNotifyEvent(int id, string mentee, string role, double roleHours, bool highlight, int ttlSeconds)
    {
        Id = id;
        Mentee = mentee;
        Role = role;
        RoleHours = roleHours;
        Highlight = highlight;
        TtlSeconds = ttlSeconds;
    }
}

[Serializable, NetSerializable]
public sealed class SoyuzMartaRequestClosedEvent : EntityEventArgs
{
    public readonly int Id;

    public SoyuzMartaRequestClosedEvent(int id)
    {
        Id = id;
    }
}

[Serializable, NetSerializable]
public sealed class SoyuzMartaAcceptEvent : EntityEventArgs
{
    public readonly int Id;

    public SoyuzMartaAcceptEvent(int id)
    {
        Id = id;
    }
}

[Serializable, NetSerializable]
public sealed class SoyuzMartaSessionEvent : EntityEventArgs
{
    public readonly bool Active;
    public readonly bool IsMentor;
    public readonly string Partner;
    public readonly string Role;

    public SoyuzMartaSessionEvent(bool active, bool isMentor, string partner, string role)
    {
        Active = active;
        IsMentor = isMentor;
        Partner = partner;
        Role = role;
    }
}

[Serializable, NetSerializable]
public sealed class SoyuzMartaChatEvent : EntityEventArgs
{
    public readonly string Text;

    public SoyuzMartaChatEvent(string text)
    {
        Text = text;
    }
}

[Serializable, NetSerializable]
public sealed class SoyuzMartaPingEvent : EntityEventArgs
{
    public readonly NetCoordinates Coordinates;

    public SoyuzMartaPingEvent(NetCoordinates coordinates)
    {
        Coordinates = coordinates;
    }
}

[Serializable, NetSerializable]
public sealed class SoyuzMartaMarkerEvent : EntityEventArgs
{
    public readonly NetCoordinates Coordinates;

    public SoyuzMartaMarkerEvent(NetCoordinates coordinates)
    {
        Coordinates = coordinates;
    }
}

[Serializable, NetSerializable]
public sealed class SoyuzMartaEndEvent : EntityEventArgs
{
}

[Serializable, NetSerializable]
public sealed class SoyuzMartaReportEvent : EntityEventArgs
{
}

[Serializable, NetSerializable]
public sealed class SoyuzMartaRateRequestEvent : EntityEventArgs
{
}

[Serializable, NetSerializable]
public sealed class SoyuzMartaRateEvent : EntityEventArgs
{
    public readonly bool Good;

    public SoyuzMartaRateEvent(bool good)
    {
        Good = good;
    }
}
