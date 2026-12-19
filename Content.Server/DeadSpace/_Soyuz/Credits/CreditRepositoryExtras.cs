// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database.DeadSpace._Soyuz.Credits;
using Content.Shared.DeadSpace._Soyuz.Credits;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.DeadSpace._Soyuz.Credits;

/// <summary>
/// Автопродление, данные товара, недельные призы, серии заходов, реферальные ступени, достижения, сводки экономики
/// </summary>
public sealed partial class CreditRepository
{
    /// <summary>Номер недели для недельного рейтинга: недели от 1970-01-01. Должен совпадать с тем, что считает система недельных призов</summary>
    private static int SoyuzCurrentWeek() => (int) ((DateTime.UtcNow.Date - DateTime.UnixEpoch.Date).TotalDays / 7);

    public async Task<EquipDbResult> SetAutoRenewAsync(Guid userId, string productId, bool enabled)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        var now = DateTime.UtcNow;

        var rows = await db.Owned
            .Where(o => o.ServerId == sid && o.UserId == userId && o.ProductId == productId
                        && o.ExpiresAt != null && o.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.AutoRenew, enabled));

        return rows == 0 ? EquipDbResult.NotOwned : EquipDbResult.Ok;
    }

    public async Task<IReadOnlyList<ActiveOwned>> GetAutoRenewDueAsync(DateTime beforeUtc)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        var now = DateTime.UtcNow;

        var rows = await db.Owned
            .Where(o => o.ServerId == sid && o.AutoRenew && o.ExpiresAt != null
                        && o.ExpiresAt > now && o.ExpiresAt <= beforeUtc)
            .Select(o => new { o.UserId, o.ProductId, o.ExpiresAt })
            .ToListAsync();

        return rows.Select(r => new ActiveOwned(r.UserId, r.ProductId,
            r.ExpiresAt == null ? null : DateTime.SpecifyKind(r.ExpiresAt.Value, DateTimeKind.Utc))).ToList();
    }

    public async Task<EquipDbResult> SetPayloadAsync(Guid userId, string productId, string? payload)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        var now = DateTime.UtcNow;

        var rows = await db.Owned
            .Where(o => o.ServerId == sid && o.UserId == userId && o.ProductId == productId
                        && (o.ExpiresAt == null || o.ExpiresAt > now))
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.Payload, payload));

        return rows == 0 ? EquipDbResult.NotOwned : EquipDbResult.Ok;
    }

    public async Task<OwnedPayload?> GetPayloadAsync(Guid userId, string productId)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        var now = DateTime.UtcNow;

        var row = await db.Owned
            .Where(o => o.ServerId == sid && o.UserId == userId && o.ProductId == productId
                        && (o.ExpiresAt == null || o.ExpiresAt > now))
            .Select(o => new { o.Payload, o.ExpiresAt })
            .FirstOrDefaultAsync();

        return row == null
            ? null
            : new OwnedPayload(userId, productId, row.Payload,
                row.ExpiresAt == null ? null : DateTime.SpecifyKind(row.ExpiresAt.Value, DateTimeKind.Utc));
    }

    public async Task<IReadOnlyList<WeeklyEntry>> GetWeeklyTopAsync(int week, int take, long minSeconds)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.WeeklyPlaytimes
            .Where(p => p.ServerId == sid && p.Week == week && p.Seconds >= minSeconds)
            .OrderByDescending(p => p.Seconds)
            .ThenBy(p => p.UserId)
            .Take(Math.Max(1, take))
            .Select(p => new { p.UserId, p.Seconds })
            .ToListAsync();

        return rows.Select(r => new WeeklyEntry(r.UserId, r.Seconds)).ToList();
    }

    public async Task<long> GetWeeklySecondsAsync(Guid userId, int week)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        return await db.WeeklyPlaytimes
            .Where(p => p.ServerId == sid && p.Week == week && p.UserId == userId)
            .Select(p => p.Seconds)
            .FirstOrDefaultAsync();
    }

    public async Task<bool> IsWeekProcessedAsync(int week)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        return await db.WeeklyPrizes.AnyAsync(p => p.ServerId == sid && p.Week == week);
    }

    public async Task<IReadOnlyList<WeeklyPrizeEntry>> GetWeeklyPrizesAsync(int week)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.WeeklyPrizes
            .Where(p => p.ServerId == sid && p.Week == week)
            .OrderBy(p => p.Place)
            .Select(p => new { p.Place, p.UserId, p.Seconds, p.Amount })
            .ToListAsync();

        return rows.Select(r => new WeeklyPrizeEntry(r.Place, r.UserId, r.Seconds, r.Amount)).ToList();
    }

    public async Task<bool> TryPayWeeklyPrizesAsync(int week, IReadOnlyList<WeeklyPrizeEntry> winners)
    {
        if (winners.Count == 0)
            return false;

        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        if (await db.WeeklyPrizes.AnyAsync(p => p.ServerId == sid && p.Week == week))
            return false;

        foreach (var winner in winners.Where(w => w.Amount > 0))
            await EnsureBalanceRowAsync(db, winner.UserId);

        try
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            var now = DateTime.UtcNow;

            foreach (var winner in winners)
            {
                db.WeeklyPrizes.Add(new CreditWeeklyPrizeRow
                {
                    ServerId = sid,
                    Week = week,
                    Place = winner.Place,
                    UserId = winner.UserId,
                    Seconds = winner.Seconds,
                    Amount = winner.Amount,
                    PaidAt = now,
                });
            }

            await db.SaveChangesAsync();

            foreach (var winner in winners.Where(w => w.Amount > 0))
            {
                await ApplyInternalAsync(db, winner.UserId, winner.Amount, CreditTransactionType.EventReward,
                    $"Приз недели: {winner.Place} место", null, week.ToString());
            }

            await tx.CommitAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    public async Task<IReadOnlyList<EconomyDay>> GetEconomyDailyAsync(DateTime sinceUtc)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var refundType = (int) CreditTransactionType.Refund;
        var purchaseType = (int) CreditTransactionType.Purchase;

        var rows = await db.Log
            .Where(l => l.ServerId == sid && l.CreatedAt >= sinceUtc
                        && ((l.Amount > 0 && l.Type != refundType) || l.Type == purchaseType))
            .Select(l => new { l.CreatedAt, l.Amount, l.Type })
            .ToListAsync();

        var days = new SortedDictionary<DateTime, (long Issued, long Spent)>();
        foreach (var row in rows)
        {
            var day = DateTime.SpecifyKind(row.CreatedAt.Date, DateTimeKind.Utc);
            days.TryGetValue(day, out var sum);

            if (row.Type == purchaseType)
                sum.Spent += -row.Amount;
            else
                sum.Issued += row.Amount;

            days[day] = sum;
        }

        return days.Select(d => new EconomyDay(d.Key, d.Value.Issued, d.Value.Spent)).ToList();
    }

    public async Task<IReadOnlyList<PromoUse>> GetPromoUsesAsync(string code, int take)
    {
        code = NormalizePromoCode(code);

        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.PromoUses
            .Where(u => u.ServerId == sid && u.Code == code)
            .OrderByDescending(u => u.UsedAt)
            .Take(Math.Max(1, take))
            .Select(u => new { u.UserId, u.UsedAt })
            .ToListAsync();

        return rows.Select(r => new PromoUse(r.UserId, DateTime.SpecifyKind(r.UsedAt, DateTimeKind.Utc))).ToList();
    }

    public async Task<IReadOnlyList<StreakAward>> ProcessStreaksAsync(IReadOnlyCollection<Guid> users, int seconds, int day,
        int minSeconds, int bonusMax, bool grant)
    {
        var results = new List<StreakAward>();

        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        foreach (var user in users)
        {
            if (grant && bonusMax > 0)
                await EnsureBalanceRowAsync(db, user);

            var row = await db.Streaks.FirstOrDefaultAsync(s => s.ServerId == sid && s.UserId == user);
            if (row == null)
            {
                row = new CreditStreakRow { ServerId = sid, UserId = user, TodayDay = day };
                db.Streaks.Add(row);
            }

            if (row.TodayDay != day)
            {
                row.TodayDay = day;
                row.TodaySeconds = 0;
            }

            row.TodaySeconds += seconds;

            var counted = false;
            if (row.TodaySeconds >= minSeconds && row.LastDay != day)
            {
                row.Current = row.LastDay == day - 1 ? row.Current + 1 : 1;
                row.Best = Math.Max(row.Best, row.Current);
                row.LastDay = day;
                counted = true;
            }

            long bonus = counted && grant ? Math.Min(bonusMax, row.Current) : 0;

            try
            {
                await using var tx = await db.Database.BeginTransactionAsync();
                await db.SaveChangesAsync();

                if (bonus > 0)
                {
                    await ApplyInternalAsync(db, user, bonus, CreditTransactionType.PlaytimeReward,
                        $"Серия заходов: {row.Current} дн.", null, null);
                }

                await tx.CommitAsync();
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                continue;
            }

            if (counted)
                results.Add(new StreakAward(user, row.Current, row.Best, bonus));
        }

        return results;
    }

    public async Task<IReadOnlyList<MilestoneCandidate>> GetMilestoneCandidatesAsync(IReadOnlyCollection<Guid> invitees)
    {
        var list = invitees.ToList();
        if (list.Count == 0)
            return Array.Empty<MilestoneCandidate>();

        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var referrals = await db.Referrals
            .Where(r => r.ServerId == sid && r.RewardedAt != null && r.RejectedAt == null && list.Contains(r.InviteeId))
            .Select(r => new { r.InviteeId, r.InviterId })
            .ToListAsync();

        if (referrals.Count == 0)
            return Array.Empty<MilestoneCandidate>();

        var ids = referrals.Select(r => r.InviteeId).ToList();

        var times = await db.Playtimes
            .Where(p => p.ServerId == sid && ids.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, p => p.Seconds);

        var paid = await db.ReferralMilestones
            .Where(m => m.ServerId == sid && ids.Contains(m.InviteeId))
            .Select(m => new { m.InviteeId, m.Milestone })
            .ToListAsync();

        var paidBy = paid
            .GroupBy(m => m.InviteeId)
            .ToDictionary(g => g.Key, g => (IReadOnlyCollection<int>) g.Select(m => m.Milestone).ToList());

        return referrals
            .Select(r => new MilestoneCandidate(r.InviteeId, r.InviterId, times.GetValueOrDefault(r.InviteeId),
                paidBy.GetValueOrDefault(r.InviteeId) ?? Array.Empty<int>()))
            .ToList();
    }

    public async Task<bool> TryPayReferralMilestoneAsync(Guid invitee, Guid inviter, int milestone, long inviteeReward, long inviterReward)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        if (await db.ReferralMilestones.AnyAsync(m => m.ServerId == sid && m.InviteeId == invitee && m.Milestone == milestone))
            return false;

        if (inviteeReward > 0)
            await EnsureBalanceRowAsync(db, invitee);
        if (inviterReward > 0)
            await EnsureBalanceRowAsync(db, inviter);

        try
        {
            await using var tx = await db.Database.BeginTransactionAsync();

            db.ReferralMilestones.Add(new CreditReferralMilestoneRow
            {
                ServerId = sid,
                InviteeId = invitee,
                Milestone = milestone,
                PaidAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();

            if (inviteeReward > 0)
            {
                await ApplyInternalAsync(db, invitee, inviteeReward, CreditTransactionType.Referral,
                    $"Реферальная ступень {milestone} ч. (приглашённый)", null, inviter.ToString());
            }

            if (inviterReward > 0)
            {
                await ApplyInternalAsync(db, inviter, inviterReward, CreditTransactionType.Referral,
                    $"Реферальная ступень {milestone} ч. (пригласивший)", null, invitee.ToString());
            }

            await tx.CommitAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    public async Task<bool> TryUnlockAchievementAsync(Guid userId, string achievementId, long reward)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        if (await db.Achievements.AnyAsync(a => a.ServerId == sid && a.UserId == userId && a.AchievementId == achievementId))
            return false;

        if (reward > 0)
            await EnsureBalanceRowAsync(db, userId);

        try
        {
            await using var tx = await db.Database.BeginTransactionAsync();

            db.Achievements.Add(new CreditAchievementRow
            {
                ServerId = sid,
                UserId = userId,
                AchievementId = achievementId,
                UnlockedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();

            if (reward > 0)
            {
                await ApplyInternalAsync(db, userId, reward, CreditTransactionType.OtherReward,
                    $"Достижение: {achievementId}", null, achievementId);
            }

            await tx.CommitAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }
}