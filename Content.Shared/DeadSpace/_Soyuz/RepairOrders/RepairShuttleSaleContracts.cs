// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.RepairOrders;

public static class RepairShuttleSaleRules
{
    public static readonly ProtoId<RepairScoreProfilePrototype> ScoreProfile = "RepairOrderEngineeringScore";
    public const int DefaultStructureValue = 10;
    public const int ReputationReward = 500;
}

[Prototype]
public sealed partial class RepairShuttleSaleProfilePrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public LocId Name;
    [DataField(required: true)] public string Icon = string.Empty;
    [DataField(required: true)] public Dictionary<EntProtoId, int> Equipment = new();
    [DataField] public Dictionary<EntProtoId, EntProtoId> Aliases = new();
}

[Serializable, NetSerializable]
public sealed record RepairShuttleSaleOffer(int Id, string Profile, Dictionary<string, int> Missing);

[Serializable, NetSerializable]
public sealed record RepairShuttleSaleAppraisalEntry(string PrototypeId, bool Tile, int Count, int UnitValue);

[Serializable, NetSerializable]
public sealed record RepairShuttleSaleView(int Quote, string? Shuttle, long Price, string Status,
    RepairShuttleSaleOffer[] Offers, RepairShuttleSaleAppraisalEntry[]? Appraisal = null);

[Serializable, NetSerializable]
public sealed class RepairShuttleSaleRefreshMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class RepairShuttleSaleConfirmMessage(int quote, int offer) : BoundUserInterfaceMessage
{
    public readonly int Quote = quote;
    public readonly int Offer = offer;
}
