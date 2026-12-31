// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Atmos;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Reactions;
using JetBrains.Annotations;

namespace Content.Server.DeadSpace._Soyuz.Atmos.Reactions;

/// <summary>Stoichiometric production, with separate rate and product yield modifiers.</summary>
[UsedImplicitly]
public sealed partial class SoyuzProductionReaction : IGasReactionEffect
{
    [DataField(required: true)] public Gas Product;
    [DataField(required: true)] public Dictionary<Gas, float> Reactants = new();
    [DataField] public float ProductMoles = 2f;
    [DataField] public float Fraction = 0.25f;

    public ReactionResult React(GasMixture mixture, IGasMixtureHolder? holder, AtmosphereSystem atmosphereSystem, float heatScale)
    {
        if (mixture.Immutable)
            return ReactionResult.NoReaction;

        // Leave the oxygen and carbon dioxide to Fixirium when its tritium is present.
        if (Product == Gas.Kryoxide && mixture.GetMoles(Gas.Tritium) >= 0.01f)
            return ReactionResult.NoReaction;

        // On open tiles Iney decays back to steam. Do not start a permanent cleaning loop.
        if (Product == Gas.Iney && holder is TileAtmosphere)
            return ReactionResult.NoReaction;

        var available = float.MaxValue;
        foreach (var (gas, ratio) in Reactants)
        {
            if (ratio <= 0f)
                return ReactionResult.NoReaction;
            available = MathF.Min(available, mixture.GetMoles(gas) / ratio);
        }

        if (Reactants.Count == 0 || available <= 0f || !float.IsFinite(available))
            return ReactionResult.NoReaction;

        var rate = mixture.GetMoles(Gas.Forsazh) >= 5f ? 2f : 1f;
        var yield = Product != Gas.Tlec && mixture.GetMoles(Gas.Coronite) >= 5f ? 1.2f : 1f;
        var blocks = available * Math.Clamp(Fraction * rate, 0f, 1f);

        // Finish the last batch instead of leaving a residue below the recipe minimum.
        if (available - blocks < 0.1f)
            blocks = available;

        // Synthesis is isothermal. Combustion and oxidation handle their own heat separately.
        foreach (var (gas, ratio) in Reactants)
            mixture.AdjustMoles(gas, -blocks * ratio);
        mixture.AdjustMoles(Product, blocks * ProductMoles * yield);

        return ReactionResult.Reacting;
    }
}
