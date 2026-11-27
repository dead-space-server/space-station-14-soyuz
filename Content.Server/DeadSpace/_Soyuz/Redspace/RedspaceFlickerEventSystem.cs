// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Server.Light.EntitySystems;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Content.Shared.GameTicking.Components;
using Content.Shared.Light.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Redspace event: part of the station lights flickers for a while.
/// </summary>
public sealed class RedspaceFlickerEventSystem : GameRuleSystem<RedspaceFlickerEventComponent>
{
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly PoweredLightSystem _poweredLight = default!;

    protected override void Started(EntityUid uid, RedspaceFlickerEventComponent component, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, component, gameRule, args);

        var candidates = new List<(EntityUid Uid, PoweredLightComponent Comp)>();
        var query = EntityQueryEnumerator<PoweredLightComponent, TransformComponent>();
        while (query.MoveNext(out var light, out var lightComp, out var xform))
        {
            if (xform.GridUid != null)
                candidates.Add((light, lightComp));
        }

        _random.Shuffle(candidates);

        foreach (var (light, lightComp) in candidates)
        {
            if (component.Lights.Count >= component.MaxLights)
                break;

            if (!_random.Prob(component.LightFraction))
                continue;

            _poweredLight.ToggleBlinkingLight(light, lightComp, true);
            component.Lights.Add(light);
        }

        component.EndTime = _timing.CurTime + component.Duration;
    }

    protected override void ActiveTick(EntityUid uid, RedspaceFlickerEventComponent component, GameRuleComponent gameRule, float frameTime)
    {
        base.ActiveTick(uid, component, gameRule, frameTime);

        if (_timing.CurTime < component.EndTime)
            return;

        foreach (var light in component.Lights)
        {
            if (TryComp(light, out PoweredLightComponent? lightComp))
                _poweredLight.ToggleBlinkingLight(light, lightComp, false);
        }

        component.Lights.Clear();
        GameTicker.EndGameRule(uid, gameRule);
    }
}
