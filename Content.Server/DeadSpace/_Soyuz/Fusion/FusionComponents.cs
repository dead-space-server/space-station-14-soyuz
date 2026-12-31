// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Fusion;

namespace Content.Server.DeadSpace._Soyuz.Fusion;

// Simulation units: MJ, MW, K (MK for plasma), mol, s. PowerNet uses W.
[RegisterComponent]
public sealed partial class FusionChamberComponent : Component
{
    [DataField] public float Optimum = 100;
    [DataField] public float PlasmaCapacity = 12;
    [DataField] public float HullCapacity = 1.5f;
    // Reference inventory per isotope at 8 T. Larger fills require stronger fields.
    [DataField] public float BaseFuelCapacity = 3;
    public float FuelCapacity => BaseFuelCapacity * (Coil == FusionCoil.Reinforced ? 1.08f : 1);
    public const float ReferenceField = 8;
    [DataField] public float NominalBurn = 1f;
    [DataField] public float Yield = 400;
    [DataField] public float NeutronFraction = 0.8f;
    [DataField] public float EscapeFraction = 0.15f;
    public float FieldLoad => Coil switch
    {
        FusionCoil.Superconducting => 2,
        FusionCoil.Reinforced => 7,
        FusionCoil.HighTemperature => 8,
        _ => 5,
    };
    [DataField] public float RunningLoad = 11;
    [DataField] public float LinearLoss = 6;
    [DataField] public float CubicLoss = 74;
    [DataField] public float ImpurityLoss = 24;
    [DataField] public float QuenchRate = 0.25f;
    [DataField] public float MinField = 2.4f;
    [DataField] public float Warning = 6000;
    public float Critical => Lining switch
    {
        FusionLining.Tungsten => 9000,
        FusionLining.Beryllium => 7000,
        FusionLining.Composite => 7500,
        _ => 8000,
    };
    [DataField] public float DamageRate = 0.025f;
    [DataField] public float RadiationFactor = 0.5f;
    [DataField] public float MaxRupture = 30000;

    // Field in T, heater in MW, fuel and exhaust rates in mol/s.
    [DataField] public float Field, Heater, Feed, TritiumFeed, Exhaust;
    // Subtracting small doses from large pipe inventories loses precision. Carry only
    // the rounding remainder, never a backlog from a dry pipe.
    public float RemainderD, RemainderT;
    [DataField] public float BurnResponseTime = 2.5f;
    [DataField] public FusionAutoStage Auto;
    public float ActualField, Heating;
    [DataField] public float HeatingBandwidth = 0.23f;
    [DataField] public float HeatingDensity = 0.5f;
    [DataField] public bool Scram;
    [DataField] public float Energy, Deuterium, Tritium, Helium;
    [DataField] public float Hull = 293.15f;
    [DataField] public float Integrity = 1;
    [DataField] public float Burn;

    // Derived from removable parts in the maintenance panel.
    public FusionCoil Coil;
    public FusionLining Lining;
    public readonly Queue<float> History = new(FusionUiState.Samples * 2);
    public readonly EntityUid?[] Slots = new EntityUid?[4];
    // Half the nominal heat capacity belongs to the background plasma, half to injected fuel.
    public float Plasma => Energy / (PlasmaCapacity * (0.5f + 0.5f * Density));

    // Keep the cold start curve. Above 100 MK the field must track the full rise in plasma pressure.
    public float RequiredField
    {
        get
        {
            var temperature = Plasma / Optimum;
            var pressure = Density * MathF.Max(0.65f + 0.35f * temperature, temperature);
            return MinField + (ReferenceField - MinField) * pressure;
        }
    }

    public float Coupling
    {
        get
        {
            // RF heating is screened at high density and detuned by excess magnetic field.
            var resonance = 1 - MathF.Abs((Field - RequiredField) / ReferenceField - 0.05f) / HeatingBandwidth;
            var absorption = 1 - MathF.Abs(Density - HeatingDensity) / HeatingDensity;
            return Math.Clamp(resonance, 0, 1) * Math.Clamp(absorption, 0, 1);
        }
    }
    public float Power => Burn * Yield;
    public float Neutrons => Power * NeutronFraction;
    public float Density => (Deuterium + Tritium) / (2 * FuelCapacity);
    public float BaseDemand => FieldLoad * (Field / ReferenceField) * (Field / ReferenceField) + RunningLoad * Burn / NominalBurn;
    public float Demand => BaseDemand + Heater;
    public bool Powered;
    public float HeatMargin;
    public float Confinement, Stability, IntakeD, IntakeT, Vent, FuelLoss, Load, Radiation, Heat;
    public FusionMode Mode;
}

[RegisterComponent]
public sealed partial class NeutronConverterComponent : Component
{
    public FusionInsert Insert;
    // Average over a coolant cycle so the timing of gas packets cannot modulate the grid.
    public float? OperatingTemperature, StepStartTemperature;
    public float TemperatureIntegral, SampleTime;
    public float Efficiency => FusionPhysics.ConverterEfficiency(Insert, OperatingTemperature ?? Temperature);
    [DataField] public float Capacity = 0.18f;
    public float Conductance => Insert == FusionInsert.Reinforced ? 0.03f : 0.021f;
    [DataField] public float GasTransfer = 0.98f;
    public float DirectContactFraction => Insert switch
    {
        FusionInsert.Efficient => 0.70f,
        FusionInsert.Thermal => 0.80f,
        FusionInsert.Reinforced => 0.85f,
        _ => 0.77f,
    };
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
    // Accumulated neutron energy (MJ) and the duration of a pending atmos update (s).
    public float Exposure;
    public float CoolantInterval;
    public EntityUid? Chamber;
    public float Offered, Available, Delivered, Absorbed, Contact, Inlet, Outlet, Flow, Cooling, ReturnTemperature;
    public float InletPressure, OutletPressure;
    public FusionMode Mode;
}

[RegisterComponent]
public sealed partial class IsotopeSeparatorComponent : Component
{
    [DataField] public float TargetRate = 1;
    [DataField] public float Extraction = 0.1f;
    [DataField] public float Power = 50_000;
    public float Demand => Power * TargetRate;
    [DataField] public bool Enabled;
    public bool Powered;
    public float Production, Steam, SteamRemainder;
    public FusionMode Mode;
}

[RegisterComponent]
public sealed partial class FusionConsoleComponent : Component
{
    [DataField] public float Range = 16;
}
