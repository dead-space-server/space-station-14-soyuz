// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.RepairOrders;

/// <summary>
/// Defines the reward budget for terminal repair order results.
/// </summary>
public static class RepairOrderRewardBudget
{
    private const int PayoutPercent = 110;

    public static int ForSuccessfulCompletion(int currentPoints)
    {
        return (int) Math.Clamp((long) currentPoints * PayoutPercent / 100, 0, int.MaxValue);
    }

    public static int ForExpiration(int currentPoints)
    {
        // An expired order pays half the completion rate for the work done.
        return (int) Math.Max(0, (long) currentPoints * PayoutPercent / 200);
    }
}
