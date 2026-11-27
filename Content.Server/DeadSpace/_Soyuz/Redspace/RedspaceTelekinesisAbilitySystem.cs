// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Content.Shared.Throwing;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Telekinesis ability: pull an object to yourself or push it away.
/// Pull/push are two actions of the same ability that differ by the event parameters.
/// </summary>
public sealed class RedspaceTelekinesisAbilitySystem : EntitySystem
{
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly ThrowingSystem _throwing = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RedspaceAbilityHolderComponent, RedspaceTelekinesisEvent>(OnTelekinesis);
    }

    private void OnTelekinesis(Entity<RedspaceAbilityHolderComponent> ent, ref RedspaceTelekinesisEvent args)
    {
        if (args.Handled)
            return;

        var performer = args.Performer;
        var target = args.Target;

        if (target == performer ||
            !TryComp(target, out PhysicsComponent? physics) ||
            physics.BodyType != BodyType.Dynamic ||
            Transform(target).Anchored)
        {
            return;
        }

        var toPerformer = _transform.GetWorldPosition(performer) - _transform.GetWorldPosition(target);
        if (toPerformer.LengthSquared() < 0.01f)
            return;

        var direction = args.Pull
            ? toPerformer
            : -Vector2.Normalize(toPerformer) * args.PushDistance;

        _throwing.TryThrow(target, direction, args.Speed, performer);
        args.Handled = true;
    }
}
