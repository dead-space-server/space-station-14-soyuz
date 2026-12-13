// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using Content.Shared.DeadSpace._Soyuz.RepairOrders;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.MilitiaOperations;

[RegisterComponent, NetworkedComponent]
public sealed partial class MilitiaOperationConsoleComponent : Component
{
    [DataField(required: true)] public ProtoId<MilitiaOperationConfigPrototype> Config;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class MilitiaOperationTargetComponent : Component;

[RegisterComponent, NetworkedComponent]
public sealed partial class MilitiaOperationDocumentComponent : Component
{
    public EntityUid Controller;
    public Guid Operation;
}

[Serializable, NetSerializable]
public enum MilitiaOperationUiKey : byte { Key }

[Serializable, NetSerializable]
public enum MilitiaOperationAction : byte { Accept, Submit, Abort, Purchase }

[Serializable, NetSerializable]
public sealed class MilitiaOperationRequest : BoundUserInterfaceMessage
{
    public readonly MilitiaOperationAction Action;
    public readonly Guid Token;
    public readonly List<RepairOrderRewardBuiEntry> Lines;

    public MilitiaOperationRequest(MilitiaOperationAction action, Guid token, List<RepairOrderRewardBuiEntry>? lines = null)
    {
        Action = action;
        Token = token;
        Lines = lines ?? new();
    }
}

[Serializable, NetSerializable]
public sealed record MilitiaOperationOffer(Guid Token, LocId Name, LocId Description, LocId Difficulty, TimeSpan Duration);

[Serializable, NetSerializable]
public sealed record MilitiaOperationActiveView(Guid Token, LocId Name, int Points, int Reputation);

[Serializable, NetSerializable]
public sealed class MilitiaOperationUiState : BoundUserInterfaceState
{
    public readonly List<MilitiaOperationOffer> Offers;
    public readonly MilitiaOperationActiveView? Active;
    public readonly string Coordinates;
    public readonly int Remaining;
    public readonly TimeSpan? Deadline;
    public readonly TimeSpan AvailableAt;
    public readonly long Points;
    public readonly long Reputation;
    public readonly int Level;
    public readonly string Shop;
    public readonly string Status;
    public readonly string[] History;
    public readonly bool DocumentInserted;
    public readonly bool CleanupPending;
    public readonly bool EvidenceReceived;
    public readonly bool ShopEnabled;
    public readonly bool LaunchBlocked;

    public MilitiaOperationUiState(List<MilitiaOperationOffer> offers, MilitiaOperationActiveView? active,
        string coordinates, int remaining, TimeSpan? deadline, TimeSpan availableAt, long points,
        long reputation, int level, string shop, string status, string[] history, bool documentInserted, bool cleanupPending,
        bool evidenceReceived, bool shopEnabled, bool launchBlocked)
    {
        Offers = offers; Active = active; Coordinates = coordinates; Remaining = remaining;
        Deadline = deadline; AvailableAt = availableAt; Points = points; Reputation = reputation;
        Level = level; Shop = shop; Status = status; History = history;
        DocumentInserted = documentInserted; CleanupPending = cleanupPending; EvidenceReceived = evidenceReceived;
        ShopEnabled = shopEnabled;
        LaunchBlocked = launchBlocked;
    }
}

[Serializable, NetSerializable]
public sealed class MilitiaOperationResult : BoundUserInterfaceMessage
{
    public readonly bool Success;
    public readonly string Message;
    public readonly Guid Token;
    public MilitiaOperationResult(bool success, string message, Guid token)
    { Success = success; Message = message; Token = token; }
}
