// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using Content.Shared.DeadSpace._Soyuz.Fusion;

namespace Content.Server.DeadSpace._Soyuz.Fusion;

// Simulation units: MJ, MW, K (MK for plasma), mol, s. PowerNet uses W.
[RegisterComponent]
public sealed partial class FusionChamberComponent : Component
{
    [DataField] public float Ignition = 50;
    [DataField] public float Optimum = 100;
    [DataField] public float PlasmaCapacity = 12;
    [DataField] public float HullCapacity = 1.5f;
    [DataField] public float FuelCapacity = 3;
    [DataField] public float FeedRate = 0.52f;
    [DataField] public float VentRate = 1;
    [DataField] public float MaxBurn = 0.5f;
    [DataField] public float Yield = 800;
    [DataField] public float NeutronFraction = 0.9f;
    [DataField] public float EscapeFraction = 0.15f;
    [DataField] public float FieldLoad = 5;
    [DataField] public float RunningLoad = 11;
    [DataField] public float HeaterLoad = 9;
    [DataField] public float LinearLoss = 4;
    [DataField] public float CubicLoss = 35;
    [DataField] public float QuenchRate = 0.25f;
    [DataField] public float MinField = 0.3f;
    [DataField] public float Warning = 6000;
    [DataField] public float Critical = 8000;
    [DataField] public float DamageRate = 0.025f;
    [DataField] public float RadiationFactor = 0.5f;
    [DataField] public float MaxRupture = 30000;

    [DataField] public int Field, Heater, Feed, TritiumFeed, Exhaust;
    [DataField] public float HeatingBandwidth = 0.23f;
    [DataField] public float HeatingDensity = 0.5f;
    [DataField] public bool Scram;
    [DataField] public float Energy, Deuterium, Tritium, Helium;
    [DataField] public float Hull = 293.15f;
    [DataField] public float Integrity = 1;
    [DataField] public float Burn;

    public readonly Queue<byte> History = new(FusionUiState.Samples * 2);
    public readonly EntityUid?[] Slots = new EntityUid?[4];
    // Half the nominal heat capacity belongs to the background plasma, half to injected fuel.
    public float Plasma => Energy / (PlasmaCapacity * (0.5f + 0.5f * Density));
    public float RequiredField => MinField + (1 - MinField) * Density;
    public float Coupling
    {
        get
        {
            // RF heating is screened at high density and detuned by excess magnetic field.
            var resonance = 1 - MathF.Abs(Field / 100f - RequiredField - 0.05f) / HeatingBandwidth;
            var absorption = 1 - MathF.Abs(Density - HeatingDensity) / HeatingDensity;
            return Math.Clamp(resonance, 0, 1) * Math.Clamp(absorption, 0, 1);
        }
    }
    public float Power => Burn * Yield;
    public float Neutrons => Power * NeutronFraction;
    public float Density => (Deuterium + Tritium) / (2 * FuelCapacity);
    public float Demand => FieldLoad * Field / 100 + HeaterLoad * Heater / 100 + RunningLoad * Burn / MaxBurn;
    public bool Powered;
    public float Confinement, Stability, IntakeD, IntakeT, Vent, Load, Radiation, Heat;
    public FusionMode Mode;
}

[RegisterComponent]
public sealed partial class NeutronConverterComponent : Component
{
    [DataField] public float Efficiency = 1f / 3;
    [DataField] public float MaxAbsorption = 90;
    [DataField] public float MaxOutput = 30;
    [DataField] public float Capacity = 0.18f;
    [DataField] public float Conductance = 0.0125f;
    [DataField] public float GasTransfer = 0.98f;
    [DataField] public float DirectContactFraction = 0.6f;
    [DataField] public float StreamLimit = 60000;
    [DataField] public float MaxFlow = 9.4f;
    [DataField] public float FlowConductance = 0.02f;
    [DataField] public float Warning = 4500;
    [DataField] public float Critical = 5500;
    [DataField] public float DamageRate = 0.01f;
    [DataField] public float Temperature = 293.15f;
    [DataField] public float Integrity = 1;
    [DataField] public bool Enabled = true;
    // Exactly one prepaid packet. The solver takes a fraction, the remainder heats the exchanger.
    [DataField] public float Pending;
    // Part of the stored module heat eligible for direct transfer during the next flow step (MJ).
    public float DirectHeat;
    public EntityUid? Chamber;
    public float Offered, Delivered, Absorbed, Contact, Inlet, Outlet, Flow, Cooling, ReturnTemperature;
    public FusionMode Mode;
}

[RegisterComponent]
public sealed partial class IsotopeSeparatorComponent : Component
{
    [DataField] public float SteamRate = 10;
    [DataField] public float Extraction = 0.1f;
    [DataField] public float Power = 500000;
    [DataField] public float MaxPressure = 4500;
    [DataField] public bool Enabled;
    public bool Powered;
    public float Production, Steam, OutputPressure;
    public FusionMode Mode;
}

[RegisterComponent]
public sealed partial class FusionConsoleComponent : Component
{
    [DataField] public float Range = 16;
}
