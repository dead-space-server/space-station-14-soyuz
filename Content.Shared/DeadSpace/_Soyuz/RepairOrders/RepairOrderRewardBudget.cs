// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

namespace Content.Shared.DeadSpace._Soyuz.RepairOrders;

/// <summary>
/// Defines the reward budget for terminal repair order results.
/// </summary>
public static class RepairOrderRewardBudget
{
    public static int ForSuccessfulCompletion(int currentPoints)
    {
        return currentPoints;
    }

    public static int ForExpiration(int currentPoints)
    {
        return Math.Max(0, (int) Math.Floor(currentPoints * 0.5d));
    }
}
