// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database.DeadSpace._Soyuz.Credits;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Server.DeadSpace._Soyuz.Credits;

public sealed record RoundSummary(int RoundId, DateTime StartedAt, DateTime EndedAt, int DurationSeconds, string? Preset,
    int Players, int PeakOnline, int Survived);

public sealed record OnlineSample(DateTime At, int Players, int RoundId);

public sealed record RecordInfo(string Key, long Value, Guid HolderId, int RoundId, DateTime SetAt, string? Note);

public sealed record ChronicleEntry(DateTime At, string Kind, string Title, string Text, int RoundId);

public sealed record FeedbackComment(int RoundId, int Rating, string Comment, DateTime At);

public sealed record FeedbackPreset(string Preset, int Count, double Average);

public sealed record FeedbackSummary(int Count, double Average, IReadOnlyList<FeedbackPreset> ByPreset,
    IReadOnlyList<FeedbackComment> Comments);

public sealed record RankRow(Guid UserId, long Value);

public sealed record UserCounters(long PlaytimeSeconds, long Rounds, long BestStreak, long PrizesWon, long Referrals,
    long Feedback, long Purchases, long Records);

public sealed record StreakInfo(int Current, int Best, int TodaySeconds, bool CountedToday, bool AtRisk);

public sealed record WishInfo(string ProductId, DateTime AddedAt, int LastPrice, bool Available, bool Affordable);

public sealed record CharacterSummary(string Name, int Shifts, int Survived, string? MainJob, DateTime? LastSeen, int LastRound);

public sealed record DossierJob(string Job, int Shifts);

public sealed record DossierColleague(string Character, int Shifts);

public sealed record DossierShift(int RoundId, DateTime? At, string? Job, bool Survived, string? Preset);

public sealed record CharacterDossier(string Name, int Shifts, int Survived, DateTime? FirstSeen, DateTime? LastSeen,
    IReadOnlyList<DossierJob> Jobs, IReadOnlyList<DossierColleague> Colleagues, IReadOnlyList<DossierShift> Recent);

public sealed class CreditCommunityStore : EntitySystem
{
    [Dependency] private readonly ICreditsDbFactory _factory = default!;

    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    public async Task SaveRoundAsync(int roundId, DateTime startedAt, DateTime endedAt, string? preset, int peakOnline,
        IReadOnlyList<(Guid User, string Character, string? Job, bool Survived)> participants)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        if (await db.Rounds.AnyAsync(r => r.ServerId == sid && r.RoundId == roundId))
            return;

        db.Rounds.Add(new CreditRoundRow
        {
            ServerId = sid,
            RoundId = roundId,
            StartedAt = startedAt,
            EndedAt = endedAt,
            DurationSeconds = (int) Math.Max(0, (endedAt - startedAt).TotalSeconds),
            Preset = preset,
            Players = participants.Count,
            PeakOnline = peakOnline,
        });

        foreach (var p in participants)
        {
            db.Participants.Add(new CreditParticipantRow
            {
                ServerId = sid, RoundId = roundId, UserId = p.User, Character = p.Character, Job = p.Job, Survived = p.Survived,
            });
        }

        await db.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<RoundSummary>> GetRoundsAsync(int take)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rounds = await db.Rounds
            .Where(r => r.ServerId == sid)
            .OrderByDescending(r => r.RoundId)
            .Take(Math.Max(1, take))
            .ToListAsync();

        if (rounds.Count == 0)
            return Array.Empty<RoundSummary>();

        var ids = rounds.Select(r => r.RoundId).ToList();
        var survived = await db.Participants
            .Where(p => p.ServerId == sid && ids.Contains(p.RoundId) && p.Survived)
            .GroupBy(p => p.RoundId)
            .Select(g => new { RoundId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.RoundId, g => g.Count);

        return rounds
            .Select(r => new RoundSummary(r.RoundId, Utc(r.StartedAt), Utc(r.EndedAt), r.DurationSeconds, r.Preset,
                r.Players, r.PeakOnline, survived.GetValueOrDefault(r.RoundId)))
            .ToList();
    }

