// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT

using Content.Shared.Drunk;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Nutrition.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Physiology;

[Serializable, NetSerializable]
public readonly record struct PhysiologyModifiers(float Stomach, float Hunger, float Thirst, float Drunkenness);

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SoyuzPhysiologyComponent : Component
{
    [AutoNetworkedField, ViewVariables]
    public PhysiologyModifiers Modifiers = new(1f, 1f, 1f, 1f);

    public float RateFor(ProtoId<SatiationTypePrototype> type)
    {
        if (type == SatiationSystem.Hunger)
            return Modifiers.Hunger;

        return type == SatiationSystem.Thirst ? Modifiers.Thirst : 1f;
    }
}

public sealed partial class SoyuzDrunkennessSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SoyuzPhysiologyComponent, SharedDrunkSystem.DrunkEvent>(OnDrunk);
    }

    private void OnDrunk(Entity<SoyuzPhysiologyComponent> entity, ref SharedDrunkSystem.DrunkEvent args)
    {
        // Scale only newly applied intoxication. The lightweight trait keeps its own multiplier.
        args.Duration *= entity.Comp.Modifiers.Drunkenness;
    }
}
