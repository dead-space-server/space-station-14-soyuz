// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Chat.Managers;
using Content.Shared.Chat;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Content.Shared.Popups;
using Robust.Shared.Localization;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// "Redspace whisper" ability: the holder learns the current state, recent events and what may happen next.
/// </summary>
public sealed class RedspaceWhisperAbilitySystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IChatManager _chat = default!;
    [Dependency] private readonly ILocalizationManager _loc = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly RedspaceInstabilitySystem _instability = default!;
    [Dependency] private readonly RedspaceHistorySystem _history = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RedspaceAbilityHolderComponent, RedspaceWhisperAbilityEvent>(OnWhisper);
    }

    private void OnWhisper(Entity<RedspaceAbilityHolderComponent> ent, ref RedspaceWhisperAbilityEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var performer = args.Performer;

        if (!_instability.TryGetGlobal(out var scale) || !TryComp(performer, out ActorComponent? actor))
        {
            _popup.PopupEntity(Loc.GetString("redspace-whisper-ability-silence"), performer, performer);
            return;
        }

        var lines = new List<string>();

        var info = _instability.GetStateInfo(scale);
        var stateName = info == null ? string.Empty : RedspaceLoc.Resolve(_loc, info.Name);
        lines.Add(Loc.GetString("redspace-whisper-ability-state",
            ("state", stateName),
            ("level", (int) scale.Comp.Level)));

        var recent = new List<string>();
        var points = _history.GetPoints(scale.Owner);
        for (var i = points.Count - 1; i >= 0 && recent.Count < args.RecentMarkers; i--)
        {
            for (var j = points[i].Tags.Count - 1; j >= 0 && recent.Count < args.RecentMarkers; j--)
            {
                var tag = points[i].Tags[j];
                var detail = tag.Detail == null ? string.Empty : RedspaceLoc.Resolve(_loc, tag.Detail);
                recent.Add(RedspaceLoc.Resolve(_loc, tag.Text, ("detail", detail)));
            }
        }

        if (recent.Count > 0)
            lines.Add(Loc.GetString("redspace-whisper-ability-recent", ("events", string.Join("; ", recent))));

        var hints = new List<string>();
        foreach (var proto in _proto.EnumeratePrototypes<RedspaceEventPrototype>())
        {
            if (hints.Count >= args.MaxHints)
                break;

            if (RedspaceEventSelector.IsEligible(proto, scale.Comp.Level))
                hints.Add(RedspaceLoc.Resolve(_loc, proto.Name));
        }

        if (hints.Count > 0)
            lines.Add(Loc.GetString("redspace-whisper-ability-hints", ("events", string.Join(", ", hints))));

        var text = string.Join('\n', lines);
        var wrapped = Loc.GetString("redspace-whisper-wrap", ("message", FormattedMessage.EscapeText(text)));

        _chat.ChatMessageToOne(
            ChatChannel.Local,
            text,
            wrapped,
            EntityUid.Invalid,
            false,
            actor.PlayerSession.Channel,
            args.Color);
    }
}
