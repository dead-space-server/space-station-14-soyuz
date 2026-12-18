// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Content.Shared.Atmos;

namespace Content.Shared.DeadSpace._Soyuz.NuclearReactor;

/// <summary>
/// Общие константы теплового контура реактора, турбины и конденсатора.
/// </summary>
public static class ReactorConstants
{
    /// <summary>Теплоёмкость одного моля пара в контуре, Дж/(моль·К).</summary>
    public const float SteamMolarHeat = 1500f;

    /// <summary>Температура, до которой турбина может срабатывать пар, К.</summary>
    public const float TurbineColdTemperature = 400f;

    /// <summary>Температура кипения воды, К.</summary>
    public const float BoilingTemperature = 373.15f;

    public static readonly int Steam = (int) Gas.WaterVapor;
}
