// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using Content.Shared.FixedPoint;
using Content.Shared.DeadSpace._Soyuz.MedicalOrders;

namespace Content.Server.DeadSpace._Soyuz.MedicalOrders;

/// <summary>Authoritative state shared by the three medical-order machines on one station.</summary>
[RegisterComponent]
public sealed partial class MedicalOrderStationComponent : Component
{
    public string ConfigId = string.Empty;
    public Dictionary<int, MedicalOrderOffer> PatientOffers = new();
    public MedicalOrderActive? PatientActive;
    public bool PatientAccepting;
    public MedicalOrderResult? LastPatient;
    public TimeSpan NextRefresh;
    public int NextPatientRuntimeId = 1;
    public long Points;
    public long Reputation;
    public decimal MarketPointRemainder;
    public decimal MarketReputationRemainder;
    public long LastMarketPoints;
    public long LastMarketReputation;
    public Dictionary<string, MedicalReagentMarketDemand> MarketDemand = new();
    public MedicalOrderConfigPrototype? MarketConfiguration;
    public TimeSpan NextMarketFluctuation;
    public Dictionary<string, decimal> MarketTrends = new();
    public TimeSpan NextMarketNews;
    public int NextMarketNewsId = 1;
    public List<MedicalMarketNews> MarketNews = new();
    public List<string> MarketNewsBodyPool = new();
    public bool Busy;
    public readonly Dictionary<Guid, (MedicalOrderMachineKind Kind, Dictionary<string, int> Cart)> CommittedPurchases = new();
    public readonly HashSet<EntityUid> Machines = new();
    public readonly Dictionary<int, MedicalSpecialOffer> SpecialOffers = new();
    public MedicalSpecialActive? SpecialActive;
    public MedicalSpecialResultView? LastSpecial;
    public TimeSpan NextSpecialRefresh;
    public int NextSpecialRuntimeId = 1;
    public decimal SpecialPointRemainder;
    public decimal SpecialReputationRemainder;
}

public sealed class MedicalReagentMarketDemand
{
    public decimal Pressure;
    public TimeSpan UpdatedAt;
}

public sealed record MedicalMarketNews(int Id, string Reagent, string Headline, string Body, string Source,
    int BonusPercent, FixedPoint2 Volume, FixedPoint2 Remaining, TimeSpan CreatedAt, TimeSpan ExpiresAt);

public sealed class MedicalOrderOffer
{
    public int RuntimeId;
    public string Title = string.Empty;
    public bool Patient;
    public readonly List<MedicalOrderRequirement> Lines = new();
    public int MaximumScore;
    public int Difficulty;
    public TimeSpan TimeLimit;
}

public sealed class MedicalOrderRequirement
{
    public string ID = string.Empty;
    public int Amount;
    public int PointsPerUnit;

    public MedicalOrderRequirement Copy() => new() { ID = ID, Amount = Amount, PointsPerUnit = PointsPerUnit };
}

public sealed class MedicalOrderActive
{
    public MedicalOrderOffer Offer = default!;
    public TimeSpan AcceptedAt;
    public TimeSpan Deadline;
    public EntityUid Terminal;
    public EntityUid? Patient;
    public EntityUid? Gown;
    public string PatientName = string.Empty;
    public FixedPoint2 InitialDamage;
    public readonly Dictionary<string, FixedPoint2> Submitted = new();
    public bool Finalizing;
}

public sealed class MedicalOrderResult
{
    public MedicalOrderOffer Offer = default!;
    public int FinalScore;
    public int AwardedPoints;
    public int AwardedReputation;
    public bool Expired;
    public bool PatientLost;
}

public sealed class MedicalSpecialOffer
{
    public int RuntimeId;
    public int Difficulty;
    public string Title = string.Empty;
    public string Description = string.Empty;
    public string Site = string.Empty;
    public MedicalSpecialDifficulty Terms = default!;
    public readonly List<MedicalOrderOffer> Patients = new();
    public readonly List<MedicalSpecialReagent> Reagents = new();
    public decimal ChemicalPoints;
    public decimal ChemicalReputation;
    public decimal Reputation;
}

public sealed class MedicalSpecialReagent
{
    public string ID = string.Empty;
    public int Amount;
}

public sealed class MedicalSpecialActive
{
    public MedicalSpecialOffer Offer = default!;
    public TimeSpan Deadline;
    public readonly List<MedicalSpecialPatient> Patients = new();
    public Dictionary<string, FixedPoint2> Submitted = new();
}

public sealed class MedicalSpecialPatient
{
    public MedicalOrderActive? Active;
    public bool Submitted;
    public int Score;
}
