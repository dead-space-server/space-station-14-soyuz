// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Chat.Managers;
using Content.Server.GameTicking.Rules;
using Content.Shared.Chat;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Content.Shared.GameTicking.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Localization;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Redspace event: a few living players receive a whisper in their chat.
/// </summary>
public sealed class RedspaceWhisperEventSystem : GameRuleSystem<RedspaceWhisperEventComponent>
{
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IChatManager _chat = default!;
    [Dependency] private readonly ILocalizationManager _loc = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;

    protected override void ActiveTick(EntityUid uid, RedspaceWhisperEventComponent component, GameRuleComponent gameRule, float frameTime)
    {
        base.ActiveTick(uid, component, gameRule, frameTime);

        if (component.Triggered)
            return;

        component.Triggered = true;

        if (component.Messages.Count > 0)
        {
            var targets = new List<ICommonSession>();
            var query = EntityQueryEnumerator<ActorComponent, MobStateComponent>();
            while (query.MoveNext(out var entity, out var actor, out var mobState))
            {
                if (_mobState.IsAlive(entity, mobState))
                    targets.Add(actor.PlayerSession);
            }

            _random.Shuffle(targets);

            var count = Math.Min(targets.Count, _random.Next(component.MinTargets, component.MaxTargets + 1));
            for (var i = 0; i < count; i++)
            {
                var text = RedspaceLoc.Resolve(_loc, _random.Pick(component.Messages));
                var wrapped = Loc.GetString("redspace-whisper-wrap", ("message", FormattedMessage.EscapeText(text)));

                _chat.ChatMessageToOne(
                    ChatChannel.Local,
                    text,
                    wrapped,
                    EntityUid.Invalid,
                    false,
                    targets[i].Channel,
                    component.Color);
            }
        }

        GameTicker.EndGameRule(uid, gameRule);
    }
}
