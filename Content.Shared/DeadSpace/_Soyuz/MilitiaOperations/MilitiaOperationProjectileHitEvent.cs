// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT

using Content.Shared.Damage;
using Robust.Shared.GameObjects;

namespace Content.Shared.DeadSpace._Soyuz.MilitiaOperations;

[ByRefEvent]
public readonly record struct MilitiaOperationProjectileHitEvent(
    EntityUid Projectile,
    EntityUid? Shooter,
    EntityUid? Weapon,
    DamageSpecifier Damage);