// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DeadSpace._Soyuz.Cyberware;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Cyberware;

/// <summary>Лечит носителя регенерации по таймеру, не тратя лечение на типы урона, которых у него нет.</summary>
public sealed partial class SoyuzCyberwareRegenerationSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<SoyuzCyberwareRegenerationComponent, DamageableComponent, MobStateComponent>();

        while (query.MoveNext(out var uid, out var comp, out var damageable, out var mob))
        {
            if (now < comp.NextTick)
                continue;

            comp.NextTick = now + TimeSpan.FromSeconds(Math.Max(comp.Interval, 0.1f));

            if (!comp.AllowedStates.Contains(mob.CurrentState))
                continue;

            var heal = SoyuzBuildHeal(comp, damageable);

            if (heal.Empty)
                continue;

            _damageable.TryChangeDamage(uid, heal, true, false);
        }
    }

    private DamageSpecifier SoyuzBuildHeal(SoyuzCyberwareRegenerationComponent comp, DamageableComponent damageable)
    {
        var heal = new DamageSpecifier();

        foreach (var (groupId, amount) in comp.Groups)
        {
            if (!_proto.TryIndex(groupId, out var group))
                continue;

            var damaged = new List<string>();

            foreach (var type in group.DamageTypes)
            {
                var id = type.ToString();

                if (damageable.Damage.DamageDict.TryGetValue(id, out var value) && value > FixedPoint2.Zero)
                    damaged.Add(id);
            }

            if (damaged.Count == 0)
                continue;

            var share = amount / damaged.Count;

            foreach (var id in damaged)
            {
                SoyuzAddHeal(heal, damageable, id, share);
            }
        }

        foreach (var (typeId, amount) in comp.Types)
        {
            SoyuzAddHeal(heal, damageable, typeId.ToString(), amount);
        }

        return heal;
    }

    private static void SoyuzAddHeal(DamageSpecifier heal, DamageableComponent damageable, string type, float amount)
    {
        if (!damageable.Damage.DamageDict.TryGetValue(type, out var current) || current <= FixedPoint2.Zero)
            return;

        var value = FixedPoint2.Min(current, FixedPoint2.New(amount));
        heal.DamageDict[type] = heal.DamageDict.TryGetValue(type, out var old) ? old - value : -value;
    }
}
