// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Content.Shared.DeadSpace._Soyuz.Credits;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.IoC;

namespace Content.Client.DeadSpace._Soyuz.Credits;

public sealed partial class CreditGhostSkinSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CreditGhostSkinComponent, ComponentStartup>((uid, comp, _) => Apply(uid, comp));
        SubscribeLocalEvent<CreditGhostSkinComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Apply(uid, comp));
    }

    private void Apply(EntityUid uid, CreditGhostSkinComponent comp)
    {
        if (comp.State == string.Empty || !TryComp(uid, out SpriteComponent? sprite))
            return;

        _sprite.LayerSetRsi((uid, sprite), 0, comp.Rsi, comp.State);
    }
}