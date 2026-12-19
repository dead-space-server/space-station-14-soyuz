// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;

namespace Content.Server.DeadSpace._Soyuz.Credits;

public static class CreditWeeks
{
    private static readonly DateTime Epoch = new(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static int WeekOf(DateTime utc)
    {
        var days = (DateTime.SpecifyKind(utc, DateTimeKind.Utc).Date - Epoch).TotalDays;
        return (int) Math.Floor((days + 3) / 7.0);
    }

    public static int DayOf(DateTime utc, int offsetHours)
    {
        var local = DateTime.SpecifyKind(utc, DateTimeKind.Utc).AddHours(offsetHours);
        return (int) Math.Floor((local.Date - Epoch).TotalDays);
    }

    public static DateTime StartOf(int week) => Epoch.AddDays(week * 7L - 3);
}
