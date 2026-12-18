// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System.Numerics;
using Content.Shared.Atmos;
using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.NuclearReactor;

/// <summary>
/// Описание порта (трубы или кабеля), который создаётся на тайле под большой машиной.
/// </summary>
[DataDefinition]
public sealed partial class MultiTilePortSpec
{
    [DataField(required: true)]
    public string Key = string.Empty;

    [DataField(required: true)]
    public EntProtoId Prototype;

    [DataField]
    public Vector2 Offset;
}

/// <summary>
/// Машина на несколько тайлов: порты создаются невидимыми сущностями при закреплении.
/// </summary>
[RegisterComponent]
public sealed partial class MultiTilePortsComponent : Component
{
    [DataField(required: true)]
    public List<MultiTilePortSpec> Ports = new();

    [ViewVariables]
    public Dictionary<string, EntityUid> Spawned = new();
}

/// <summary>
/// Ядерный реактор: греет пар за счёт стержней.
/// </summary>
[RegisterComponent]
public sealed partial class NuclearReactorComponent : Component
{
    public const string SlotPrefix = "rod";
    public const int SlotCount = 6;

    [DataField] public float ChamberVolume = 200f;
    [DataField] public float BodyHeatCapacity = 600000f;
    [DataField] public float HeatTransferWattsPerKelvin = 30000f;
    [DataField] public float LossWattsPerKelvin = 400f;
    [DataField] public float MaxIntakeMolesPerSecond = 40f;
    [DataField] public float MaxOutflowMolesPerSecond = 40f;
    [DataField] public float InsertionSpeed = 0.04f;
    [DataField] public float VentMolesPerSecond = 15f;
    [DataField] public float VentPressure = 800f;

    [DataField] public float WarningTemperature = 1800f;
    [DataField] public float AutoScramTemperature = 2200f;
    [DataField] public float CriticalTemperature = 2800f;
    [DataField] public float WarningPressure = 8000f;
    [DataField] public float CriticalPressure = 12000f;
    [DataField] public float CriticalDelay = 20f;

    [DataField] public float ExplosionIntensity = 20000f;
    [DataField] public float ExplosionIntensityPerMole = 60f;
    [DataField] public float ExplosionSlope = 0.5f;
    [DataField] public float ExplosionMaxTileIntensity = 80f;

    [DataField] public float Insertion;
    [DataField] public bool AutoMode;
    [DataField] public float AutoTargetTemperature = 1100f;
    [DataField] public float SteamInLimit = 2500f;
    [DataField] public float AdditiveLimit = 1000f;
    [DataField] public bool Scrammed;

    [ViewVariables] public GasMixture Chamber = new();
    [ViewVariables] public float BodyTemperature = Atmospherics.T20C;
    [ViewVariables] public float CurrentInsertion;
    [ViewVariables] public float AutoInsertion;
    [ViewVariables] public float Instability;
    [ViewVariables] public float CriticalTimer;
    [ViewVariables] public float ThermalPower;
    [ViewVariables] public ReactorMachineState State;
    [ViewVariables] public bool WarnAnnounced;
    [ViewVariables] public bool CritAnnounced;
}

/// <summary>
/// Топливный стержень или замедлитель.
/// </summary>
[RegisterComponent]
public sealed partial class ReactorRodComponent : Component
{
    /// <summary>Тепловая мощность при полном погружении, Вт.</summary>
    [DataField] public float HeatWatts;

    /// <summary>Рост нестабильности в секунду при полном погружении и горячем реакторе.</summary>
    [DataField] public float Instability;

    /// <summary>Доля топлива, сгорающая за секунду при полном погружении.</summary>
    [DataField] public float BurnPerSecond;

    [DataField] public float Fuel = 1f;

    /// <summary>Множитель тепловыделения всего реактора (меньше 1 у замедлителя).</summary>
    [DataField] public float ModeratorFactor = 1f;

    [DataField] public float StabilityPerSecond;

