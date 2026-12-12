// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT

using System.Linq;
using Content.Server.Atmos.Components;
using Content.Shared.Armor;
using Content.Shared.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.Contraband;
using Content.Shared.DeadSpace._Soyuz.MilitiaOperations;
using Content.Shared.EntityTable;
using Content.Shared.Fluids.Components;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mobs;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.MilitiaOperations;

public sealed partial class MilitiaOperationSystem
{
    [Dependency] private readonly EntityTableSystem _operationLootTables = default!;
    private static readonly EntProtoId DeathLootCase = "MilitiaOperationLootCase";
    private static readonly EntProtoId PremiumDeathLootCase = "MilitiaOperationPremiumLootCase";
    private const double DeathLootCaseChance = 0.45;
    private const double PremiumDeathLootCaseChance = 0.10;

    private void OnActorDeathLoot(EntityUid uid, MilitiaOperationActorComponent actor, MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || actor.PendingDeathLootCase is not { } lootCase)
            return;

        actor.PendingDeathLootCase = null;
        if (TerminatingOrDeleted(uid) ||
            EntityManager.IsQueuedForDeletion(uid) || !TryComp<MilitiaOperationEnemyComponent>(uid, out var owner) ||
            owner.Operation == Guid.Empty || !IsActive(owner.Controller, owner.Operation) ||
            Transform(uid).MapUid is not { } map || TerminatingOrDeleted(map))
            return;

        SpawnNextToOrDrop(lootCase, uid);
    }

    private void RegisterRestrictedGear(EntityUid item, MilitiaContrabandKind kind)
    {
        var gear = EnsureComp<MilitiaRestrictedGearComponent>(item);
        // Repeated traversal must not issue a second receipt or revive surrendered equipment.
        if (gear.Surrendered || _redeemedContraband.Contains(gear.Serial) ||
            _issuedContraband.TryGetValue(gear.Serial, out var issued) && issued == item)
            return;
        gear.Kind = kind;
        gear.Serial = Guid.NewGuid();
        _issuedContraband.Add(gear.Serial, item);
        if (kind == MilitiaContrabandKind.Hypospray)
            RemComp<SpillableComponent>(item);
        Dirty(item, gear);
    }

    /// <summary>
    /// Called once, on the isolated preparation map, after the mapped containers have been filled.
    /// Never register items merely because a player brings them aboard the operation shuttle.
    /// </summary>
    private void PrepareOperationLoot(EntityUid root, MilitiaOperationConfigPrototype config, Random random)
    {
        var pending = new Stack<EntityUid>();
        pending.Push(root);
        while (pending.TryPop(out var item))
        {
            if (TerminatingOrDeleted(item) || !TryComp(item, out TransformComponent? xform))
                continue;
            if (TryComp<MilitiaOperationLootCacheComponent>(item, out var cache))
            {
                // The cache replaces its marker with a sibling, outside the pending biocode traversal.
                var drop = _operationLootTables.GetSpawns(_prototypes.Index(cache.Table), random).Single();
                var loot = Spawn(drop, xform.Coordinates);
                _transform.SetLocalRotation(loot, xform.LocalRotation);
                Del(item);
                continue;
            }
            if (MapContrabandKind(item, config) is { } kind)
                RegisterRestrictedGear(item, kind);
            // Transform children include storage contents, gun magazines and attached suit helmets.
            var children = xform.ChildEnumerator;
            while (children.MoveNext(out var child))
                pending.Push(child);
        }
    }

    private MilitiaContrabandKind? MapContrabandKind(EntityUid item, MilitiaOperationConfigPrototype config)
    {
        // Attached helmets deliberately have no ItemComponent, but belong to the surrendered suit.
        if (MetaData(item).EntityPrototype is { } prototype && config.MapContraband.TryGetValue(prototype.ID, out var kind))
            return kind;
        if (!HasComp<ItemComponent>(item) || !HasComp<ContrabandComponent>(item))
            return null;
        if (HasComp<GunComponent>(item))
            return MilitiaContrabandKind.Firearm;
        if (HasComp<MagbootsComponent>(item))
            return MilitiaContrabandKind.Boots;
        if (!HasComp<ArmorComponent>(item) || !TryComp<ClothingComponent>(item, out var clothing))
            return null;
        if ((clothing.Slots & SlotFlags.HEAD) != 0)
            return MilitiaContrabandKind.Helmet;
        // Ordinary armored coats remain usable. Only pressure-protective suits are locked.
        return (clothing.Slots & SlotFlags.OUTERCLOTHING) != 0 && HasComp<PressureProtectionComponent>(item)
            ? MilitiaContrabandKind.Armor : null;
    }
}

[RegisterComponent]
public sealed partial class MilitiaOperationLootCacheComponent : Component
{
    [DataField(required: true)]
    public ProtoId<EntityTablePrototype> Table;
}
