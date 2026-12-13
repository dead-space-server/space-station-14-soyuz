// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using Robust.Shared.Serialization;
using System.Linq;

namespace Content.Shared.DeadSpace._Soyuz.RepairOrders;

[Serializable, NetSerializable]
public enum RepairOrderStatus : byte
{
    Available,
    Active,
    Completed,
}

[Serializable, NetSerializable]
public enum RepairOrderResult : byte
{
    Completed,
    Expired,
    Retained,
}

[Serializable, NetSerializable]
public enum RepairOrderUiKey : byte
{
    Key,
}

public static class RepairOrderProgress
{
    public static readonly TimeSpan EarlySubmissionDelay = TimeSpan.FromMinutes(10);

    public static float CalculateFraction(int completedTasks, int totalTasks)
    {
        return totalTasks <= 0
            ? 1f
            : Math.Clamp((float) completedTasks / totalTasks, 0f, 1f);
    }

    public static int CalculatePercent(int completedTasks, int totalTasks)
    {
        return (int) MathF.Round(CalculateFraction(completedTasks, totalTasks) * 100f);
    }

    public static int CalculateReputationPercent(int finalPoints, int maxPoints)
    {
        if (maxPoints <= 0)
            return 0;

        return (int) ((long) Math.Clamp(finalPoints, 0, maxPoints) * 100 / maxPoints);
    }
}

[Serializable, NetSerializable]
public sealed class RepairOrderBuiEntry
{
    public readonly int RuntimeId;
    public readonly string PrototypeId;
    public readonly RepairOrderStatus Status;
    public readonly TimeSpan? ExpiresAt;
    public readonly TimeSpan? EarlySubmissionAvailableAt;
    public readonly int CompletedTasks;
    public readonly int TotalTasks;
    public readonly bool BlueprintReady;
    public readonly int CurrentPoints;
    public readonly int MaxPoints;
    public readonly string[] DamageEvents;
    public readonly RepairExclusionTotals Exclusions;
    public readonly long? RetentionCost;

    public RepairOrderBuiEntry(
        int runtimeId,
        string prototypeId,
        RepairOrderStatus status,
        TimeSpan? expiresAt = null,
        int completedTasks = 0,
        int totalTasks = 0,
        bool blueprintReady = false,
        int currentPoints = 0,
        int maxPoints = 0,
        string[]? damageEvents = null,
        RepairExclusionTotals exclusions = default,
        TimeSpan? earlySubmissionAvailableAt = null,
        long? retentionCost = null)
    {
        RuntimeId = runtimeId;
        PrototypeId = prototypeId;
        Status = status;
        ExpiresAt = expiresAt;
        EarlySubmissionAvailableAt = earlySubmissionAvailableAt;
        RetentionCost = retentionCost;
        CompletedTasks = completedTasks;
        TotalTasks = totalTasks;
        BlueprintReady = blueprintReady;
        CurrentPoints = currentPoints;
        MaxPoints = maxPoints;
        DamageEvents = damageEvents?.ToArray() ?? Array.Empty<string>();
        Exclusions = exclusions;
    }
}

[Serializable, NetSerializable]
public sealed class RepairOrderWorklistEntry
{
    public readonly RepairTaskType Type;
    public readonly string PrototypeId;
    public readonly bool Remove;
    public readonly int Count;

    public RepairOrderWorklistEntry(RepairTaskType type, string prototypeId, bool remove, int count)
    {
        Type = type;
        PrototypeId = prototypeId;
        Remove = remove;
        Count = count;
    }
}

[Serializable, NetSerializable]
public sealed class RepairOrderCompletedBuiEntry
{
    public readonly string[] DamageEvents;
    public readonly RepairExclusionTotals Exclusions;
    public readonly int RuntimeId;
    public readonly string PrototypeId;
    public readonly int CompletedTasks;
    public readonly int TotalTasks;
    public readonly int FinalPoints;
    public readonly int MaxPoints;
    public readonly int RepairPercent;
    public readonly int RewardBudget;
    public readonly int EarnedReputation;
    public readonly RepairOrderResult Result;
    public readonly long RetentionCost;

    public RepairOrderCompletedBuiEntry(
        int runtimeId,
        string prototypeId,
        int completedTasks,
        int totalTasks,
        int finalPoints,
        int maxPoints,
        int repairPercent,
        int rewardBudget,
        int earnedReputation,
        RepairOrderResult result,
        string[]? damageEvents = null,
        RepairExclusionTotals exclusions = default,
        long retentionCost = 0)
    {
        DamageEvents = damageEvents?.ToArray() ?? Array.Empty<string>();
        Exclusions = exclusions;
        RuntimeId = runtimeId;
        PrototypeId = prototypeId;
        CompletedTasks = completedTasks;
        TotalTasks = totalTasks;
        FinalPoints = finalPoints;
        MaxPoints = maxPoints;
        RepairPercent = repairPercent;
        RewardBudget = rewardBudget;
        EarnedReputation = earnedReputation;
        Result = result;
        RetentionCost = retentionCost;
    }
}

