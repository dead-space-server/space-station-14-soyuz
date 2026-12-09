// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.NuclearReactor;

/// <summary>
/// Газ-модификатор реактора: охлаждает, стабилизирует или усиливает выработку.
/// </summary>
[Prototype("soyuzReactorGas")]
public sealed partial class ReactorGasPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public string? Name;

    [DataField(required: true)]
    public string Gas = string.Empty;

    /// <summary>Расход газа, моль/с.</summary>
    [DataField]
    public float Rate = 0.2f;

    /// <summary>Тепло, уносимое с корпуса на каждый израсходованный моль, Дж.</summary>
    [DataField]
    public float CoolingPerMole;

    /// <summary>Изменение нестабильности в секунду (минус — дестабилизирует).</summary>
    [DataField]
    public float StabilityPerSecond;

    /// <summary>Добавка к тепловыделению стержней при полном насыщении.</summary>
    [DataField]
    public float OutputBonus;
}
