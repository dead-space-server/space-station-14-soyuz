// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Fusion;

[Serializable, NetSerializable]
public enum FusionUiKey : byte { Control }

[Serializable, NetSerializable]
public enum FusionVisuals : byte { Mode }

[Serializable, NetSerializable]
public enum FusionMode : byte { Off, Standby, Heating, Active, High, Warning, Hot, Trip, Damaged }

[Serializable, NetSerializable]
public enum FusionCommand : byte { Field, Heater, Feed, Exhaust, Module, Scram, Separator, TritiumFeed, Purge, Valve }

[Serializable, NetSerializable]
public sealed class FusionControlMessage(FusionCommand command, int value, NetEntity target, int slot = -1) : BoundUserInterfaceMessage
{
    public readonly FusionCommand Command = command;
    public readonly int Value = value;
    public readonly NetEntity Target = target;
    public readonly int Slot = slot;
}

[Serializable, NetSerializable]
public sealed class ConverterReading
{
    public FusionMode Mode;
    public bool Enabled;
    public int Valve;
    public float Temperature, Integrity, Offered, Delivered, Absorbed, Contact, Inlet, Outlet, Flow, Cooling, ReturnTemperature;
}

[Serializable, NetSerializable]
public sealed class FusionUiState : BoundUserInterfaceState
{
    // One byte per trace per sample, oldest first. A full minute costs 240 bytes.
    public const int Samples = 120;
    public const float PlasmaScale = 150;
    public const float PowerScale = 200;
    public byte[] History = [];
    public NetEntity Target;
    public bool Connected, Separator, Running, Powered, Scram;
    public FusionMode Mode;
    public int Field, Heater, Feed, TritiumFeed, Exhaust;
    public float RequiredField, Coupling;
    public float Plasma, Hull, Stability, Integrity, Confinement, Density;
    public float Deuterium, Tritium, Helium, Burn, IntakeD, IntakeT, Vent;
    public float Power, Neutrons, Load, Radiation, Heat, OutputPressure, PressureLimit;
    public ConverterReading?[] Modules = new ConverterReading?[4];
}