[Serializable, NetSerializable]
public sealed class RepairOrderRewardBuiEntry
{
    public readonly string RewardPrototypeId;
    public readonly int Count;

    public RepairOrderRewardBuiEntry(string rewardPrototypeId, int count)
    {
        RewardPrototypeId = rewardPrototypeId;
        Count = count;
    }
}

[Serializable, NetSerializable]
public sealed class RepairOrderBoundUserInterfaceState : BoundUserInterfaceState
{
    public readonly List<RepairOrderBuiEntry> Available;
    public readonly RepairOrderBuiEntry? Active;
    public readonly List<RepairOrderWorklistEntry> Worklist;
    public readonly RepairOrderCompletedBuiEntry? Completed;
    public readonly TimeSpan NextOffer;
    public readonly TimeSpan OfferInterval;
    public readonly bool Accepting;
    public readonly bool Completing;
    public readonly string ShopRewardPoolId;
    public readonly long RepairPoints;
    public readonly long EngineeringReputation;
    public readonly int ShopLevel;
    public readonly int? NextShopLevelThreshold;
    public readonly bool ShopPurchaseInProgress;
    public readonly bool ShopEmagged;

    public RepairOrderBoundUserInterfaceState(
        List<RepairOrderBuiEntry> available,
        RepairOrderBuiEntry? active,
        List<RepairOrderWorklistEntry> worklist,
        RepairOrderCompletedBuiEntry? completed,
        TimeSpan nextOffer,
        TimeSpan offerInterval,
        bool accepting,
        bool completing,
        string shopRewardPoolId,
        long repairPoints,
        long engineeringReputation,
        int shopLevel,
        int? nextShopLevelThreshold,
        bool shopPurchaseInProgress,
        bool shopEmagged)
    {
        Available = available;
        Active = active;
        Worklist = worklist;
        Completed = completed;
        NextOffer = nextOffer;
        OfferInterval = offerInterval;
        Accepting = accepting;
        Completing = completing;
        ShopRewardPoolId = shopRewardPoolId;
        RepairPoints = repairPoints;
        EngineeringReputation = engineeringReputation;
        ShopLevel = shopLevel;
        NextShopLevelThreshold = nextShopLevelThreshold;
        ShopPurchaseInProgress = shopPurchaseInProgress;
        ShopEmagged = shopEmagged;
    }
}

/// <summary>
/// Requests activation by station-local runtime ID. All authoritative checks are server-side.
/// </summary>
[Serializable, NetSerializable]
public sealed class RepairOrderAcceptMessage : BoundUserInterfaceMessage
{
    public readonly int RuntimeId;

    public RepairOrderAcceptMessage(int runtimeId)
    {
        RuntimeId = runtimeId;
    }
}

/// <summary>
/// Requests finalization of the current station order by its runtime ID.
/// </summary>
[Serializable, NetSerializable]
public sealed class RepairOrderCompleteMessage : BoundUserInterfaceMessage
{
    public readonly int RuntimeId;
    public readonly bool AllowIncomplete;
    public readonly bool Retain;
    public readonly long ExpectedRetentionCost;

    public RepairOrderCompleteMessage(int runtimeId, bool allowIncomplete = false, bool retain = false, long expectedRetentionCost = 0)
    {
        RuntimeId = runtimeId;
        AllowIncomplete = allowIncomplete;
        Retain = retain;
        ExpectedRetentionCost = expectedRetentionCost;
    }
}

/// <summary>
/// Requests a physical server-authored report for a station order by its runtime ID.
/// </summary>
[Serializable, NetSerializable]
public sealed class RepairOrderPrintReportMessage : BoundUserInterfaceMessage
{
    public readonly int RuntimeId;

    public RepairOrderPrintReportMessage(int runtimeId)
    {
        RuntimeId = runtimeId;
    }
}

/// <summary>Requests a complete cart purchase; all prices and limits are recalculated on the server.</summary>
[Serializable, NetSerializable]
public sealed class RepairOrderShopPurchaseMessage : BoundUserInterfaceMessage
{
    public readonly string RequestId;
    public readonly List<RepairOrderRewardBuiEntry> Lines;

    public RepairOrderShopPurchaseMessage(string requestId, List<RepairOrderRewardBuiEntry> lines)
    {
        RequestId = requestId;
        Lines = lines;
    }
}

[Serializable, NetSerializable]
public sealed class RepairOrderShopStatusRequestEvent(NetEntity console, string requestId) : EntityEventArgs
{
    public readonly NetEntity Console = console;
    public readonly string RequestId = requestId;
}

[Serializable, NetSerializable]
public sealed class RepairOrderShopResultEvent : EntityEventArgs
{
    public readonly NetEntity Console;
    public readonly NetEntity Actor;
    public readonly string RequestId;
    public readonly bool Success;
    public readonly string Message;

    public RepairOrderShopResultEvent(NetEntity console, NetEntity actor, string requestId, bool success, string message)
    {
        Console = console;
        Actor = actor;
        RequestId = requestId;
        Success = success;
        Message = message;
    }
}
