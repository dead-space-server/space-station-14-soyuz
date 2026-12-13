// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Cyberware;

[Serializable, NetSerializable]
public enum CyberwareCapsuleUiKey : byte
{
    Key
}

[Serializable, NetSerializable]
public sealed class CyberwareInstallMessage(NetEntity implant) : BoundUserInterfaceMessage
{
    public NetEntity Implant = implant;
}

[Serializable, NetSerializable]
public sealed class CyberwareRemoveMessage(NetEntity implant) : BoundUserInterfaceMessage
{
    public NetEntity Implant = implant;
}

[Serializable, NetSerializable]
public sealed class CyberwareEjectMessage(NetEntity implant) : BoundUserInterfaceMessage
{
    public NetEntity Implant = implant;
}

[Serializable, NetSerializable]
public sealed class CyberwareImplantInfo(
    NetEntity entity, string name, string slotType, float humanityCost,
    CyberwareClass implantClass, CyberwareRemovalMode removalMode)
{
    public NetEntity Entity = entity;
    public string Name = name;
    public string SlotType = slotType;
    public float HumanityCost = humanityCost;
    public CyberwareClass Class = implantClass;
    public CyberwareRemovalMode RemovalMode = removalMode;
}

[Serializable, NetSerializable]
public sealed class CyberwareCapsuleBuiState(
    bool hasPatient, NetEntity? patient, float humanity, float maxHumanity, List<float> thresholds,
    string stageText, bool psychosis,
    List<CyberwareImplantInfo> installed, List<CyberwareImplantInfo> stored) : BoundUserInterfaceState
{
    public NetEntity? Patient = patient;
    public List<float> Thresholds = thresholds;
    public bool HasPatient = hasPatient;
    public float Humanity = humanity;
    public float MaxHumanity = maxHumanity;
    public string StageText = stageText;
    public bool Psychosis = psychosis;
    public List<CyberwareImplantInfo> Installed = installed;
    public List<CyberwareImplantInfo> Stored = stored;
}
