// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Chat.Systems;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Announces state changes of the scale to the whole station. Rising transitions are always announced,
/// falling ones at most once per cooldown.
/// </summary>
public sealed class RedspaceAnnouncementSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly ILocalizationManager _loc = default!;
    [Dependency] private readonly ChatSystem _chat = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RedspaceAnnouncementComponent, RedspaceStateChangedEvent>(OnStateChanged);
    }

    private void OnStateChanged(Entity<RedspaceAnnouncementComponent> ent, ref RedspaceStateChangedEvent args)
    {
        var comp = ent.Comp;
        if (!comp.Enabled || !comp.States.TryGetValue(args.NewState, out var entry))
            return;

        var rising = args.NewState > args.OldState;
        var now = _timing.CurTime;

        if (!rising)
        {
            if (now < comp.NextFalling)
                return;

            comp.NextFalling = now + comp.FallingCooldown;
        }

        var template = entry.GetMessage(rising);
        if (template == null)
            return;

        RedspaceStateInfo? info = null;
        if (TryComp(ent.Owner, out RedspaceInstabilityComponent? instability) &&
            _proto.TryIndex(instability.Thresholds, out var thresholds))
        {
            info = thresholds.GetInfo(args.NewState);
        }

        var stateName = info == null ? string.Empty : RedspaceLoc.Resolve(_loc, info.Name);
        var message = RedspaceLoc.Resolve(_loc, template, ("level", (int) args.Level), ("state", stateName));
        var sender = RedspaceLoc.Resolve(_loc, comp.Sender);

        _chat.DispatchGlobalAnnouncement(message, sender, rising && entry.PlaySound, entry.Sound, info?.Color);
    }
}
