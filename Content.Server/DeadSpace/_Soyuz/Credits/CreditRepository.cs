// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Content.Server.Database.DeadSpace._Soyuz.Credits;
using Content.Shared.DeadSpace._Soyuz.Credits;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.IoC;

namespace Content.Server.DeadSpace._Soyuz.Credits;

public sealed class CreditRepository : ICreditRepository
{
    [Dependency] private readonly ICreditsDbFactory _factory = default!;

    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public async Task<long> GetBalanceAsync(Guid userId)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        return await db.Balances
            .Where(b => b.ServerId == sid && b.UserId == userId)
            .Select(b => b.Balance)
            .FirstOrDefaultAsync();
    }

    public async Task<bool> TryApplyAsync(Guid userId, long delta, CreditTransactionType type, string reason, Guid? actor, string? refId = null)
    {
        if (delta == 0)
            return false;

        await using var db = _factory.Create();

        if (delta > 0)
            await EnsureBalanceRowAsync(db, userId);

        await using var tx = await db.Database.BeginTransactionAsync();
        if (!await ApplyInternalAsync(db, userId, delta, type, reason, actor, refId))
        {
            await tx.RollbackAsync();
            return false;
        }

        await tx.CommitAsync();
        return true;
    }

    public async Task<(IReadOnlyList<CreditLogEntry> Entries, bool HasMore)> GetLogAsync(
        Guid? userId, int page, int pageSize, CreditLogFilter? filter = null)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var query = db.Log.Where(l => l.ServerId == sid);

        if (userId is { } uid)
            query = query.Where(l => l.UserId == uid);

        if (filter?.Type is { } type)
        {
            var typeId = (int) type;
            query = query.Where(l => l.Type == typeId);
        }

        if (filter?.Actor is { } actor)
            query = query.Where(l => l.ActorUserId == actor);

        if (!string.IsNullOrWhiteSpace(filter?.ReasonContains))
        {
            var term = filter!.ReasonContains!.Trim().ToLowerInvariant();
            query = query.Where(l => l.Reason.ToLower().Contains(term));
        }

        var rows = await query
            .OrderByDescending(l => l.Id)
            .Skip(Math.Max(0, page) * pageSize)
            .Take(pageSize + 1)
            .ToListAsync();

        var hasMore = rows.Count > pageSize;
        var entries = rows.Take(pageSize)
            .Select(l => new CreditLogEntry(l.Id, l.UserId, l.ActorUserId, l.Amount,
                (CreditTransactionType) l.Type, l.Reason, DateTime.SpecifyKind(l.CreatedAt, DateTimeKind.Utc)))
            .ToList();

        return (entries, hasMore);
    }

    public async Task<long> GetPlaytimeSecondsAsync(Guid userId)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        return await db.Playtimes
            .Where(p => p.ServerId == sid && p.UserId == userId)
            .Select(p => p.Seconds)
            .FirstOrDefaultAsync();
    }

    public async Task AddPlaytimeAsync(IReadOnlyCollection<Guid> users, int seconds)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        foreach (var user in users)
        {
            var rows = await db.Playtimes
                .Where(p => p.ServerId == sid && p.UserId == user)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Seconds, p => p.Seconds + seconds));

            if (rows != 0)
                continue;

            db.Playtimes.Add(new CreditPlaytimeRow { ServerId = sid, UserId = user, Seconds = seconds });
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
            }
        }

        var week = CreditWeeks.WeekOf(DateTime.UtcNow);
        foreach (var user in users)
        {
            var updated = await db.WeeklyPlaytimes
                .Where(p => p.ServerId == sid && p.Week == week && p.UserId == user)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Seconds, p => p.Seconds + seconds));

            if (updated != 0)
                continue;

            db.WeeklyPlaytimes.Add(new CreditWeeklyPlaytimeRow { ServerId = sid, Week = week, UserId = user, Seconds = seconds });
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                await db.WeeklyPlaytimes
                    .Where(p => p.ServerId == sid && p.Week == week && p.UserId == user)
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.Seconds, p => p.Seconds + seconds));
            }
        }
    }

    public async Task<IReadOnlyList<PlaytimeRewardResult>> RewardPlaytimeAsync(IReadOnlyCollection<Guid> users, long perHour)
    {
        var results = new List<PlaytimeRewardResult>();
        if (perHour <= 0)
            return results;

        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        foreach (var user in users)
        {
            var row = await db.Playtimes
                .Where(p => p.ServerId == sid && p.UserId == user)
                .Select(p => new { p.Seconds, p.HoursRewarded })
                .FirstOrDefaultAsync();

            if (row == null)
                continue;

            var hours = row.Seconds / 3600 - row.HoursRewarded;
            if (hours <= 0)
                continue;

            await EnsureBalanceRowAsync(db, user);

            await using var tx = await db.Database.BeginTransactionAsync();
            var oldRewarded = row.HoursRewarded;
            var newRewarded = oldRewarded + hours;
            var marked = await db.Playtimes
                .Where(p => p.ServerId == sid && p.UserId == user && p.HoursRewarded == oldRewarded)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.HoursRewarded, newRewarded));

            if (marked == 0)
            {
                await tx.RollbackAsync();
                continue;
            }

            var amount = hours * perHour;
            await ApplyInternalAsync(db, user, amount, CreditTransactionType.PlaytimeReward,
                $"Награда за время игры ({hours} ч.)", null, null);

            await tx.CommitAsync();
            results.Add(new PlaytimeRewardResult(user, hours, amount));
        }

        return results;
    }

    public async Task<string> GetOrCreateReferralCodeAsync(Guid userId)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        for (var attempt = 0; attempt < 10; attempt++)
        {
            var existing = await db.ReferralCodes
                .Where(c => c.ServerId == sid && c.UserId == userId)
                .Select(c => c.Code)
                .FirstOrDefaultAsync();

            if (existing != null)
                return existing;

            db.ReferralCodes.Add(new CreditReferralCodeRow { ServerId = sid, UserId = userId, Code = GenerateCode() });
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
            }
        }

        throw new InvalidOperationException("Не удалось создать реферальный код.");
    }

    public async Task<ReferralApplyResult> ApplyReferralCodeAsync(Guid invitee, string code)
    {
        code = code.Trim().ToUpperInvariant();

        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var inviter = await db.ReferralCodes
            .Where(c => c.ServerId == sid && c.Code == code)
            .Select(c => (Guid?) c.UserId)
            .FirstOrDefaultAsync();

        if (inviter == null)
            return ReferralApplyResult.UnknownCode;

        if (inviter.Value == invitee)
            return ReferralApplyResult.SelfReferral;

        if (await db.Referrals.AnyAsync(r => r.ServerId == sid && r.InviteeId == invitee))
            return ReferralApplyResult.AlreadyApplied;

        db.Referrals.Add(new CreditReferralRow
        {
            ServerId = sid,
            InviteeId = invitee,
            InviterId = inviter.Value,
            Code = code,
            AppliedAt = DateTime.UtcNow,
        });

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return ReferralApplyResult.AlreadyApplied;
        }

        return ReferralApplyResult.Ok;
    }

    public async Task<ReferralStatus> GetReferralStatusAsync(Guid invitee)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var row = await db.Referrals
            .Where(r => r.ServerId == sid && r.InviteeId == invitee)
            .Select(r => new { r.RewardedAt, r.RejectedAt })
            .FirstOrDefaultAsync();

        return row == null
            ? new ReferralStatus(false, false, false)
            : new ReferralStatus(true, row.RewardedAt != null, row.RejectedAt != null);
    }

    public async Task<ReferralStats> GetReferralStatsAsync(Guid inviter)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var invitees = await db.Referrals
            .Where(r => r.ServerId == sid && r.InviterId == inviter)
            .Select(r => new { r.InviteeId, r.RewardedAt, r.RejectedAt })
            .ToListAsync();

        var rewardedIds = invitees
            .Where(i => i.RewardedAt != null)
            .Select(i => i.InviteeId.ToString())
            .ToList();

        long earned = 0;
        if (rewardedIds.Count > 0)
        {
            var refType = (int) CreditTransactionType.Referral;
            earned = await db.Log
                .Where(l => l.ServerId == sid && l.UserId == inviter && l.Type == refType
                            && l.RefId != null && rewardedIds.Contains(l.RefId))
                .SumAsync(l => l.Amount);
        }

        var pending = invitees.Count(i => i.RewardedAt == null && i.RejectedAt == null);
        return new ReferralStats(invitees.Count, rewardedIds.Count, pending, earned);
    }

    public async Task<IReadOnlyList<PendingReferral>> GetPendingReferralsAsync(IReadOnlyCollection<Guid> invitees)
    {
        var list = invitees.ToList();
        if (list.Count == 0)
            return Array.Empty<PendingReferral>();

        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var pending = await db.Referrals
            .Where(r => r.ServerId == sid && r.RewardedAt == null && r.RejectedAt == null && list.Contains(r.InviteeId))
            .Select(r => new { r.InviteeId, r.InviterId })
            .ToListAsync();

        if (pending.Count == 0)
            return Array.Empty<PendingReferral>();

        var ids = pending.Select(p => p.InviteeId).ToList();
        var times = await db.Playtimes
            .Where(p => p.ServerId == sid && ids.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, p => p.Seconds);

        return pending
            .Select(p => new PendingReferral(p.InviteeId, p.InviterId, times.GetValueOrDefault(p.InviteeId)))
            .ToList();
    }

    public async Task<bool> TryCompleteReferralAsync(Guid invitee, Guid inviter, long inviteeReward, long inviterReward)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        if (inviteeReward > 0)
            await EnsureBalanceRowAsync(db, invitee);
        if (inviterReward > 0)
            await EnsureBalanceRowAsync(db, inviter);

        await using var tx = await db.Database.BeginTransactionAsync();

        var now = DateTime.UtcNow;
        var marked = await db.Referrals
            .Where(r => r.ServerId == sid && r.InviteeId == invitee && r.RewardedAt == null && r.RejectedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.RewardedAt, (DateTime?) now));

        if (marked == 0)
        {
            await tx.RollbackAsync();
            return false;
        }

        if (inviteeReward > 0)
            await ApplyInternalAsync(db, invitee, inviteeReward, CreditTransactionType.Referral,
                "Реферальная награда (приглашённый)", null, inviter.ToString());

        if (inviterReward > 0)
            await ApplyInternalAsync(db, inviter, inviterReward, CreditTransactionType.Referral,
                "Реферальная награда (пригласивший)", null, invitee.ToString());

        await tx.CommitAsync();
        return true;
    }

    public async Task<Dictionary<string, OwnedProduct>> GetOwnedAsync(Guid userId)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        var now = DateTime.UtcNow;

        var rows = await db.Owned
            .Where(o => o.ServerId == sid && o.UserId == userId && (o.ExpiresAt == null || o.ExpiresAt > now))
            .Select(o => new { o.ProductId, o.ExpiresAt, o.Equipped, o.AutoRenew })
            .ToListAsync();

        return rows.ToDictionary(
            r => r.ProductId,
            r => new OwnedProduct(
                r.ExpiresAt == null ? null : DateTime.SpecifyKind(r.ExpiresAt.Value, DateTimeKind.Utc),
                r.Equipped,
                r.AutoRenew));
    }

    public async Task<PurchaseDbResult> TryPurchaseAsync(Guid userId, string productId, long price, int? durationDays,
        IReadOnlyCollection<string> exclusiveSiblings, CategoryLimit? limit = null, bool auto = false)
    {
        await using var db = _factory.Create();
        var now = DateTime.UtcNow;
        var hasRow = false;

        try
        {
            await using var tx = await db.Database.BeginTransactionAsync();

            if (!await ApplyInternalAsync(db, userId, -price, CreditTransactionType.Purchase,
                    auto ? $"Автопродление: {productId}" : $"Покупка: {productId}", userId, productId))
            {
                await tx.RollbackAsync();
                return PurchaseDbResult.Insufficient;
            }

            var (grant, hadRow) = await GrantOwnedAsync(db, userId, productId, durationDays, exclusiveSiblings.ToList(), limit, now);
            hasRow = hadRow;
            if (grant != PurchaseDbResult.Ok)
            {
                await tx.RollbackAsync();
                return grant;
            }

            db.Purchases.Add(new CreditPurchaseRow
            {
                ServerId = db.CurrentServerId,
                UserId = userId,
                ProductId = productId,
                Price = price,
                CreatedAt = now,
            });
            await db.SaveChangesAsync();

            await tx.CommitAsync();
            return PurchaseDbResult.Ok;
        }
        catch (DbUpdateException) when (!hasRow)
        {
            return PurchaseDbResult.AlreadyOwned;
        }
    }

    public async Task<EquipDbResult> SetEquippedAsync(Guid userId, string productId, bool equipped,
        IReadOnlyCollection<string> exclusiveSiblings)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        var now = DateTime.UtcNow;
        var siblings = exclusiveSiblings.ToList();

        await using var tx = await db.Database.BeginTransactionAsync();

        var rows = await db.Owned
            .Where(o => o.ServerId == sid && o.UserId == userId && o.ProductId == productId
                        && (o.ExpiresAt == null || o.ExpiresAt > now))
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.Equipped, equipped));

        if (rows == 0)
        {
            await tx.RollbackAsync();
            return EquipDbResult.NotOwned;
        }

        if (equipped && siblings.Count > 0)
        {
            await db.Owned
                .Where(o => o.ServerId == sid && o.UserId == userId && siblings.Contains(o.ProductId))
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.Equipped, false));
        }

        await tx.CommitAsync();
        return EquipDbResult.Ok;
    }

    public async Task<long> GetGrantedByActorSinceAsync(Guid actor, DateTime sinceUtc)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        var manual = ManualGrantTypes;

        return await db.Log
            .Where(l => l.ServerId == sid && l.ActorUserId == actor && l.Amount > 0
                        && l.CreatedAt >= sinceUtc && manual.Contains(l.Type))
            .SumAsync(l => l.Amount);
    }

    public async Task<Guid?> FindReferralCodeOwnerAsync(string code)
    {
        code = code.Trim().ToUpperInvariant();

        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        return await db.ReferralCodes
            .Where(c => c.ServerId == sid && c.Code == code)
            .Select(c => (Guid?) c.UserId)
            .FirstOrDefaultAsync();
    }

    public async Task RejectReferralAsync(Guid invitee)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        var now = DateTime.UtcNow;

        await db.Referrals
            .Where(r => r.ServerId == sid && r.InviteeId == invitee && r.RewardedAt == null && r.RejectedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.RejectedAt, (DateTime?) now));
    }

    public async Task<RefundDbResult> TryRefundAsync(Guid userId, string productId, Guid? actor, string reason)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        await EnsureBalanceRowAsync(db, userId);
        await using var tx = await db.Database.BeginTransactionAsync();

        var purchases = await db.Purchases
            .Where(p => p.ServerId == sid && p.UserId == userId && p.ProductId == productId && p.RefundedAt == null)
            .Select(p => new { p.Id, p.Price })
            .ToListAsync();

        if (purchases.Count == 0)
        {
            await tx.RollbackAsync();
            return new RefundDbResult(RefundDbStatus.NothingToRefund, 0);
        }

        var ids = purchases.Select(p => p.Id).ToList();
        var now = DateTime.UtcNow;
        var marked = await db.Purchases
            .Where(p => p.ServerId == sid && ids.Contains(p.Id) && p.RefundedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.RefundedAt, (DateTime?) now));

        if (marked != ids.Count)
        {
            await tx.RollbackAsync();
            return new RefundDbResult(RefundDbStatus.NothingToRefund, 0);
        }

        var total = purchases.Sum(p => p.Price);

        await ApplyInternalAsync(db, userId, total, CreditTransactionType.Refund, reason, actor, productId);

        await db.Owned
            .Where(o => o.ServerId == sid && o.UserId == userId && o.ProductId == productId)
            .ExecuteDeleteAsync();

        await tx.CommitAsync();
        return new RefundDbResult(RefundDbStatus.Ok, total);
    }

    public async Task<PromoCreateResult> CreatePromoAsync(string code, long credits, string? productId, int? maxUses,
        DateTime? expiresAtUtc, Guid? createdBy)
    {
        code = NormalizePromoCode(code);

        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        if (await db.Promos.AnyAsync(p => p.ServerId == sid && p.Code == code))
            return PromoCreateResult.AlreadyExists;

        db.Promos.Add(new CreditPromoRow
        {
            ServerId = sid,
            Code = code,
            Credits = credits,
            ProductId = productId,
            MaxUses = maxUses,
            ExpiresAt = expiresAtUtc,
            CreatedBy = createdBy,
            CreatedAt = DateTime.UtcNow,
        });

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return PromoCreateResult.AlreadyExists;
        }

        return PromoCreateResult.Ok;
    }

    public async Task<PromoInfo?> GetPromoAsync(string code)
    {
        code = NormalizePromoCode(code);

        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var row = await db.Promos
            .Where(p => p.ServerId == sid && p.Code == code)
            .FirstOrDefaultAsync();

        return row == null ? null : ToInfo(row);
    }

    public async Task<IReadOnlyList<PromoInfo>> ListPromosAsync(int take)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Promos
            .Where(p => p.ServerId == sid)
            .OrderByDescending(p => p.CreatedAt)
            .Take(Math.Max(1, take))
            .ToListAsync();

        return rows.Select(ToInfo).ToList();
    }

    public async Task<bool> SetPromoDisabledAsync(string code, bool disabled)
    {
        code = NormalizePromoCode(code);

        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Promos
            .Where(p => p.ServerId == sid && p.Code == code)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Disabled, disabled));

        return rows != 0;
    }

    public async Task<PromoRedeemDbResult> TryRedeemPromoAsync(Guid userId, string code, string? productId, int? durationDays,
        IReadOnlyCollection<string> siblings, CategoryLimit? limit)
    {
        code = NormalizePromoCode(code);

        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        var now = DateTime.UtcNow;

        var promo = await db.Promos
            .Where(p => p.ServerId == sid && p.Code == code)
            .Select(p => new { p.Credits, p.ProductId, p.ExpiresAt, p.Disabled })
            .FirstOrDefaultAsync();

        if (promo == null)
            return new PromoRedeemDbResult(PromoRedeemStatus.Unknown);
        if (promo.Disabled)
            return new PromoRedeemDbResult(PromoRedeemStatus.Disabled);
        if (promo.ExpiresAt != null && promo.ExpiresAt <= now)
            return new PromoRedeemDbResult(PromoRedeemStatus.Expired);
        if (promo.ProductId != productId)
            return new PromoRedeemDbResult(PromoRedeemStatus.Unknown);

        if (await db.PromoUses.AnyAsync(u => u.ServerId == sid && u.Code == code && u.UserId == userId))
            return new PromoRedeemDbResult(PromoRedeemStatus.AlreadyUsed);

        await EnsureBalanceRowAsync(db, userId);

        try
        {
            await using var tx = await db.Database.BeginTransactionAsync();

            var taken = await db.Promos
                .Where(p => p.ServerId == sid && p.Code == code && !p.Disabled && (p.MaxUses == null || p.Uses < p.MaxUses))
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Uses, p => p.Uses + 1));

            if (taken == 0)
            {
                await tx.RollbackAsync();
                return new PromoRedeemDbResult(PromoRedeemStatus.Exhausted);
            }

            db.PromoUses.Add(new CreditPromoUseRow { ServerId = sid, Code = code, UserId = userId, UsedAt = now });
            await db.SaveChangesAsync();

            if (promo.ProductId != null)
            {
                var (grant, _) = await GrantOwnedAsync(db, userId, promo.ProductId, durationDays, siblings.ToList(), limit, now);
                if (grant != PurchaseDbResult.Ok)
                {
                    await tx.RollbackAsync();
                    return new PromoRedeemDbResult(grant == PurchaseDbResult.CategoryLimit
                        ? PromoRedeemStatus.CategoryLimit
                        : PromoRedeemStatus.AlreadyOwned);
                }
            }

            var reason = promo.ProductId == null
                ? $"Промокод {code}"
                : promo.Credits > 0
                    ? $"Промокод {code} (и товар {promo.ProductId})"
                    : $"Промокод {code}: товар {promo.ProductId}";

            await ApplyInternalAsync(db, userId, promo.Credits, CreditTransactionType.PromoCode, reason, null, code);

            await tx.CommitAsync();
            return new PromoRedeemDbResult(PromoRedeemStatus.Ok, promo.Credits, promo.ProductId);
        }
        catch (DbUpdateException)
        {
            return new PromoRedeemDbResult(PromoRedeemStatus.AlreadyUsed);
        }
    }

    public async Task<Dictionary<string, int>> GetSoldCountsAsync()
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Purchases
            .Where(p => p.ServerId == sid && p.RefundedAt == null)
            .GroupBy(p => p.ProductId)
            .Select(g => new { ProductId = g.Key, Count = g.Count() })
            .ToListAsync();

        return rows.ToDictionary(r => r.ProductId, r => r.Count);
    }

    public async Task<int> GetSoldCountAsync(string productId)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        return await db.Purchases.CountAsync(p => p.ServerId == sid && p.ProductId == productId && p.RefundedAt == null);
    }

    public async Task<EconomyStats> GetEconomyStatsAsync(DateTime sinceUtc)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var inCirculation = await db.Balances.Where(b => b.ServerId == sid).SumAsync(b => b.Balance);
        var players = await db.Balances.CountAsync(b => b.ServerId == sid && b.Balance > 0);

        var refundType = (int) CreditTransactionType.Refund;
        var purchaseType = (int) CreditTransactionType.Purchase;
        var takeType = (int) CreditTransactionType.AdminTake;

        var log = db.Log.Where(l => l.ServerId == sid && l.CreatedAt >= sinceUtc);

        var issued = await log.Where(l => l.Amount > 0 && l.Type != refundType).SumAsync(l => l.Amount);
        var spent = -await log.Where(l => l.Type == purchaseType).SumAsync(l => l.Amount);
        var taken = -await log.Where(l => l.Type == takeType).SumAsync(l => l.Amount);
        var refunded = await log.Where(l => l.Type == refundType).SumAsync(l => l.Amount);

        var top = await db.Purchases
            .Where(p => p.ServerId == sid && p.RefundedAt == null && p.CreatedAt >= sinceUtc)
            .GroupBy(p => p.ProductId)
            .Select(g => new { ProductId = g.Key, Count = g.Count(), Revenue = g.Sum(p => p.Price) })
            .OrderByDescending(x => x.Count)
            .Take(5)
            .ToListAsync();

        return new EconomyStats(inCirculation, players, issued, spent, taken, refunded,
            top.Select(t => new ProductSales(t.ProductId, t.Count, t.Revenue)).ToList());
    }

    public async Task<IReadOnlyList<ActiveOwned>> GetActiveOwnedAsync(IReadOnlyCollection<string>? productIds, DateTime? expiringBeforeUtc)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        var now = DateTime.UtcNow;

        var query = db.Owned.Where(o => o.ServerId == sid && (o.ExpiresAt == null || o.ExpiresAt > now));

        if (productIds != null)
        {
            var ids = productIds.ToList();
            query = query.Where(o => ids.Contains(o.ProductId));
        }

        if (expiringBeforeUtc is { } before)
            query = query.Where(o => o.ExpiresAt != null && o.ExpiresAt <= before);

        var rows = await query.Select(o => new { o.UserId, o.ProductId, o.ExpiresAt }).ToListAsync();
        return rows.Select(r => new ActiveOwned(r.UserId, r.ProductId,
            r.ExpiresAt == null ? null : DateTime.SpecifyKind(r.ExpiresAt.Value, DateTimeKind.Utc))).ToList();
    }

    public async Task<Dictionary<Guid, string>> GetDiscordIdsAsync(IReadOnlyCollection<Guid> userIds)
    {
        if (userIds.Count == 0)
            return new Dictionary<Guid, string>();

        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        var ids = userIds.ToList();

        var rows = await db.DiscordLinks
            .Where(l => l.ServerId == sid && ids.Contains(l.UserId))
            .Select(l => new { l.UserId, l.DiscordId })
            .ToListAsync();

        return rows.ToDictionary(r => r.UserId, r => r.DiscordId);
    }

    public async Task<IReadOnlyList<BalanceEntry>> GetTopBalancesAsync(int take)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Balances
            .Where(b => b.ServerId == sid && b.Balance > 0)
            .OrderByDescending(b => b.Balance)
            .ThenBy(b => b.UserId)
            .Take(Math.Max(1, take))
            .Select(b => new { b.UserId, b.Balance })
            .ToListAsync();

        return rows.Select(r => new BalanceEntry(r.UserId, r.Balance)).ToList();
    }

    public async Task<DiscordLinkDbResult> TryLinkDiscordAsync(Guid userId, string discordId)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        if (await db.DiscordLinks.AnyAsync(l => l.ServerId == sid && l.DiscordId == discordId))
            return DiscordLinkDbResult.DiscordAlreadyLinked;

        if (await db.DiscordLinks.AnyAsync(l => l.ServerId == sid && l.UserId == userId))
            return DiscordLinkDbResult.UserAlreadyLinked;

        db.DiscordLinks.Add(new CreditDiscordLinkRow
        {
            ServerId = sid,
            UserId = userId,
            DiscordId = discordId,
            LinkedAt = DateTime.UtcNow,
        });

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return DiscordLinkDbResult.DiscordAlreadyLinked;
        }

        return DiscordLinkDbResult.Ok;
    }

    public async Task<Guid?> FindUserByDiscordAsync(string discordId)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        return await db.DiscordLinks
            .Where(l => l.ServerId == sid && l.DiscordId == discordId)
            .Select(l => (Guid?) l.UserId)
            .FirstOrDefaultAsync();
    }

    public async Task<string?> GetDiscordIdAsync(Guid userId)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        return await db.DiscordLinks
            .Where(l => l.ServerId == sid && l.UserId == userId)
            .Select(l => l.DiscordId)
            .FirstOrDefaultAsync();
    }

    public async Task<bool> UnlinkDiscordAsync(Guid userId)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.DiscordLinks
            .Where(l => l.ServerId == sid && l.UserId == userId)
            .ExecuteDeleteAsync();

        return rows != 0;
    }

    public async Task<CleanupResult> CleanupAsync(DateTime cutoffUtc)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var owned = await db.Owned
            .Where(o => o.ServerId == sid && o.ExpiresAt != null && o.ExpiresAt < cutoffUtc)
            .ExecuteDeleteAsync();

        var referrals = await db.Referrals
            .Where(r => r.ServerId == sid && r.RewardedAt == null && r.AppliedAt < cutoffUtc)
            .ExecuteDeleteAsync();

        var oldCodes = await db.Promos
            .Where(p => p.ServerId == sid && p.ExpiresAt != null && p.ExpiresAt < cutoffUtc)
            .Select(p => p.Code)
            .ToListAsync();

        var promos = 0;
        if (oldCodes.Count > 0)
        {
            await db.PromoUses
                .Where(u => u.ServerId == sid && oldCodes.Contains(u.Code))
                .ExecuteDeleteAsync();

            promos = await db.Promos
                .Where(p => p.ServerId == sid && oldCodes.Contains(p.Code))
                .ExecuteDeleteAsync();
        }

        var oldestWeek = CreditWeeks.WeekOf(DateTime.UtcNow) - 12;
        await db.WeeklyPlaytimes
            .Where(w => w.ServerId == sid && w.Week < oldestWeek)
            .ExecuteDeleteAsync();

        return new CleanupResult(owned, referrals, promos);
    }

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
        var graceFrom = DateTime.UtcNow.AddHours(-6);

        var rows = await db.Owned
            .Where(o => o.ServerId == sid && o.AutoRenew && o.ExpiresAt != null
                        && o.ExpiresAt > graceFrom && o.ExpiresAt <= beforeUtc)
            .Select(o => new { o.UserId, o.ProductId, o.ExpiresAt })
            .ToListAsync();

        return rows.Select(r => new ActiveOwned(r.UserId, r.ProductId,
            DateTime.SpecifyKind(r.ExpiresAt!.Value, DateTimeKind.Utc))).ToList();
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

        return await db.WeeklyPrizes.AnyAsync(p => p.ServerId == sid && p.Week == week && p.Place == 0);
    }

    public async Task<IReadOnlyList<WeeklyPrizeEntry>> GetWeeklyPrizesAsync(int week)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.WeeklyPrizes
            .Where(p => p.ServerId == sid && p.Week == week && p.Place > 0)
            .OrderBy(p => p.Place)
            .Select(p => new { p.Place, p.UserId, p.Seconds, p.Amount })
            .ToListAsync();

        return rows.Select(r => new WeeklyPrizeEntry(r.Place, r.UserId, r.Seconds, r.Amount)).ToList();
    }

    public async Task<bool> TryPayWeeklyPrizesAsync(int week, IReadOnlyList<WeeklyPrizeEntry> winners)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        var now = DateTime.UtcNow;

        foreach (var w in winners)
        {
            if (w.Amount > 0)
                await EnsureBalanceRowAsync(db, w.UserId);
        }

        try
        {
            await using var tx = await db.Database.BeginTransactionAsync();

            db.WeeklyPrizes.Add(new CreditWeeklyPrizeRow
            {
                ServerId = sid, Week = week, Place = 0, UserId = Guid.Empty, Seconds = 0, Amount = 0, PaidAt = now,
            });

            foreach (var w in winners)
            {
                db.WeeklyPrizes.Add(new CreditWeeklyPrizeRow
                {
                    ServerId = sid, Week = week, Place = w.Place, UserId = w.UserId,
                    Seconds = w.Seconds, Amount = w.Amount, PaidAt = now,
                });
            }

            await db.SaveChangesAsync();

            foreach (var w in winners)
            {
                if (w.Amount <= 0)
                    continue;

                await ApplyInternalAsync(db, w.UserId, w.Amount, CreditTransactionType.WeeklyPrize,
                    $"Приз недели: {w.Place} место ({w.Seconds / 3600} ч.)", null, week.ToString());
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
            .Where(l => l.ServerId == sid && l.CreatedAt >= sinceUtc)
            .GroupBy(l => new { l.CreatedAt.Year, l.CreatedAt.Month, l.CreatedAt.Day })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                g.Key.Day,
                Issued = g.Sum(l => l.Amount > 0 && l.Type != refundType ? l.Amount : 0L),
                Spent = g.Sum(l => l.Type == purchaseType ? -l.Amount : 0L),
            })
            .ToListAsync();

        return rows
            .Select(r => new EconomyDay(new DateTime(r.Year, r.Month, r.Day, 0, 0, 0, DateTimeKind.Utc), r.Issued, r.Spent))
            .OrderBy(r => r.Day)
            .ToList();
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

        return rows.Select(u => new PromoUse(u.UserId, DateTime.SpecifyKind(u.UsedAt, DateTimeKind.Utc))).ToList();
    }

    public async Task<IReadOnlyList<StreakAward>> ProcessStreaksAsync(IReadOnlyCollection<Guid> users, int seconds, int day,
        int minSeconds, int bonusMax, bool grant)
    {
        var awards = new List<StreakAward>();

        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        foreach (var user in users)
        {
            var row = await db.Streaks.FirstOrDefaultAsync(s => s.ServerId == sid && s.UserId == user);
            var isNew = row == null;
            row ??= new CreditStreakRow { ServerId = sid, UserId = user };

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
                row.LastDay = day;
                row.Best = Math.Max(row.Best, row.Current);
                counted = true;
            }

            if (isNew)
                db.Streaks.Add(row);

            long bonus = counted && grant && bonusMax > 0 ? Math.Min(row.Current, bonusMax) : 0;

            try
            {
                if (bonus > 0)
                {
                    await EnsureBalanceRowAsync(db, user);
                    await using var tx = await db.Database.BeginTransactionAsync();
                    await db.SaveChangesAsync();
                    await ApplyInternalAsync(db, user, bonus, CreditTransactionType.StreakBonus,
                        $"Серия заходов: {row.Current} дн.", null, day.ToString());
                    await tx.CommitAsync();
                }
                else
                {
                    await db.SaveChangesAsync();
                }
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                continue;
            }

            if (counted)
                awards.Add(new StreakAward(user, row.Current, row.Best, bonus));
        }

        return awards;
    }

    public async Task<IReadOnlyList<MilestoneCandidate>> GetMilestoneCandidatesAsync(IReadOnlyCollection<Guid> invitees)
    {
        if (invitees.Count == 0)
            return Array.Empty<MilestoneCandidate>();

        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var referrals = await db.Referrals
            .Where(r => r.ServerId == sid && r.RewardedAt != null && r.RejectedAt == null && invitees.Contains(r.InviteeId))
            .Select(r => new { r.InviteeId, r.InviterId })
            .ToListAsync();

        if (referrals.Count == 0)
            return Array.Empty<MilestoneCandidate>();

        var ids = referrals.Select(r => r.InviteeId).ToList();

        var playtime = await db.Playtimes
            .Where(p => p.ServerId == sid && ids.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, p => p.Seconds);

        var paid = (await db.ReferralMilestones
                .Where(m => m.ServerId == sid && ids.Contains(m.InviteeId))
                .Select(m => new { m.InviteeId, m.Milestone })
                .ToListAsync())
            .GroupBy(m => m.InviteeId)
            .ToDictionary(g => g.Key, g => (IReadOnlyCollection<int>) g.Select(m => m.Milestone).ToList());

        return referrals
            .Select(r => new MilestoneCandidate(r.InviteeId, r.InviterId,
                playtime.GetValueOrDefault(r.InviteeId),
                paid.GetValueOrDefault(r.InviteeId) ?? Array.Empty<int>()))
            .ToList();
    }

    public async Task<bool> TryPayReferralMilestoneAsync(Guid invitee, Guid inviter, int milestone, long inviteeReward,
        long inviterReward)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        if (inviteeReward > 0)
            await EnsureBalanceRowAsync(db, invitee);
        if (inviterReward > 0)
            await EnsureBalanceRowAsync(db, inviter);

        try
        {
            await using var tx = await db.Database.BeginTransactionAsync();

            db.ReferralMilestones.Add(new CreditReferralMilestoneRow
            {
                ServerId = sid, InviteeId = invitee, Milestone = milestone, PaidAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();

            if (inviteeReward > 0)
                await ApplyInternalAsync(db, invitee, inviteeReward, CreditTransactionType.ReferralMilestone,
                    $"Реферальная награда, ступень {milestone} (приглашённый)", null, inviter.ToString());

            if (inviterReward > 0)
                await ApplyInternalAsync(db, inviter, inviterReward, CreditTransactionType.ReferralMilestone,
                    $"Реферальная награда, ступень {milestone} (пригласивший)", null, invitee.ToString());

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

        if (reward > 0)
            await EnsureBalanceRowAsync(db, userId);

        try
        {
            await using var tx = await db.Database.BeginTransactionAsync();

            db.Achievements.Add(new CreditAchievementRow
            {
                ServerId = sid, UserId = userId, AchievementId = achievementId, UnlockedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();

            if (reward > 0)
                await ApplyInternalAsync(db, userId, reward, CreditTransactionType.Achievement,
                    $"Достижение: {achievementId}", null, achievementId);

            await tx.CommitAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    private static async Task<bool> ApplyInternalAsync(SoyuzCreditsDbContext db, Guid userId, long delta,
        CreditTransactionType type, string reason, Guid? actor, string? refId)
    {
        var sid = db.CurrentServerId;
        var now = DateTime.UtcNow;

        var rows = await db.Balances
            .Where(b => b.ServerId == sid && b.UserId == userId && b.Balance + delta >= 0)
            .ExecuteUpdateAsync(s => s
                .SetProperty(b => b.Balance, b => b.Balance + delta)
                .SetProperty(b => b.UpdatedAt, now));

        if (rows == 0)
            return false;

        db.Log.Add(new CreditLogRow
        {
            ServerId = sid,
            UserId = userId,
            ActorUserId = actor,
            Amount = delta,
            Type = (int) type,
            Reason = reason,
            RefId = refId,
            CreatedAt = now,
        });
        await db.SaveChangesAsync();
        return true;
    }

    /// <summary>
    /// Выдаёт товар: действующий со сроком продлевает, иначе добавляет надетую строку (товары той же группы снимаются)
    /// Лимит категории проверяется только для нового или истёкшего товара. Новую строку сохраняет вызывающий (SaveChangesAsync)
    /// </summary>
    private static async Task<(PurchaseDbResult Result, bool HadRow)> GrantOwnedAsync(SoyuzCreditsDbContext db, Guid userId,
        string productId, int? durationDays, IReadOnlyCollection<string> exclusiveSiblings, CategoryLimit? limit, DateTime now)
    {
        var sid = db.CurrentServerId;
        var siblings = exclusiveSiblings.ToList();

        var existing = await db.Owned
            .Where(o => o.ServerId == sid && o.UserId == userId && o.ProductId == productId)
            .Select(o => new { o.ExpiresAt })
            .FirstOrDefaultAsync();

        var hadRow = existing != null;
        var active = existing != null && (existing.ExpiresAt == null || existing.ExpiresAt > now);

        if (!active && limit != null)
        {
            var ids = limit.ProductIds.ToList();
            var count = await db.Owned.CountAsync(o => o.ServerId == sid && o.UserId == userId
                                                       && o.ProductId != productId && ids.Contains(o.ProductId)
                                                       && (o.ExpiresAt == null || o.ExpiresAt > now));
            if (count >= limit.Max)
                return (PurchaseDbResult.CategoryLimit, hadRow);
        }

        if (hadRow)
        {
            var timed = db.Owned.Where(o => o.ServerId == sid && o.UserId == userId
                                            && o.ProductId == productId && o.ExpiresAt != null);
            int changed;
            if (durationDays is { } days)
            {
                var fromNow = now.AddDays(days);
                changed = await timed.ExecuteUpdateAsync(s => s.SetProperty(
                    o => o.ExpiresAt,
                    o => (DateTime?) (o.ExpiresAt > now ? o.ExpiresAt!.Value.AddDays(days) : fromNow)));
            }
            else
            {
                changed = await timed.ExecuteUpdateAsync(s => s.SetProperty(o => o.ExpiresAt, (DateTime?) null));
            }

            return (changed == 0 ? PurchaseDbResult.AlreadyOwned : PurchaseDbResult.Ok, hadRow);
        }

        if (siblings.Count > 0)
        {
            await db.Owned
                .Where(o => o.ServerId == sid && o.UserId == userId && siblings.Contains(o.ProductId))
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.Equipped, false));
        }

        db.Owned.Add(new CreditOwnedRow
        {
            ServerId = sid,
            UserId = userId,
            ProductId = productId,
            Equipped = true,
            ExpiresAt = durationDays is { } d ? now.AddDays(d) : null,
        });

        return (PurchaseDbResult.Ok, hadRow);
    }

    private static string NormalizePromoCode(string code) => code.Trim().ToUpperInvariant();

    private static PromoInfo ToInfo(CreditPromoRow p) => new(p.Code, p.Credits, p.ProductId, p.MaxUses, p.Uses,
        p.ExpiresAt == null ? null : DateTime.SpecifyKind(p.ExpiresAt.Value, DateTimeKind.Utc),
        p.Disabled, p.CreatedBy, DateTime.SpecifyKind(p.CreatedAt, DateTimeKind.Utc));

    private static readonly int[] ManualGrantTypes =
    {
        (int) CreditTransactionType.AdminGive,
        (int) CreditTransactionType.DeveloperReward,
        (int) CreditTransactionType.EventReward,
        (int) CreditTransactionType.ModeratorReward,
        (int) CreditTransactionType.RolePlayReward,
        (int) CreditTransactionType.OtherReward,
    };

    private static async Task EnsureBalanceRowAsync(SoyuzCreditsDbContext db, Guid userId)
    {
        var sid = db.CurrentServerId;
        if (await db.Balances.AnyAsync(b => b.ServerId == sid && b.UserId == userId))
            return;

        db.Balances.Add(new CreditBalanceRow { ServerId = sid, UserId = userId, Balance = 0, UpdatedAt = DateTime.UtcNow });
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
        }
    }

    private static string GenerateCode()
    {
        Span<char> chars = stackalloc char[8];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        return new string(chars);
    }
}