    /// <summary>Остаточное тепловыделение отработанного стержня, Вт.</summary>
    [DataField] public float DecayHeatWatts = 100000f;

    [DataField] public bool Spent;
    [DataField] public float RadiationFresh = 0.3f;
    [DataField] public float RadiationSpent = 3f;
}

/// <summary>
/// Парогенератор: превращает воду из бака в пар.
/// </summary>
[RegisterComponent]
public sealed partial class SteamGeneratorComponent : Component
{
    [DataField] public float MaxRate = 20f;
    [DataField] public float OutputTemperature = 480f;
    [DataField] public float MolesPerWaterUnit = 1f;
    [DataField] public float BoilerVolume = 100f;
    [DataField] public float MaxOutflowMolesPerSecond = 60f;
    [DataField] public float CriticalPressure = 9000f;
    [DataField] public float CriticalDelay = 6f;
    [DataField] public float DryRunLimit = 15f;
    [DataField] public float TankRange = 3.5f;

    [DataField] public bool Enabled;
    [DataField] public float Rate = 0.25f;
    [DataField] public float ValvePressure = 5000f;

    [ViewVariables] public GasMixture Boiler = new();
    [ViewVariables] public EntityUid? Tank;
    [ViewVariables] public float TankSearchTimer;
    [ViewVariables] public float DryTimer;
    [ViewVariables] public float CriticalTimer;
    [ViewVariables] public float LastProduced;
    [ViewVariables] public ReactorMachineState State;
    [ViewVariables] public bool WarnAnnounced;
}

/// <summary>
/// Паровая турбина: вырабатывает электричество на ВВ-кабель.
/// </summary>
[RegisterComponent]
public sealed partial class SteamTurbineComponent : Component
{
    [DataField] public float RatedWatts = 20_000_000f;
    [DataField] public float MaxFlowMolesPerSecond = 60f;
    [DataField] public float Efficiency = 0.8f;
    [DataField] public float RampFactor = 1.2f;
    [DataField] public float RampMinimum = 50000f;
    [DataField] public float PowerSmoothing = 0.3f;
    [DataField] public float MaxInletTemperature = 1800f;
    [DataField] public float MaxInletPressure = 7000f;
    [DataField] public float MaxOutletPressure = 8000f;

    [DataField] public float ExplosionIntensity = 600f;
    [DataField] public float ExplosionSlope = 1.5f;
    [DataField] public float ExplosionMaxTileIntensity = 40f;

    [DataField] public bool Enabled = true;
    [DataField] public float FlowLimit = 1f;

    [ViewVariables] public float RampPosition;
    [ViewVariables] public float Damage;
    [ViewVariables] public float LastGeneration;
    [ViewVariables] public float LastFlow;
    [ViewVariables] public float LastInletTemperature;
    [ViewVariables] public ReactorMachineState State;
    [ViewVariables] public bool WarnAnnounced;
}

/// <summary>
/// Конденсатор: превращает отработанный пар обратно в воду бака.
/// </summary>
[RegisterComponent]
public sealed partial class SteamCondenserComponent : Component
{
    [DataField] public float MaxMolesPerSecond = 40f;
    [DataField] public float CoolingWatts = 25_000_000f;
    [DataField] public float LatentHeatPerMole = 60000f;
    [DataField] public float WaterUnitsPerMole = 1f;
    [DataField] public float RoomHeatFraction = 0.05f;
    [DataField] public float TankRange = 3.5f;

    [ViewVariables] public EntityUid? Tank;
    [ViewVariables] public float TankSearchTimer;
    [ViewVariables] public float LastRate;
    [ViewVariables] public ReactorMachineState State;
}

/// <summary>
/// Бак питательной воды для парогенератора и конденсатора.
/// </summary>
[RegisterComponent]
public sealed partial class ReactorWaterTankComponent : Component
{
    [DataField] public string SolutionName = "tank";
    [DataField] public string ReagentId = "Water";
}
