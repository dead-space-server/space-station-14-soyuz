// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using Robust.Shared.GameObjects;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Upgrader;

[Serializable, NetSerializable]
public enum UpgraderUiKey
{
    Key,
}

[Serializable, NetSerializable]
public enum UpgraderResult
{
    None,
    Won,
    Lost,
}

[Serializable, NetSerializable]
public sealed class UpgraderMultiplierEntry
{
    public float Multiplier;
    public float Chance;

    public UpgraderMultiplierEntry(float multiplier, float chance)
    {
        Multiplier = multiplier;
        Chance = chance;
    }
}

[Serializable, NetSerializable]
public sealed class UpgraderTargetEntry
{
    public string Proto;
    public string Name;
    public double Price;

    public UpgraderTargetEntry(string proto, string name, double price)
    {
        Proto = proto;
        Name = name;
        Price = price;
    }
}

[Serializable, NetSerializable]
public sealed class UpgraderBoundUserInterfaceState : BoundUserInterfaceState
{
    public string Title = string.Empty;
    public string? ItemName;
    public double StakePrice;
    public List<UpgraderMultiplierEntry> Multipliers = new();
    public int SelectedMultiplier;
    public List<UpgraderTargetEntry> Targets = new();
    public string? SelectedTarget;
    public float Chance;
    public bool Spinning;
    public TimeSpan SpinStart;
    public TimeSpan SpinEnd;
    public bool Won;
    public float Roll;
    public UpgraderResult Result;
}

[Serializable, NetSerializable]
public sealed class UpgraderSelectMultiplierMessage(int index) : BoundUserInterfaceMessage
{
    public readonly int Index = index;
}

[Serializable, NetSerializable]
public sealed class UpgraderSelectTargetMessage(string proto) : BoundUserInterfaceMessage
{
    public readonly string Proto = proto;
}

[Serializable, NetSerializable]
public sealed class UpgraderStartMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class UpgraderEjectMessage : BoundUserInterfaceMessage;