    public async Task<bool> WasParticipantAsync(Guid user, int roundId)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        return await db.Participants.AnyAsync(p => p.ServerId == sid && p.RoundId == roundId && p.UserId == user);
    }

    public async Task<IReadOnlyList<CharacterSummary>> GetCharactersAsync(Guid user)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Participants
            .Where(p => p.ServerId == sid && p.UserId == user)
            .Select(p => new { p.RoundId, p.Character, p.Job, p.Survived })
            .ToListAsync();

        if (rows.Count == 0)
            return Array.Empty<CharacterSummary>();

        var ids = rows.Select(r => r.RoundId).Distinct().ToList();
        var dates = await db.Rounds
            .Where(r => r.ServerId == sid && ids.Contains(r.RoundId))
            .ToDictionaryAsync(r => r.RoundId, r => r.EndedAt);

        return rows
            .GroupBy(r => r.Character, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var last = g.OrderByDescending(r => r.RoundId).First();
                return new CharacterSummary(
                    g.First().Character,
                    g.Count(),
                    g.Count(r => r.Survived),
                    g.Where(r => !string.IsNullOrEmpty(r.Job)).GroupBy(r => r.Job).OrderByDescending(j => j.Count())
                        .Select(j => j.Key).FirstOrDefault(),
                    dates.TryGetValue(last.RoundId, out var at) ? Utc(at) : null,
                    last.RoundId);
            })
            .OrderByDescending(c => c.LastRound)
            .ToList();
    }

    public async Task<CharacterDossier?> GetDossierAsync(Guid user, string character)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        var name = character.Trim();

        var rows = (await db.Participants
                .Where(p => p.ServerId == sid && p.UserId == user)
                .Select(p => new { p.RoundId, p.Character, p.Job, p.Survived })
                .ToListAsync())
            .Where(p => string.Equals(p.Character, name, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.RoundId)
            .ToList();

        if (rows.Count == 0)
            return null;

        var ids = rows.Select(r => r.RoundId).ToList();
        var rounds = await db.Rounds
            .Where(r => r.ServerId == sid && ids.Contains(r.RoundId))
            .ToDictionaryAsync(r => r.RoundId, r => r);

        var recentIds = ids.Take(50).ToList();
        var colleagues = (await db.Participants
                .Where(p => p.ServerId == sid && p.UserId != user && recentIds.Contains(p.RoundId))
                .Select(p => p.Character)
                .ToListAsync())
            .GroupBy(c => c, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key)
            .Take(5)
            .Select(g => new DossierColleague(g.First(), g.Count()))
            .ToList();

        var jobs = rows
            .Where(r => !string.IsNullOrEmpty(r.Job))
            .GroupBy(r => r.Job!)
            .OrderByDescending(g => g.Count())
            .Take(8)
            .Select(g => new DossierJob(g.Key, g.Count()))
            .ToList();

        var recent = rows.Take(8).Select(r =>
        {
            rounds.TryGetValue(r.RoundId, out var round);
            return new DossierShift(r.RoundId, round == null ? null : Utc(round.EndedAt), r.Job, r.Survived, round?.Preset);
        }).ToList();

        var dates = rows
            .Where(r => rounds.ContainsKey(r.RoundId))
            .Select(r => Utc(rounds[r.RoundId].EndedAt))
            .ToList();

        return new CharacterDossier(
            rows[0].Character,
            rows.Count,
            rows.Count(r => r.Survived),
            dates.Count > 0 ? dates.Min() : null,
            dates.Count > 0 ? dates.Max() : null,
            jobs,
            colleagues,
            recent);
    }

    public async Task AddOnlineSampleAsync(long bucket, int players, int roundId)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        if (await db.OnlineSamples.AnyAsync(o => o.ServerId == sid && o.Bucket == bucket))
            return;

        db.OnlineSamples.Add(new CreditOnlineRow { ServerId = sid, Bucket = bucket, Players = players, RoundId = roundId });
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
        }
    }

    public async Task<IReadOnlyList<OnlineSample>> GetOnlineAsync(DateTime sinceUtc)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        var sinceBucket = new DateTimeOffset(DateTime.SpecifyKind(sinceUtc, DateTimeKind.Utc)).ToUnixTimeSeconds() / 300;

        var rows = await db.OnlineSamples
            .Where(o => o.ServerId == sid && o.Bucket >= sinceBucket)
            .OrderBy(o => o.Bucket)
            .Select(o => new { o.Bucket, o.Players, o.RoundId })
            .ToListAsync();

        return rows
            .Select(r => new OnlineSample(DateTimeOffset.FromUnixTimeSeconds(r.Bucket * 300).UtcDateTime, r.Players, r.RoundId))
            .ToList();
    }

    public async Task CleanupAsync()
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        var oldBucket = new DateTimeOffset(DateTime.UtcNow.AddDays(-120)).ToUnixTimeSeconds() / 300;

        await db.OnlineSamples.Where(o => o.ServerId == sid && o.Bucket < oldBucket).ExecuteDeleteAsync();
    }

    public async Task<IReadOnlyList<RecordInfo>> GetRecordsAsync()
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Records.Where(r => r.ServerId == sid).ToListAsync();
        return rows.Select(r => new RecordInfo(r.Key, r.Value, r.HolderId, r.RoundId, Utc(r.SetAt), r.Note)).ToList();
    }

    public async Task<(RecordInfo Current, RecordInfo? Previous)?> TryBeatRecordAsync(string key, long value, Guid holder,
        int roundId, string? note)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;
        var now = DateTime.UtcNow;

        var row = await db.Records.FirstOrDefaultAsync(r => r.ServerId == sid && r.Key == key);
        RecordInfo? previous = null;

        if (row == null)
        {
            row = new CreditRecordRow { ServerId = sid, Key = key };
            db.Records.Add(row);
        }
        else if (value <= row.Value)
        {
            return null;
        }
        else
        {
            previous = new RecordInfo(row.Key, row.Value, row.HolderId, row.RoundId, Utc(row.SetAt), row.Note);
        }

        row.Value = value;
        row.HolderId = holder;
        row.RoundId = roundId;
        row.SetAt = now;
        row.Note = note;

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return null;
        }

        return (new RecordInfo(key, value, holder, roundId, now, note), previous);
    }

    public async Task AddChronicleAsync(string kind, string title, string text)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        db.Chronicle.Add(new CreditChronicleRow
        {
            ServerId = sid, At = DateTime.UtcNow, Kind = kind, Title = title, Text = text,
        });
        await db.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<ChronicleEntry>> GetChronicleAsync(int take)
    {
        take = Math.Clamp(take, 1, 200);

        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Chronicle
            .Where(c => c.ServerId == sid)
            .OrderByDescending(c => c.At)
            .Take(take)
            .ToListAsync();

        var entries = rows.Select(c => new ChronicleEntry(Utc(c.At), c.Kind, c.Title, c.Text, 0)).ToList();

        foreach (var round in await GetRoundsAsync(take))
        {
            var duration = TimeSpan.FromSeconds(round.DurationSeconds);
            var text = $"Режим: {round.Preset ?? "—"}. Длилась {(int) duration.TotalHours} ч {duration.Minutes} мин. " +
                       $"Игроков: {round.Players} (пик онлайна {round.PeakOnline}), живыми дожили {round.Survived}.";
            entries.Add(new ChronicleEntry(round.EndedAt, "round", $"Раунд {round.RoundId}", text, round.RoundId));
        }

        return entries.OrderByDescending(e => e.At).Take(take).ToList();
    }

    public async Task<bool> SaveFeedbackAsync(Guid user, int roundId, int rating, string? comment)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        if (await db.Feedback.AnyAsync(f => f.ServerId == sid && f.RoundId == roundId && f.UserId == user))
            return false;

        db.Feedback.Add(new CreditFeedbackRow
        {
            ServerId = sid, RoundId = roundId, UserId = user, Rating = rating, Comment = comment, CreatedAt = DateTime.UtcNow,
        });

        try
        {
            await db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    public async Task<bool> SetFeedbackCommentAsync(Guid user, int roundId, string comment)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Feedback
            .Where(f => f.ServerId == sid && f.RoundId == roundId && f.UserId == user)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.Comment, comment));

        return rows != 0;
    }

    public async Task<FeedbackSummary> GetFeedbackSummaryAsync(DateTime sinceUtc)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Feedback
            .Where(f => f.ServerId == sid && f.CreatedAt >= sinceUtc)
            .Select(f => new { f.RoundId, f.Rating, f.Comment, f.CreatedAt })
            .ToListAsync();

        if (rows.Count == 0)
            return new FeedbackSummary(0, 0, Array.Empty<FeedbackPreset>(), Array.Empty<FeedbackComment>());

        var ids = rows.Select(r => r.RoundId).Distinct().ToList();
        var presets = await db.Rounds
            .Where(r => r.ServerId == sid && ids.Contains(r.RoundId))
            .ToDictionaryAsync(r => r.RoundId, r => r.Preset ?? "—");

        var byPreset = rows
            .GroupBy(r => presets.GetValueOrDefault(r.RoundId, "—"))
            .Select(g => new FeedbackPreset(g.Key, g.Count(), Math.Round(g.Average(r => r.Rating), 2)))
            .OrderByDescending(p => p.Count)
            .ToList();

        var comments = rows
            .Where(r => !string.IsNullOrWhiteSpace(r.Comment))
            .OrderByDescending(r => r.CreatedAt)
            .Take(10)
            .Select(r => new FeedbackComment(r.RoundId, r.Rating, r.Comment!, Utc(r.CreatedAt)))
            .ToList();

        return new FeedbackSummary(rows.Count, Math.Round(rows.Average(r => r.Rating), 2), byPreset, comments);
    }

    public async Task<IReadOnlyList<WishInfo>> GetWishesAsync(Guid user)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Wishes.Where(w => w.ServerId == sid && w.UserId == user).OrderBy(w => w.AddedAt).ToListAsync();
        return rows.Select(w => new WishInfo(w.ProductId, Utc(w.AddedAt), w.LastPrice, w.Available, w.Affordable)).ToList();
    }

    public async Task<Dictionary<Guid, List<WishInfo>>> GetAllWishesAsync()
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Wishes.Where(w => w.ServerId == sid).ToListAsync();
        return rows
            .GroupBy(w => w.UserId)
            .ToDictionary(g => g.Key, g => g
                .Select(w => new WishInfo(w.ProductId, Utc(w.AddedAt), w.LastPrice, w.Available, w.Affordable)).ToList());
    }

    public async Task<bool> AddWishAsync(Guid user, string productId, int price, bool available, bool affordable, int max)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var mine = await db.Wishes.Where(w => w.ServerId == sid && w.UserId == user).Select(w => w.ProductId).ToListAsync();
        if (mine.Contains(productId) || mine.Count >= max)
            return false;

        db.Wishes.Add(new CreditWishRow
        {
            ServerId = sid, UserId = user, ProductId = productId, AddedAt = DateTime.UtcNow,
            LastPrice = price, Available = available, Affordable = affordable,
        });

        try
        {
            await db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    public async Task<bool> RemoveWishAsync(Guid user, string productId)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Wishes
            .Where(w => w.ServerId == sid && w.UserId == user && w.ProductId == productId)
            .ExecuteDeleteAsync();

        return rows != 0;
    }

    public async Task UpdateWishStateAsync(Guid user, string productId, int price, bool available, bool affordable)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        await db.Wishes
            .Where(w => w.ServerId == sid && w.UserId == user && w.ProductId == productId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(w => w.LastPrice, price)
                .SetProperty(w => w.Available, available)
                .SetProperty(w => w.Affordable, affordable));
    }

    public async Task<StreakInfo> GetStreakAsync(Guid user, int today)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var row = await db.Streaks.FirstOrDefaultAsync(s => s.ServerId == sid && s.UserId == user);
        if (row == null)
            return new StreakInfo(0, 0, 0, false, false);

        var countedToday = row.LastDay == today;
        var alive = countedToday || row.LastDay == today - 1;
        return new StreakInfo(alive ? row.Current : 0, row.Best, row.TodayDay == today ? row.TodaySeconds : 0,
            countedToday, alive && !countedToday && row.Current > 0);
    }

    public async Task<UserCounters> GetCountersAsync(Guid user)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var playtime = await db.Playtimes.Where(p => p.ServerId == sid && p.UserId == user).Select(p => p.Seconds).FirstOrDefaultAsync();
        var rounds = await db.Participants.CountAsync(p => p.ServerId == sid && p.UserId == user);
        var best = await db.Streaks.Where(s => s.ServerId == sid && s.UserId == user).Select(s => s.Best).FirstOrDefaultAsync();
        var prizes = await db.WeeklyPrizes.CountAsync(p => p.ServerId == sid && p.UserId == user && p.Place > 0);
        var referrals = await db.Referrals.CountAsync(r => r.ServerId == sid && r.InviterId == user && r.RewardedAt != null);
        var feedback = await db.Feedback.CountAsync(f => f.ServerId == sid && f.UserId == user);
        var purchases = await db.Owned.CountAsync(o => o.ServerId == sid && o.UserId == user);
        var records = await db.Records.CountAsync(r => r.ServerId == sid && r.HolderId == user);

        return new UserCounters(playtime, rounds, best, prizes, referrals, feedback, purchases, records);
    }

    public async Task<IReadOnlyList<(string Id, DateTime At)>> GetAchievementsAsync(Guid user)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Achievements
            .Where(a => a.ServerId == sid && a.UserId == user)
            .OrderBy(a => a.UnlockedAt)
            .Select(a => new { a.AchievementId, a.UnlockedAt })
            .ToListAsync();

        return rows.Select(a => (a.AchievementId, Utc(a.UnlockedAt))).ToList();
    }

    public async Task<Dictionary<string, int>> GetAchievementHoldersAsync()
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        return await db.Achievements
            .Where(a => a.ServerId == sid)
            .GroupBy(a => a.AchievementId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Id, g => g.Count);
    }

    public async Task<IReadOnlyList<RankRow>> TopPlaytimeAsync(int take)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Playtimes.Where(p => p.ServerId == sid)
            .OrderByDescending(p => p.Seconds).Take(take).Select(p => new { p.UserId, p.Seconds }).ToListAsync();
        return rows.Select(r => new RankRow(r.UserId, r.Seconds)).ToList();
    }

    public async Task<IReadOnlyList<RankRow>> TopStreakAsync(int take)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Streaks.Where(s => s.ServerId == sid && s.Best > 0)
            .OrderByDescending(s => s.Best).Take(take).Select(s => new { s.UserId, s.Best }).ToListAsync();
        return rows.Select(r => new RankRow(r.UserId, r.Best)).ToList();
    }

    public async Task<IReadOnlyList<RankRow>> TopAchievementsAsync(int take)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Achievements.Where(a => a.ServerId == sid)
            .GroupBy(a => a.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .OrderByDescending(g => g.Count).Take(take).ToListAsync();
        return rows.Select(r => new RankRow(r.UserId, r.Count)).ToList();
    }

    public async Task<IReadOnlyList<RankRow>> TopPrizesAsync(int take)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.WeeklyPrizes.Where(p => p.ServerId == sid && p.Place > 0)
            .GroupBy(p => p.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .OrderByDescending(g => g.Count).Take(take).ToListAsync();
        return rows.Select(r => new RankRow(r.UserId, r.Count)).ToList();
    }

    public async Task<IReadOnlyList<RankRow>> TopRoundsAsync(int take)
    {
        await using var db = _factory.Create();
        var sid = db.CurrentServerId;

        var rows = await db.Participants.Where(p => p.ServerId == sid)
            .GroupBy(p => p.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .OrderByDescending(g => g.Count).Take(take).ToListAsync();
        return rows.Select(r => new RankRow(r.UserId, r.Count)).ToList();
    }
}
