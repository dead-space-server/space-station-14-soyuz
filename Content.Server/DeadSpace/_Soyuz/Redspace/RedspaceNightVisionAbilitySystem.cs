// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Redspace;
using Robust.Shared.GameObjects;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Night vision ability, toggled by an action. Implemented as a personal light around the holder.
/// </summary>
public sealed class RedspaceNightVisionAbilitySystem : EntitySystem
{
    [Dependency] private readonly SharedPointLightSystem _pointLight = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RedspaceAbilityHolderComponent, RedspaceNightVisionEvent>(OnToggle);
        SubscribeLocalEvent<RedspaceAbilityRevokedEvent>(OnRevoked);
    }

    private void OnToggle(Entity<RedspaceAbilityHolderComponent> ent, ref RedspaceNightVisionEvent args)
    {
        if (args.Handled)
            return;

        var uid = args.Performer;

        if (HasComp<RedspaceNightVisionActiveComponent>(uid))
        {
            Disable(uid);
        }
        else
        {
            var hadLight = HasComp<SharedPointLightComponent>(uid);
            var light = _pointLight.EnsureLight(uid);
            _pointLight.SetRadius(uid, args.Radius, light);
            _pointLight.SetEnergy(uid, args.Energy, light);
            _pointLight.SetColor(uid, args.Color, light);
            _pointLight.SetEnabled(uid, true, light);

            var active = EnsureComp<RedspaceNightVisionActiveComponent>(uid);
            active.Ability = args.Ability;
            active.AddedLight = !hadLight;
        }

        args.Handled = true;
    }

    private void OnRevoked(ref RedspaceAbilityRevokedEvent args)
    {
        if (TryComp(args.Holder, out RedspaceNightVisionActiveComponent? active) && active.Ability == args.Ability)
            Disable(args.Holder);
    }

    private void Disable(EntityUid uid)
    {
        if (!TryComp(uid, out RedspaceNightVisionActiveComponent? active))
            return;

        if (active.AddedLight)
            RemComp<SharedPointLightComponent>(uid);
        else
            _pointLight.SetEnabled(uid, false);

        RemComp<RedspaceNightVisionActiveComponent>(uid);
    }
}
