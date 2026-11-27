// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Redspace;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Teleportation ability: short-range blink. Range, obstruction checks and cooldown are set on the action prototype.
/// </summary>
public sealed class RedspaceTeleportAbilitySystem : EntitySystem
{
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RedspaceAbilityHolderComponent, RedspaceBlinkEvent>(OnBlink);
    }

    private void OnBlink(Entity<RedspaceAbilityHolderComponent> ent, ref RedspaceBlinkEvent args)
    {
        if (args.Handled)
            return;

        _transform.SetCoordinates(args.Performer, args.Target);
        _transform.AttachToGridOrMap(args.Performer);
        args.Handled = true;
    }
}
