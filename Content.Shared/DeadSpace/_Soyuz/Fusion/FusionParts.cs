// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Fusion;

[Serializable, NetSerializable]
public enum FusionCoil : byte { Standard, Superconducting, Reinforced, HighTemperature }

[Serializable, NetSerializable]
public enum FusionLining : byte { Bare, Tungsten, Beryllium, Composite }

[Serializable, NetSerializable]
public enum FusionInsert : byte { Standard, Efficient, Thermal, Reinforced }

[RegisterComponent]
public sealed partial class FusionCoilComponent : Component
{
    [DataField] public FusionCoil Kind;
}

[RegisterComponent]
public sealed partial class FusionLiningComponent : Component
{
    [DataField] public FusionLining Kind;
}

[RegisterComponent]
public sealed partial class FusionInsertComponent : Component
{
    [DataField] public FusionInsert Kind;
}
