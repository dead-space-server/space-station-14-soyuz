// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Cyberware;

[Serializable, NetSerializable]
public enum SoyuzCyberwareCapsuleUiKey : byte
{
    Key
}

[Serializable, NetSerializable]
public sealed class SoyuzCyberwareInstallMessage(NetEntity implant) : BoundUserInterfaceMessage
{
    public NetEntity Implant = implant;
}

[Serializable, NetSerializable]
public sealed class SoyuzCyberwareRemoveMessage(NetEntity implant) : BoundUserInterfaceMessage
{
    public NetEntity Implant = implant;
}

[Serializable, NetSerializable]
public sealed class SoyuzCyberwareEjectMessage(NetEntity implant) : BoundUserInterfaceMessage
{
    public NetEntity Implant = implant;
}

[Serializable, NetSerializable]
public sealed class SoyuzCyberwareImplantInfo(
    NetEntity entity, string name, string description, string slotType, float humanityCost,
    SoyuzCyberwareClass implantClass, SoyuzCyberwareRemovalMode removalMode, List<string> effects)
{
    public string Description = description;
    public List<string> Effects = effects;
    public NetEntity Entity = entity;
    public string Name = name;
    public string SlotType = slotType;
    public float HumanityCost = humanityCost;
    public SoyuzCyberwareClass Class = implantClass;
    public SoyuzCyberwareRemovalMode RemovalMode = removalMode;
}

[Serializable, NetSerializable]
public sealed class SoyuzCyberwareSlotState(string id, int capacity, int lockedSlots)
{
    public string Id = id;
    public int Capacity = capacity;
    public int LockedSlots = lockedSlots;
}

[Serializable, NetSerializable]
public sealed class SoyuzCyberwareCapsuleBuiState(
    bool hasPatient, NetEntity? patient, float humanity, float maxHumanity, List<float> thresholds,
    string stageText, bool psychosis,
    List<SoyuzCyberwareImplantInfo> installed, List<SoyuzCyberwareImplantInfo> stored,
    bool humanityEnabled, List<SoyuzCyberwareSlotState> slots) : BoundUserInterfaceState
{
    public NetEntity? Patient = patient;
    public List<float> Thresholds = thresholds;
    public bool HasPatient = hasPatient;
    public float Humanity = humanity;
    public float MaxHumanity = maxHumanity;
    public string StageText = stageText;
    public bool Psychosis = psychosis;
    public List<SoyuzCyberwareImplantInfo> Installed = installed;
    public List<SoyuzCyberwareImplantInfo> Stored = stored;
    public bool HumanityEnabled = humanityEnabled;
    public List<SoyuzCyberwareSlotState> Slots = slots;
}
