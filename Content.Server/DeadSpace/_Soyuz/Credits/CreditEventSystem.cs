// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using System.Linq;
using Robust.Shared.GameObjects;

namespace Content.Server.DeadSpace._Soyuz.Credits;

public enum CreditEventKind
{
    Renewed,

    RenewFailed,

    WeeklyPrize,

    Achievement,

    WishAvailable,

    WishDiscount,

    WishAffordable,

    ShiftFeedback,

    RecordBroken,
}

public sealed record CreditEvent(long Id, CreditEventKind Kind, DateTime At, Guid UserId, string? ProductId,
    string? ProductName, long Amount, DateTime? ExpiresAt, int Place, long Hours, string? Reason,
    int RoundId = 0, string? Text = null);

public sealed class CreditEventSystem : EntitySystem
{
    private const int MaxEvents = 1500;
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(48);

    private readonly object _lock = new();
    private readonly List<CreditEvent> _events = new();
    private long _lastId;

    public void Publish(CreditEventKind kind, Guid userId, string? productId = null, string? productName = null,
        long amount = 0, DateTime? expiresAt = null, int place = 0, long hours = 0, string? reason = null,
        int roundId = 0, string? text = null)
    {
        lock (_lock)
        {
            var now = DateTime.UtcNow;
            var id = Math.Max(_lastId + 1, new DateTimeOffset(now).ToUnixTimeMilliseconds());
            _lastId = id;

            _events.Add(new CreditEvent(id, kind, now, userId, productId, productName, amount, expiresAt, place, hours, reason,
                roundId, text));

            var oldest = now - MaxAge;
            _events.RemoveAll(e => e.At < oldest);
            if (_events.Count > MaxEvents)
                _events.RemoveRange(0, _events.Count - MaxEvents);
        }
    }

    public IReadOnlyList<CreditEvent> After(long afterId, int take = 100)
    {
        lock (_lock)
        {
            return _events.Where(e => e.Id > afterId).Take(Math.Max(1, take)).ToList();
        }
    }
}
