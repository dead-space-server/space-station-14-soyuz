// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Fusion;

[Serializable, NetSerializable]
public enum FusionUiKey : byte { Control }

[Serializable, NetSerializable]
public enum FusionVisuals : byte { Mode, Power, Deuterium, Tritium, Helium, Inlet, Outlet }

[Serializable, NetSerializable]
public enum FusionMode : byte { Off, Standby, Heating, Active, High, Warning, Hot, Trip, Damaged }

[Serializable, NetSerializable]
public enum FusionCommand : byte { Field, Heater, Feed, Exhaust, Module, Scram, Separator, TritiumFeed, Purge, Production, FuelRates, Auto }

[Serializable, NetSerializable]
public enum FusionAutoStage : byte { Off, Filling, Heating, Ramp, Running, PurgeRequired }

[Serializable, NetSerializable]
public sealed class FusionControlMessage(FusionCommand command, float value, NetEntity target, float tritiumRate = 0) : BoundUserInterfaceMessage
{
    public readonly FusionCommand Command = command;
    public readonly float Value = value;
    public readonly float TritiumRate = tritiumRate;
    public static bool ValidFeed(float rate) => float.IsFinite(rate) && rate >= 0;
    // Keep squared field loads and thermal calculations in the useful range of single precision.
    public static bool Valid(float setting) => float.IsFinite(setting) && setting is >= 0 and <= 1_000_000;
    public readonly NetEntity Target = target;
}

[Serializable, NetSerializable]
public sealed class ConverterReading
{
    public FusionMode Mode;
    public bool Enabled;
    public FusionInsert Insert;
    public float Temperature, OperatingTemperature, Efficiency, Integrity, Offered, Delivered, Absorbed, Contact, Inlet, Outlet, Flow, Cooling, ReturnTemperature;
    public float InletPressure, OutletPressure;
}

[Serializable, NetSerializable]
public sealed class FusionUiState : BoundUserInterfaceState
{
    // One byte per trace per sample, oldest first. A full minute costs 240 bytes.
    public const int Samples = 120;
    public float PlasmaScale = 100;
    public float PowerScale = 100;
    public float Critical;
    public byte[] History = [];
    public NetEntity Target;
    public FusionAutoStage Auto;
    public bool Connected, Separator, Running, Powered, Scram;
    public FusionMode Mode;
    public float Field, Heater, Feed, TritiumFeed, Exhaust, Production;
    public float ActualField, Heating;
    public float RequiredField, Coupling, FuelLoss, HeatMargin;
    public float Plasma, Hull, Stability, Integrity, Confinement;
    public float Deuterium, Tritium, Helium, Burn, IntakeD, IntakeT, Vent;
    public float Power, Neutrons, Load, Radiation, Heat;
    public ConverterReading?[] Modules = new ConverterReading?[4];
}
