// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT

using System.Buffers.Binary;
using System.Security.Cryptography;
using Content.Server.Traits;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Cloning.Events;
using Content.Shared.DeadSpace.NicotineAddiction;
using Content.Shared.DeadSpace._Soyuz.Physiology;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Sprite;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.Physiology;

public sealed partial class SoyuzPhysiologySystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedScaleVisualsSystem _scale = default!;
    [Dependency] private SatiationSystem _satiation = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawn, after: [typeof(TraitSystem)]);
        SubscribeLocalEvent<SoyuzPhysiologyComponent, CloningEvent>(OnClone);
    }

    internal void OnSpawn(PlayerSpawnCompleteEvent args)
    {
        var mob = args.Mob;
        if (!TryComp<HumanoidAppearanceComponent>(mob, out var appearance) ||
            appearance.Species != args.Profile.Species ||
            !_prototypes.Resolve(appearance.Species, out var species) ||
            !species.RoundStart || species.ID == "IPC")
            return;

        // Height traits change both axes. Species such as dwarves have their own vertical scale.
        var scale = _scale.GetSpriteScale(mob);
        var height = scale.X == scale.Y ? scale.Y : 1f;
        var modifiers = PhysiologyRules.Calculate(args.Player.UserId.UserId, args.Profile.SoyuzProfileId,
            species, appearance.Age, appearance.Sex, height, HasComp<NicotineAddictionComponent>(mob));
        Apply(mob, modifiers);
    }

    private void OnClone(Entity<SoyuzPhysiologyComponent> original, ref CloningEvent args)
    {
        if (TryComp<HumanoidAppearanceComponent>(original.Owner, out var source) &&
            TryComp<HumanoidAppearanceComponent>(args.CloneUid, out var clone) &&
            source.Species == clone.Species)
            Apply(args.CloneUid, original.Comp.Modifiers);
    }

    private void Apply(EntityUid mob, PhysiologyModifiers modifiers)
    {
        if (HasComp<SoyuzPhysiologyComponent>(mob) || !TryComp<BodyComponent>(mob, out var body))
            return;

        var physiology = AddComp<SoyuzPhysiologyComponent>(mob);
        physiology.Modifiers = modifiers;
        Dirty(mob, physiology);

        // Recompute rate and threshold deadlines without changing current reserves.
        if (TryComp<SatiationComponent>(mob, out var needs))
        {
            _satiation.ModifyValue((mob, needs), SatiationSystem.Hunger, 0f);
            _satiation.ModifyValue((mob, needs), SatiationSystem.Thirst, 0f);
        }

        foreach (var organ in _body.GetBodyOrganEntityComps<StomachComponent>((mob, body)))
        {
            if (!_solutions.TryGetSolution(organ.Owner, StomachSystem.DefaultSolutionName, out var stomach, out var solution))
                continue;

            var capacity = FixedPoint2.Max(solution.Volume, solution.MaxVolume * modifiers.Stomach);
            _solutions.SetCapacity(stomach.Value, capacity);
        }
    }
}

internal static class PhysiologyRules
{
    public static PhysiologyModifiers Calculate(Guid userId, int profileId, SpeciesPrototype species,
        int age, Sex sex, float scale, bool nicotine)
    {
        var id = species.ID;
        if (id == "IPC")
            return new(1f, 1f, 1f, 1f);

        // Fixed byte order and independent samples keep the same rolls across restarts and profile edits.
        Span<byte> key = stackalloc byte[20];
        userId.TryWriteBytes(key);
        BinaryPrimitives.WriteInt32LittleEndian(key[16..], profileId);
        Span<byte> rolls = stackalloc byte[32];
        SHA256.HashData(key, rolls);

        var ageless = id is "Diona" or "SlimePerson";
        var stage = ageless ? 0 : AgeStage(species, age);
        var sexFactor = ageless || id is "Vox" or "Arachnid" ? 0 : sex switch
        {
            Sex.Male => 1,
            Sex.Female => -1,
            _ => 0,
        };

        // ScaleLow, ScaleHigh and ScaleGiant are 0.9, 1.075 and 1.15 respectively.
        var height = Math.Clamp((scale - 1f) / (scale < 1f ? 0.10f : 0.15f), -1f, 1f);
        var smoking = nicotine ? 3f : 0f;
        var spread = id == "SlimePerson" ? 0.5f : 1f;
        var needs = id switch
        {
            "Diona" => 0.5f,
            "Xenomorph" => 0.25f,
            _ => spread,
        };
        var alcohol = id switch
        {
            "Dwarf" => 0.5f,
            "Xenomorph" => 0f,
            _ => spread,
        };

        return new PhysiologyModifiers(
            Factor(3 * sexFactor + 12 * height, 25, rolls[0], spread),
            Factor(3 * sexFactor + 6 * height - 3 * stage - smoking, 20, rolls[1], needs),
            Factor(2 * sexFactor + 6 * height - 2 * stage + smoking, 20, rolls[2], needs),
            Factor(-5 * sexFactor + 6 * stage, 40, rolls[3], alcohol));
    }

    // Split the species' middle-age interval into young adult, middle-aged and mature.
    public static int AgeStage(SpeciesPrototype species, int age)
    {
        age = Math.Clamp(age, species.MinAge, species.MaxAge);
        if (age < species.YoungAge)
            return -2;
        if (age >= species.OldAge)
            return 2;

        return 3 * (age - species.YoungAge) / (species.OldAge - species.YoungAge) - 1;
    }

    private static float Factor(float personal, int limit, byte roll, float spread)
    {
        var chosen = Math.Clamp(personal, -0.6f * limit, 0.6f * limit);
        var random = (2f * roll / byte.MaxValue - 1f) * 0.4f * limit;
        return 1f + (chosen + random) * spread / 100f;
    }
}
