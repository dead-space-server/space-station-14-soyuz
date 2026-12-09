// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Content.Shared.DeadSpace._Soyuz.Credits;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;

namespace Content.Server.DeadSpace._Soyuz.Credits;

public sealed class CreditWeeklyPrizeSystem : EntitySystem
{
    [Dependency] private readonly ICreditRepository _repo = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly ICreditNotifier _notifier = default!;
    [Dependency] private readonly ICreditWebhook _webhook = default!;
    [Dependency] private readonly CreditEventSystem _events = default!;
    [Dependency] private readonly CreditRoundTrackerSystem _tracker = default!;
    [Dependency] private readonly CreditCommunityStore _store = default!;

    private const float IntervalSeconds = 600f;
    private const int CatchUpWeeks = 4;

    private float _accum = IntervalSeconds - 120f;
    private bool _running;

    public override void Update(float frameTime)
    {
        _accum += frameTime;
        if (_accum < IntervalSeconds)
            return;

        _accum = 0f;

        if (_running
            || !_cfg.GetCVar(SoyuzCreditsCCVars.WeeklyPrizeEnabled)
            || _cfg.GetCVar(SoyuzCreditsCCVars.Frozen))
        {
            return;
        }

        _running = true;
        Run();
    }

    private async void Run()
    {
        try
        {
            await PayAsync();
        }
        catch (Exception e)
        {
            Log.Error($"Ошибка выдачи призов недели Советских кредитов: {e}");
        }
        finally
        {
            _running = false;
        }
    }

    private async Task PayAsync()
    {
        var current = CreditWeeks.WeekOf(DateTime.UtcNow);

        for (var week = current - CatchUpWeeks; week < current; week++)
        {
            if (_cfg.GetCVar(SoyuzCreditsCCVars.Frozen))
                return;

            if (await _repo.IsWeekProcessedAsync(week))
                continue;

            var minSeconds = Math.Max(1, _cfg.GetCVar(SoyuzCreditsCCVars.WeeklyMinHours)) * 3600L;
            var top = await _repo.GetWeeklyTopAsync(week, 3, minSeconds);

            var prizes = new[]
            {
                _cfg.GetCVar(SoyuzCreditsCCVars.WeeklyPrize1),
                _cfg.GetCVar(SoyuzCreditsCCVars.WeeklyPrize2),
                _cfg.GetCVar(SoyuzCreditsCCVars.WeeklyPrize3),
            };

            var winners = new List<WeeklyPrizeEntry>();
            for (var i = 0; i < top.Count; i++)
                winners.Add(new WeeklyPrizeEntry(i + 1, top[i].UserId, top[i].Seconds, Math.Max(0, prizes[i])));

            if (!await _repo.TryPayWeeklyPrizesAsync(week, winners))
                continue;

            Log.Info($"Призы недели {week} ({CreditWeeks.StartOf(week):yyyy-MM-dd}): {winners.Count} призёров.");

            foreach (var w in winners)
                await AnnounceAsync(w);

            if (winners.Count > 0)
            {
                await _tracker.OnWeekLeaderAsync(winners[0].UserId, winners[0].Seconds, week);
                await _store.AddChronicleAsync("prize", Loc.GetString("credits-chronicle-week-title"),
                    Loc.GetString("credits-chronicle-week-text",
                        ("date", CreditWeeks.StartOf(week).ToString("dd.MM.yyyy")),
                        ("hours", winners[0].Seconds / 3600)));
            }
        }
    }

    private async Task AnnounceAsync(WeeklyPrizeEntry w)
    {
        var hours = w.Seconds / 3600;

        if (w.Amount > 0)
        {
            _notifier.Notify(w.UserId, Loc.GetString("credits-notify-weekly-prize",
                ("place", w.Place), ("hours", hours), ("amount", w.Amount)));

            await _webhook.LogGrantAsync(w.UserId, null, null, w.Amount, CreditTransactionType.WeeklyPrize,
                $"Приз недели: {w.Place} место ({hours} ч.)");
        }

        _events.Publish(CreditEventKind.WeeklyPrize, w.UserId, amount: w.Amount, place: w.Place, hours: hours);
    }
}
