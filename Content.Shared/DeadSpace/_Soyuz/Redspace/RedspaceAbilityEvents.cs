// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>Raised (broadcast) after an ability was granted.</summary>
[ByRefEvent]
public readonly record struct RedspaceAbilityGrantedEvent(EntityUid Holder, ProtoId<RedspaceAbilityPrototype> Ability);

/// <summary>Raised (broadcast) after an ability was taken away or expired.</summary>
[ByRefEvent]
public readonly record struct RedspaceAbilityRevokedEvent(EntityUid Holder, ProtoId<RedspaceAbilityPrototype> Ability);

[Serializable, NetSerializable]
public sealed partial class RedspaceAbilityRemoveDoAfterEvent : SimpleDoAfterEvent
{
}

/// <summary>Short-range blink to the targeted point.</summary>
public sealed partial class RedspaceBlinkEvent : WorldTargetActionEvent
{
}

/// <summary>Pulls an object towards the performer or pushes it away.</summary>
public sealed partial class RedspaceTelekinesisEvent : EntityTargetActionEvent
{
    [DataField]
    public bool Pull = true;

    [DataField]
    public float Speed = 12f;

    [DataField]
    public float PushDistance = 8f;
}

/// <summary>Toggles night vision.</summary>
public sealed partial class RedspaceNightVisionEvent : InstantActionEvent
{
    [DataField]
    public ProtoId<RedspaceAbilityPrototype> Ability = "SoyuzRedspaceAbilityNightVision";

    [DataField]
    public float Radius = 7f;

    [DataField]
    public float Energy = 1.2f;

    [DataField]
    public Color Color = Color.FromHex("#9CCCFF");
}

/// <summary>Tells the performer the current redspace state, recent events and hints.</summary>
public sealed partial class RedspaceWhisperAbilityEvent : InstantActionEvent
{
    [DataField]
    public int RecentMarkers = 3;

    [DataField]
    public int MaxHints = 3;

    [DataField]
    public Color Color = Color.FromHex("#B388FF");
}
