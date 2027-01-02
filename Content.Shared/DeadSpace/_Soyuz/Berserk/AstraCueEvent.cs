using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Berserk;

[Serializable, NetSerializable]
public enum AstraCue : byte { Inject, Start, Cool, Blood }

[Serializable, NetSerializable]
public sealed class AstraCueEvent : EntityEventArgs
{
    public readonly NetEntity Target;
    public readonly AstraCue Cue;

    public AstraCueEvent(NetEntity target, AstraCue cue)
    {
        Target = target;
        Cue = cue;
    }
}
