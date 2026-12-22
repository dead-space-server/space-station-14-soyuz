// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Shared.DeadSpace._Soyuz.Credits;

public enum CreditAchievementStat : byte
{
    PlaytimeHours,
    Rounds,
    BestStreak,
    PrizesWon,
    Referrals,
    Feedback,
    Purchases,
    Records,
}

[Prototype("creditAchievement")]
public sealed partial class CreditAchievementPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public string Name = default!;

    [DataField]
    public string Description = string.Empty;

    [DataField(required: true)]
    public CreditAchievementStat Stat;

    [DataField(required: true)]
    public long Threshold;

    [DataField]
    public int Reward;

    [DataField]
    public string Icon = "🏅";

    [DataField]
    public int Priority = 100;

    [DataField]
    public bool Hidden;
}
