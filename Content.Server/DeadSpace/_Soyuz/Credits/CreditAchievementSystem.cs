// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Shared.DeadSpace._Soyuz.Credits;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.Credits;

public sealed class CreditAchievementSystem : EntitySystem
{
    [Dependency] private readonly ICreditRepository _repo = default!;
    [Dependency] private readonly CreditCommunityStore _store = default!;
    [Dependency] private readonly CreditEventSystem _events = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly ICreditNotifier _notifier = default!;
    [Dependency] private readonly ICreditWebhook _webhook = default!;

    private const float IntervalSeconds = 600f;
    private float _accum = IntervalSeconds - 150f;
    private bool _running;

    public static long ValueOf(UserCounters c, CreditAchievementStat stat) => stat switch
    {
        CreditAchievementStat.PlaytimeHours => c.PlaytimeSeconds / 3600,
        CreditAchievementStat.Rounds => c.Rounds,
        CreditAchievementStat.BestStreak => c.BestStreak,
        CreditAchievementStat.PrizesWon => c.PrizesWon,
        CreditAchievementStat.Referrals => c.Referrals,
        CreditAchievementStat.Feedback => c.Feedback,
        CreditAchievementStat.Purchases => c.Purchases,
        CreditAchievementStat.Records => c.Records,
        _ => 0,
    };

    public override void Update(float frameTime)
    {
        _accum += frameTime;
        if (_accum < IntervalSeconds || _running)
            return;

        _accum = 0f;

        var users = _players.Sessions
            .Where(s => s.Status == SessionStatus.InGame)
            .Select(s => s.UserId.UserId)
            .ToList();

        if (users.Count == 0)
            return;

        _running = true;
        Run(users);
    }

    private async void Run(IReadOnlyCollection<Guid> users)
    {
        try
        {
            await CheckAsync(users);
        }
        catch (Exception e)
        {
            Log.Error($"Ошибка проверки достижений: {e}");
        }
        finally
        {
            _running = false;
        }
    }

    public async Task CheckAsync(IReadOnlyCollection<Guid> users)
    {
        var achievements = _proto.EnumeratePrototypes<CreditAchievementPrototype>()
            .OrderBy(a => a.Threshold)
            .ToList();

        if (achievements.Count == 0)
            return;

        foreach (var user in users)
        {
            if (_cfg.GetCVar(SoyuzCreditsCCVars.Frozen))
                return;

            var counters = await _store.GetCountersAsync(user);
            var have = (await _store.GetAchievementsAsync(user)).Select(a => a.Id).ToHashSet();

            foreach (var a in achievements)
            {
                if (have.Contains(a.ID) || ValueOf(counters, a.Stat) < a.Threshold)
                    continue;

                if (!await _repo.TryUnlockAchievementAsync(user, a.ID, Math.Max(0, a.Reward)))
                    continue;

                await AnnounceAsync(user, a);
            }
        }
    }

    private async Task AnnounceAsync(Guid user, CreditAchievementPrototype a)
    {
        var name = Loc.TryGetString(a.Name, out var localized) ? localized : a.Name;
        var description = string.IsNullOrEmpty(a.Description)
            ? string.Empty
            : Loc.TryGetString(a.Description, out var d) ? d : a.Description;

        _notifier.Notify(user, Loc.GetString("credits-notify-achievement",
            ("icon", a.Icon), ("name", name), ("description", description)));

        _events.Publish(CreditEventKind.Achievement, user, a.ID, name, a.Reward, text: $"{a.Icon} {description}".Trim());

        if (a.Reward > 0)
            await _webhook.LogGrantAsync(user, null, null, a.Reward, CreditTransactionType.Achievement, $"Достижение: {a.ID}");
    }
}
