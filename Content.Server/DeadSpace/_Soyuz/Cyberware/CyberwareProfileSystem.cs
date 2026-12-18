// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using Content.Shared.DeadSpace._Soyuz.Cyberware;
using Content.Shared.Humanoid;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.Cyberware;

/// <summary>Единое место, где определяется, сколько у тела человечности и слотов: профиль сущности, затем профиль расы, затем значения по умолчанию.</summary>
public sealed partial class SoyuzCyberwareProfileSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;

    private readonly Dictionary<string, SoyuzCyberwareSpeciesPrototype> _species = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(SoyuzOnPrototypesReloaded);
        SoyuzRebuild();
    }

    private void SoyuzOnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<SoyuzCyberwareSpeciesPrototype>())
            SoyuzRebuild();
    }

    private void SoyuzRebuild()
    {
        _species.Clear();

        foreach (var profile in _proto.EnumeratePrototypes<SoyuzCyberwareSpeciesPrototype>())
        {
            _species[profile.Species.Id] = profile;
        }
    }

    public SoyuzCyberwareSpeciesPrototype? SoyuzGetSpeciesProfile(EntityUid body)
    {
        if (!TryComp<HumanoidAppearanceComponent>(body, out var humanoid))
            return null;

        return _species.TryGetValue(humanoid.Species.Id, out var profile) ? profile : null;
    }

    public bool SoyuzIsHumanityEnabled(EntityUid body)
    {
        if (TryComp<SoyuzCyberwareProfileComponent>(body, out var own) && own.HumanityEnabled is { } enabled)
            return enabled;

        var species = SoyuzGetSpeciesProfile(body);
        return species == null || species.HumanityEnabled;
    }

    public float? SoyuzGetMaxHumanity(EntityUid body)
    {
        if (TryComp<SoyuzCyberwareProfileComponent>(body, out var own) && own.MaxHumanity is { } max)
            return max;

        return SoyuzGetSpeciesProfile(body)?.MaxHumanity;
    }

    /// <summary>Вместимость слота и число закрытых ячеек для этого тела.</summary>
    public (int Capacity, int Locked) SoyuzGetSlot(EntityUid body, SoyuzCyberwareSlotPrototype slot)
    {
        var capacity = slot.Capacity;
        var locked = slot.LockedSlots;

        var species = SoyuzGetSpeciesProfile(body);
        if (species != null && species.Slots.TryGetValue(slot.ID, out var speciesOverride))
            SoyuzApply(speciesOverride, ref capacity, ref locked);

        if (TryComp<SoyuzCyberwareProfileComponent>(body, out var own) && own.Slots.TryGetValue(slot.ID, out var ownOverride))
            SoyuzApply(ownOverride, ref capacity, ref locked);

        capacity = Math.Max(capacity, 0);
        locked = Math.Clamp(locked, 0, capacity);
        return (capacity, locked);
    }

    private static void SoyuzApply(SoyuzCyberwareSlotOverride slotOverride, ref int capacity, ref int locked)
    {
        if (slotOverride.Capacity is { } newCapacity)
            capacity = newCapacity;

        if (slotOverride.LockedSlots is { } newLocked)
            locked = newLocked;
    }
}
